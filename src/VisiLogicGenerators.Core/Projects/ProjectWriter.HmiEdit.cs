using System.Data.OleDb;
using System.Globalization;
using VisiLogicGenerators.Core.HmiDisplays;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>Zapis edycji istniejących ekranów HMI (<c>displays.operations</c>).</summary>
public static partial class ProjectWriter
{
    private const int FreeDluTopicType = -1;

    // [OSTRZEŻENIA I KONSEKWENCJE]
    // Nazwy kolumn w poleceniu UPDATE pochodzą z planu, więc przed sklejeniem SQL każda jest sprawdzana względem tej listy;
    // wartości zawsze idą parametrami '?'.
    private static readonly HashSet<string> EditableElementColumns = new(StringComparer.Ordinal)
    {
        "Xs", "Ys", "Dx", "Dy", "Text", "FontNumber", "ColorFore", "ColorBack", "ColorForeTouch", "ColorBackTouch", "Flat3D",
        "TouchOprndAddr", "VisibleOpAddr", "VarOprndType", "VarOprndAddr", "Binary",
    };

    // [ARCHITEKTURA I ADR]
    // Kolejność: usunięcia (slot DLU wraca jako wolny), klony (kopia wiersza i DLU źródła sprzed aktualizacji), aktualizacje
    // elementów, nazwy ekranów i bity zmian ekranów. Wszystko w transakcji całego zapisu.
    private static void WriteHmiEdits(OleDbConnection connection, OleDbTransaction transaction, ProjectPlan plan, ProjectSchemaProfile profile)
    {
        var edits = plan.HmiEdits;
        if (edits is null || edits.IsEmpty)
        {
            return;
        }

        RemoveHmiElements(connection, transaction, edits.Removals, profile);
        CloneHmiElements(connection, transaction, edits.Clones);
        UpdateHmiElements(connection, transaction, edits.Updates);
        RenameDisplays(connection, transaction, edits.Renames);
        MarkPagesDirty(connection, transaction, edits.DirtyPages);
    }

