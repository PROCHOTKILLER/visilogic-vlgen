using VisiLogicGenerators.Core.Verification;

namespace VisiLogicGenerators.Core.Projects.Scaffold;

/// <summary>
/// Tabele i kolumny, których używają czytnik snapshotu, zapis projektu (także drabinki), podpis i weryfikator.
/// Paczka modelu bez któregoś z nich nie nadaje się do budowy projektu z manifestem.
/// </summary>
public static class ProjectSchemaRequirements
{
    private sealed record Requirement(string Table, string[] Columns);

    // [ARCHITEKTURA I ADR]
    // Lista jest utrzymywana ręcznie obok zapytań SQL w ProjectSnapshotReader, ProjectWriter (+ .Ladder), ProjectSigner
    // i ProjectVerifier. Zmiana zapytań w tych klasach wymaga aktualizacji tej listy; bramka chroni przed zapisem do
    // modelu o starszym schemacie (np. rodzina legacy bez widoków i bez części tabel).
    private static readonly Requirement[] Required =
    [
        Need("LdrFunctions", "FuncID", "FuncName", "FunctionType", "MdlID", "TreeID", "VscrlPos", "Protected", "Guid", "DataGuid"),
        Need("LdrOperands", "OprndType", "OprndAddress", "OprndDescription", "OprndPowerUp", "NetworkID", "AddressingType", "OprndEnablePowerUp", "ReferenceCount", "FormatView", "ResetTimerOnPowerUp", "TimerType"),
        Need(
            "HMI_Elements",
            "ID", "DisplayID", "GUID", "GroupID", "Type", "Xs", "Ys", "Dx", "Dy", "ColorBack", "ColorFore", "ColorHatch", "Flat3D", "PenStyle", "PenWidth",
            "HatchStyle", "ImageCRC", "FontNumber", "DescriptionFontNumber", "Text", "Alignment", "Binary", "TouchOprndAddr", "VarType", "VarKeyPadEntry",
            "VarOprndType", "VarOprndAddr", "GlobalVarID", "DefaultDisplay", "DownLoadDirtyBit", "EnabledOpAddr", "VisibleOpAddr", "HighlightOpAddr",
            "KeypadSuccessOpAddr", "TabIndex", "ColorBackTouch", "ColorForeTouch", "OrderIndex", "StorageText", "StorageLibNum", "StrStorageOprndType",
            "StrStorageOprndAddr", "StrStorageFont"),
        Need(
            "Pages",
            "Id", "Description", "GUID", "ModuleID", "DownLoadDirtyBit", "ConstrID", "FuncID", "DestrID", "Lock", "ColorBack", "PaletteID",
            "ColorDisabledGradient", "ColorDisabledText", "ColorFocusGradient", "ColorFocusText", "ColorMarkingGradient", "ColorMarkingText",
            "IsDisplayedOpType", "IsDisplayedOpAddress"),
        Need("Trends", "TrendID", "Name", "HistoryPoints", "SamplingInterval", "EraseHistoryOpAddress", "DescriptionOperandType", "DescriptionOperandAddress"),
        Need("Curves", "CurveID", "CurveLinkOpAddess", "MinValue", "MaxValue", "Name", "DefaultColor", "DecimalBefore", "StorageOprndType", "StorageOprndAddress", "StorageText", "StorageFont", "MinOprndType", "MaxOprndType"),
        Need("LdrElmsOprs", "ElmntID", "Elmnt_Oprnd_Type", "Elmnt_Oprnd_Adrs", "Elmnt_Oprnd_NetworkId", "OprndInIdx", "OprndOutIdx"),
        Need("ProjectTable", "ID", "StringField", "LongField"),
        Need(
            "LdrStrips",
            "StripID", "FuncID", "SeqNum", "StrpType", "ShowNum", "Height", "IsLoaded", "IsSelected", "IsCompilable", "IsReturnStrip", "CompileDirtyBit",
            "ShowPowerFlow", "LblName", "LbComment", "StrpNote", "Comment", "TokensInfo", "StlViewInfo", "ProblemsInfo", "ProblemsType", "JunctionsInfo",
            "JumpsInfo", "RiseFallInfo", "TokensAmount", "LdrBitsCount", "IsCollapsed", "OrgHeight", "RiseFallElementInfo", "ColorStrip"),
        Need("LdrElements", "ElmntID", "StripID", "ElmntType", "Xs", "Ys", "Dx", "Dy", "LineFlowDirection", "NumberOfInputs", "NumberOfOutputs", "MoreParamsStr", "MoreParamsLng", "MoreParamsBin", "IsMissing"),
        Need("RiseFallTbl", "RiseFallID", "ElementID", "StripID", "Check", "Index"),
        Need("DownloadDLUs", "Guid", "TopicType", "DLU_Data", "DLU_Type", "DownloadAddress", "DataLength", "DataChecksum", "CRC", "TemplateGuid", "InUse", "IsCompiled", "NeedToDownload"),
        Need("HMI_Operands", "ElementID", "OprndType", "OprndAddr", "OprndNetID", "OprndPurpose"),
        Need("HMIJumps", "PageNum", "JumpType", "JumpOpType", "JumpOpAddress", "JumpOpNetID", "DispOpType", "DispOpAddress", "DispOpNetID"),
        Need("LdrModules", "MdlID"),
    ];