    private static void RemoveHmiElements(OleDbConnection connection, OleDbTransaction transaction, IReadOnlyList<PlannedHmiRemoval> removals, ProjectSchemaProfile profile)
    {
        if (removals.Count == 0)
        {
            return;
        }

        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // Liczba wierszy DownloadDLUs ma zostać taka sama: wiersz DLU usuwanego elementu zastępuje kopia wolnego slotu
        // z tym samym Guid. Brak wolnego slotu zatrzymuje zapis (planner też to sprawdza).
        var freeSlot = ReadFirstRow(
            connection,
            transaction,
            "SELECT TOP 1 * FROM DownloadDLUs WHERE TopicType = ? AND InUse = ?",
            Int(FreeDluTopicType),
            new OleDbParameter { OleDbType = OleDbType.Boolean, Value = false })
            ?? throw new InvalidDataException("Brak wolnego slotu w DownloadDLUs (TopicType -1, InUse = False) do zastąpienia usuwanego elementu HMI.");

        foreach (var removal in removals)
        {
            ExecuteEdit(connection, transaction, "DELETE FROM HMI_Operands WHERE ElementID = ?", Int(removal.ElementId));
            if (profile.HasTable("ElementsAndImages"))
            {
                ExecuteEdit(connection, transaction, "DELETE FROM ElementsAndImages WHERE Element_ID = ?", Int(removal.ElementId));
            }

            ExpectOneRow(
                ExecuteEdit(connection, transaction, "DELETE FROM HMI_Elements WHERE ID = ?", Int(removal.ElementId)),
                $"usunięcie elementu HMI {removal.ElementId}");
            ExpectOneRow(
                ExecuteEdit(connection, transaction, "DELETE FROM DownloadDLUs WHERE [Guid] = ?", Int(removal.Guid)),
                $"usunięcie DLU {removal.Guid} elementu HMI {removal.ElementId}");
            InsertRowCopy(
                connection,
                transaction,
                "DownloadDLUs",
                freeSlot,
                new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) { ["Guid"] = removal.Guid });
        }
    }

    private static void CloneHmiElements(OleDbConnection connection, OleDbTransaction transaction, IReadOnlyList<PlannedHmiClone> clones)
    {
        foreach (var clone in clones)
        {
            var source = ReadFirstRow(connection, transaction, "SELECT * FROM HMI_Elements WHERE ID = ?", Int(clone.SourceId))
                ?? throw new InvalidDataException($"Element HMI {clone.SourceId} (źródło klona) nie istnieje w bazie.");
            InsertRowCopy(connection, transaction, "HMI_Elements", source, new Dictionary<string, object?>(clone.Overrides, StringComparer.OrdinalIgnoreCase));

            foreach (var operand in clone.Operands)
            {
                ExecuteEdit(
                    connection,
                    transaction,
                    "INSERT INTO HMI_Operands (ElementID, OprndType, OprndAddr, OprndNetID, OprndPurpose) VALUES (?, ?, ?, 0, ?)",
                    Int(clone.NewId),
                    Int(operand.Type),
                    Int(operand.Address),
                    Int(operand.Purpose));
            }

            var dlu = ReadFirstRow(connection, transaction, "SELECT * FROM DownloadDLUs WHERE [Guid] = ?", Int(clone.SourceGuid))
                ?? throw new InvalidDataException($"DLU {clone.SourceGuid} elementu HMI {clone.SourceId} nie istnieje w bazie.");
            InsertRowCopy(
                connection,
                transaction,
                "DownloadDLUs",
                dlu,
                new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Guid"] = clone.NewGuid,
                    ["IsCompiled"] = 0,
                    ["NeedToDownload"] = true,
                    ["InUse"] = true,
                });
        }
    }

    private static void UpdateHmiElements(OleDbConnection connection, OleDbTransaction transaction, IReadOnlyList<PlannedHmiElementUpdate> updates)
    {
        foreach (var update in updates)
        {
            var assignments = new List<string>();
            var parameters = new List<OleDbParameter>();
            foreach (var (name, value) in update.Columns)
            {
                if (!EditableElementColumns.Contains(name))
                {
                    throw new InvalidDataException($"Kolumna '{name}' nie podlega edycji elementu HMI.");
                }

                assignments.Add($"[{name}] = ?");
                parameters.Add(value switch
                {
                    int number => Int(number),
                    string text => Text(text),
                    byte[] bytes => Binary(bytes),
                    _ => throw new InvalidDataException($"Kolumna '{name}' ma nieobsługiwany typ wartości."),
                });
            }

            assignments.Add("[DownLoadDirtyBit] = ?");
            parameters.Add(Int(-1));
            parameters.Add(Int(update.ElementId));

            // [OSTRZEŻENIA I KONSEKWENCJE]
            // Kolumny pochodzą z listy EditableElementColumns, wartości idą parametrami.
            ExpectOneRow(
                ExecuteEdit(connection, transaction, $"UPDATE HMI_Elements SET {string.Join(", ", assignments)} WHERE [ID] = ?", [.. parameters]),
                $"aktualizacja elementu HMI {update.ElementId}");

            foreach (var set in update.OperandSets)
            {
                ExecuteEdit(connection, transaction, "DELETE FROM HMI_Operands WHERE ElementID = ? AND OprndPurpose = ?", Int(update.ElementId), Int(set.Purpose));
                if (set.Type is { } type && set.Address is { } address)
                {
                    ExecuteEdit(
                        connection,
                        transaction,
                        "INSERT INTO HMI_Operands (ElementID, OprndType, OprndAddr, OprndNetID, OprndPurpose) VALUES (?, ?, ?, 0, ?)",
                        Int(update.ElementId),
                        Int(type),
                        Int(address),
                        Int(set.Purpose));
                }
            }

            MarkDluForDownload(connection, transaction, update.Guid);
        }
    }

    private static void RenameDisplays(OleDbConnection connection, OleDbTransaction transaction, IReadOnlyList<PlannedDisplayRename> renames)
    {
        foreach (var rename in renames)
        {
            ExpectOneRow(
                ExecuteEdit(connection, transaction, "UPDATE Pages SET Description = ? WHERE Id = ?", Text(rename.Name), Int(rename.PageId)),
                $"zmiana nazwy ekranu {rename.PageId}");
            ExecuteEdit(
                connection,
                transaction,
                "UPDATE LdrOperands SET OprndDescription = ? WHERE OprndType = ? AND OprndAddress = ?",
                Text(rename.Name),
                Int(HmiCodes.JumpDisplayType),
                Int(rename.PageId));
        }
    }

    private static void MarkPagesDirty(OleDbConnection connection, OleDbTransaction transaction, IReadOnlyList<PlannedDirtyPage> pages)
    {
        foreach (var page in pages)
        {
            ExpectOneRow(
                ExecuteEdit(connection, transaction, "UPDATE Pages SET DownLoadDirtyBit = ? WHERE Id = ?", Int(-1), Int(page.PageId)),
                $"bit zmian ekranu {page.PageId}");
            MarkDluForDownload(connection, transaction, page.PageGuid);
        }
    }

    private static void MarkDluForDownload(OleDbConnection connection, OleDbTransaction transaction, int guid) =>
        ExpectOneRow(
            ExecuteEdit(
                connection,
                transaction,
                "UPDATE DownloadDLUs SET IsCompiled = ?, NeedToDownload = ? WHERE [Guid] = ?",
                Int(0),
                new OleDbParameter { OleDbType = OleDbType.Boolean, Value = true },
                Int(guid)),
            $"oznaczenie DLU {guid} do ponownej kompilacji");

    private static int ExecuteEdit(OleDbConnection connection, OleDbTransaction transaction, string sql, params OleDbParameter[] parameters)
    {
        // [OSTRZEŻENIA I KONSEKWENCJE]
        // Tekst polecenia składają wywołujący ze stałych i zweryfikowanych nazw kolumn; wartości są wyłącznie parametrami.
#pragma warning disable CA2100
        using var command = new OleDbCommand(sql, connection, transaction);
#pragma warning restore CA2100
        Add(command, parameters);
        return command.ExecuteNonQuery();
    }

    private static void ExpectOneRow(int affected, string what)
    {
        if (affected != 1)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"Edycja ekranu HMI: {what} zmieniła {affected} wierszy zamiast 1."));
        }
    }
}