    private static Requirement Need(string table, params string[] columns) => new(table, columns);

    /// <summary>Wymagane pary „Tabela.Kolumna” (kolejność listy wymagań).</summary>
    public static IEnumerable<string> All() =>
        Required.SelectMany(r => r.Columns.Select(c => r.Table + "." + c));

    /// <summary>
    /// Zwraca listę brakujących pozycji w postaci „Tabela” (cała tabela nieobecna) albo „Tabela.Kolumna”;
    /// puste = schemat spełnia wymagania zapisu. Nazwy porównywane bez rozróżniania wielkości liter.
    /// </summary>
    public static IReadOnlyList<string> FindMissing(ModelPackSchema schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        var tables = schema.Tables.ToDictionary(
            t => t.Name,
            t => new HashSet<string>(t.Columns.Select(c => c.Name), StringComparer.OrdinalIgnoreCase),
            StringComparer.OrdinalIgnoreCase);

        var missing = new List<string>();
        foreach (var requirement in Required)
        {
            if (!tables.TryGetValue(requirement.Table, out var present))
            {
                missing.Add(requirement.Table);
                continue;
            }

            missing.AddRange(requirement.Columns.Where(c => !present.Contains(c)).Select(c => requirement.Table + "." + c));
        }

        return missing;
    }

    /// <summary>
    /// Raport weryfikacji pustego projektu z paczki modelu (<c>project --new</c> bez manifestu). Gdy weryfikator nie mógł
    /// odczytać bazy (PRJ102), a schemat modelu nie spełnia wymagań (<paramref name="missing"/> niepuste), zwraca raport
    /// z jednym ostrzeżeniem PRJ037 zamiast błędu; w każdym innym przypadku zwraca raport bez zmian.
    /// </summary>
    public static VerificationReport AdaptEmptyProjectReport(VerificationReport report, IReadOnlyList<string> missing, string modelId)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(missing);

        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // Zapytania weryfikatora PRJ1xx odpowiadają schematowi rodzin A/B; w starszych schematach (rodzina legacy) brakuje
        // kolumn, więc Jet zgłasza „brak wartości parametru” i weryfikator kończy się PRJ102. Pusty projekt jest wtedy
        // wierną kopią paczki, której zgodność z plikiem źródłowym sprawdził model import (self-check), więc błąd zamieniamy
        // na ostrzeżenie o braku weryfikacji. Inne błędy (w tym PRJ102 przy pełnym schemacie) zostają bez zmian.
        if (missing.Count == 0 || !report.Has(ProjectIssueCodes.VerifyNoDatabase) || report.ErrorCount != 1)
        {
            return report;
        }

        var adapted = new VerificationReport(report.Target);
        adapted.Warning(
            ProjectIssueCodes.VerificationUnavailable,
            $"Weryfikacja PRJ1xx nie obsługuje schematu modelu '{modelId}' (brakuje {missing.Count} pozycji, np. {missing[0]}); " +
            "pusty projekt odpowiada paczce modelu sprawdzonej przy imporcie. Potwierdź otwarciem i Build All w VisiLogic.");
        return adapted;
    }
}
