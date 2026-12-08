using System.Data.OleDb;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Core.Projects;

public static partial class ProjectWriter
{
    // [ARCHITEKTURA I ADR]
    // Edycja drabinki istniejących podprogramów w tej samej transakcji co reszta planu. Kolejność kasowania zawsze:
    // RiseFallTbl -> LdrElmsOprs -> LdrElements -> LdrStrips (zależności kluczy), a kolejność szczebli ustala na końcu
    // ApplyOrder na podstawie FinalOrder z plannera. Edycja nie dotyka LdrFunctions, więc nie zmienia podpisu projektu.
    private const int WireHorizontalType = 100;
    private const int WireFlowBoth = 3;
    private const int RiseFallIndexBase = 10000;

    private static void WriteLadderEdits(OleDbConnection connection, OleDbTransaction transaction, ProjectPlan plan)
    {
        foreach (var edit in plan.LadderEdits)
        {
            foreach (var stripId in edit.DeletedStrips)
            {
                DeleteStripWithContents(connection, transaction, stripId);
            }

            foreach (var strip in edit.ReplacedStrips)
            {
                DeleteElementsOfStrip(connection, transaction, strip.StripId);
                InsertStripContents(connection, transaction, strip);
                using var update = new OleDbCommand("UPDATE LdrStrips SET Comment = ?, Height = ? WHERE StripID = ?", connection, transaction);
                Add(update, Text(strip.Comment), Int(strip.Height), Int(strip.StripId));
                update.ExecuteNonQuery();
            }

            foreach (var strip in edit.NewStrips)
            {
                InsertStrip(connection, transaction, strip, [], []);
                InsertStripContents(connection, transaction, strip);
            }

            foreach (var elementId in edit.DeletedElements)
            {
                DeleteElement(connection, transaction, elementId);
            }

            foreach (var change in edit.ElementChanges)
            {
                using var update = new OleDbCommand("UPDATE LdrElements SET ElmntType = ?, Xs = ?, Ys = ?, Dx = ?, Dy = ? WHERE ElmntID = ?", connection, transaction);
                Add(update, Int(change.Type), Int(change.Xs), Int(change.Ys), Int(change.Dx), Int(change.Dy), Int(change.ElementId));
                update.ExecuteNonQuery();

                if (!VlxElementNames.IsEdgeContact(change.Type))
                {
                    using var delete = new OleDbCommand("DELETE FROM RiseFallTbl WHERE ElementID = ?", connection, transaction);
                    Add(delete, Int(change.ElementId));
                    delete.ExecuteNonQuery();
                }
            }

            foreach (var element in edit.InsertedElements)
            {
                InsertLdrElement(connection, transaction, element, element.Flow != 0 ? element.Flow : (element.ElementType == WireHorizontalType ? WireFlowBoth : 0));
            }

            foreach (var change in edit.BindingChanges)
            {
                using var update = new OleDbCommand(
                    "UPDATE LdrElmsOprs SET Elmnt_Oprnd_Type = ?, Elmnt_Oprnd_Adrs = ? WHERE ElmntID = ? AND OprndInIdx = ? AND OprndOutIdx = ?",
                    connection,
                    transaction);
                Add(update, Int(change.Type), Int(change.Address), Int(change.ElementId), Int(change.InIdx), Int(change.OutIdx));
                update.ExecuteNonQuery();
            }

            // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
            // Indeksy zboczy przenumerowywane w dwóch fazach (najpierw RiseFallIndexBase + n, potem n), a nowe wiersze
            // wstawiane pomiędzy fazami: ewentualny indeks unikalny (StripID, Index) nie zgłosi chwilowej kolizji.
            UpdateRiseFallIndexes(connection, transaction, edit.RiseFallIndexes, RiseFallIndexBase);

            foreach (var riseFall in edit.RiseFallsAdded)
            {
                InsertRiseFall(connection, transaction, riseFall);
            }

            UpdateRiseFallIndexes(connection, transaction, edit.RiseFallIndexes, 0);

            foreach (var comment in edit.Comments)
            {
                using var update = new OleDbCommand("UPDATE LdrStrips SET Comment = ? WHERE StripID = ?", connection, transaction);
                Add(update, Text(comment.Comment), Int(comment.StripId));
                update.ExecuteNonQuery();
            }

            foreach (var dirty in edit.DirtyStrips)
            {
                MarkStripDirty(connection, transaction, dirty);
            }

            ApplyOrder(connection, transaction, edit.FuncId, edit.FinalOrder);
        }
    }

    private static void UpdateRiseFallIndexes(OleDbConnection connection, OleDbTransaction transaction, IReadOnlyList<PlannedRiseFallIndex> indexes, int offset)
    {
        foreach (var index in indexes)
        {
            using var update = new OleDbCommand("UPDATE RiseFallTbl SET [Index] = ? WHERE RiseFallID = ?", connection, transaction);
            Add(update, Int(offset + index.Index), Int(index.RiseFallId));
            update.ExecuteNonQuery();
        }
    }

    private static void InsertStripContents(OleDbConnection connection, OleDbTransaction transaction, PlannedProjectStrip strip)
    {
        foreach (var element in strip.Elements)
        {
            InsertLdrElement(connection, transaction, element);
        }

        foreach (var riseFall in strip.RiseFalls)
        {
            InsertRiseFall(connection, transaction, riseFall);
        }
    }

    private static void InsertRiseFall(OleDbConnection connection, OleDbTransaction transaction, PlannedRiseFall riseFall)
    {
        using var command = new OleDbCommand(
            "INSERT INTO RiseFallTbl (RiseFallID, ElementID, StripID, [Check], [Index]) VALUES (?, ?, ?, ?, ?)",
            connection,
            transaction);
        Add(
            command,
            Int(riseFall.RiseFallId),
            Int(riseFall.ElementId),
            Int(riseFall.StripId),
            new OleDbParameter { OleDbType = OleDbType.Boolean, Value = true },
            Int(riseFall.Index));
        command.ExecuteNonQuery();
    }

    private static void DeleteStripWithContents(OleDbConnection connection, OleDbTransaction transaction, int stripId)
    {
        DeleteElementsOfStrip(connection, transaction, stripId);
        using var strip = new OleDbCommand("DELETE FROM LdrStrips WHERE StripID = ?", connection, transaction);
        Add(strip, Int(stripId));
        strip.ExecuteNonQuery();
    }

    private static void DeleteElementsOfStrip(OleDbConnection connection, OleDbTransaction transaction, int stripId)
    {
        var elementIds = new List<int>();
        using (var select = new OleDbCommand("SELECT ElmntID FROM LdrElements WHERE StripID = ?", connection, transaction))
        {
            Add(select, Int(stripId));
            using var reader = select.ExecuteReader();
            while (reader.Read())
            {
                elementIds.Add(ProjectDb.ToInt(reader[0]));
            }
        }

        using (var riseFalls = new OleDbCommand("DELETE FROM RiseFallTbl WHERE StripID = ?", connection, transaction))
        {
            Add(riseFalls, Int(stripId));
            riseFalls.ExecuteNonQuery();
        }

        foreach (var elementId in elementIds)
        {
            using var bindings = new OleDbCommand("DELETE FROM LdrElmsOprs WHERE ElmntID = ?", connection, transaction);
            Add(bindings, Int(elementId));
            bindings.ExecuteNonQuery();
        }

        using var elements = new OleDbCommand("DELETE FROM LdrElements WHERE StripID = ?", connection, transaction);
        Add(elements, Int(stripId));
        elements.ExecuteNonQuery();
    }

    private static void DeleteElement(OleDbConnection connection, OleDbTransaction transaction, int elementId)
    {
        using (var riseFalls = new OleDbCommand("DELETE FROM RiseFallTbl WHERE ElementID = ?", connection, transaction))
        {
            Add(riseFalls, Int(elementId));
            riseFalls.ExecuteNonQuery();
        }

        using (var bindings = new OleDbCommand("DELETE FROM LdrElmsOprs WHERE ElmntID = ?", connection, transaction))
        {
            Add(bindings, Int(elementId));
            bindings.ExecuteNonQuery();
        }

        using var element = new OleDbCommand("DELETE FROM LdrElements WHERE ElmntID = ?", connection, transaction);
        Add(element, Int(elementId));
        element.ExecuteNonQuery();
    }

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Szczebel zmieniony wymusza ponowną kompilację (CompileDirtyBit = -1). Gdy zmieniła się geometria lub typ elementów,
    // czyszczone są też bloby podręczne szczebla (te same puste wartości co przy wstawianiu zwykłego szczebla), żeby VisiLogic
    // przebudował je przy otwarciu projektu zamiast używać nieaktualnych.
    private static void MarkStripDirty(OleDbConnection connection, OleDbTransaction transaction, PlannedDirtyStrip dirty)
    {
        if (dirty.Height is int height)
        {
            // [INTENCJA I POWÓD DZIAŁANIA]
            // Wysokość szczebla rośnie, gdy gałąź równoległa lub pas wstawiony w drabinkę wychodzi poza dotychczasowy obrys.
            using var resize = new OleDbCommand("UPDATE LdrStrips SET Height = ? WHERE StripID = ?", connection, transaction);
            Add(resize, Int(height), Int(dirty.StripId));
            resize.ExecuteNonQuery();
        }

        if (!dirty.ClearCaches)
        {
            using var simple = new OleDbCommand("UPDATE LdrStrips SET CompileDirtyBit = ? WHERE StripID = ?", connection, transaction);
            Add(simple, Int(-1), Int(dirty.StripId));
            simple.ExecuteNonQuery();
            return;
        }

        using var command = new OleDbCommand(
            "UPDATE LdrStrips SET CompileDirtyBit = ?, TokensInfo = ?, StlViewInfo = ?, ProblemsInfo = ?, ProblemsType = ?, " +
            "JunctionsInfo = ?, JumpsInfo = ?, RiseFallInfo = ?, TokensAmount = ?, LdrBitsCount = ?, RiseFallElementInfo = ? WHERE StripID = ?",
            connection,
            transaction);
        Add(
            command,
            Int(-1),
            Binary(SingleByteZero),
            Binary(FourBytesZero),
            Binary(FourBytesZero),
            Int(0),
            Binary(TwoBytesZero),
            Binary(FourBytesZero),
            Binary(FourBytesZero),
            Int(0),
            Int(0),
            Binary(FourBytesZero),
            Int(dirty.StripId));
        command.ExecuteNonQuery();
    }

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Zbiór StripID funkcji w bazie musi być równy FinalOrder z plannera (bez duplikatów); inaczej plan rozjechał się z bazą
    // i wyjątek wycofuje całą transakcję. Numeracja w dwóch fazach (20000+i, potem i+1) omija ewentualny indeks unikalny
    // (FuncID, SeqNum); ShowNum jest równe SeqNum.
    private static void ApplyOrder(OleDbConnection connection, OleDbTransaction transaction, int funcId, IReadOnlyList<int> finalOrder)
    {
        var present = new List<int>();
        using (var select = new OleDbCommand("SELECT StripID FROM LdrStrips WHERE FuncID = ?", connection, transaction))
        {
            Add(select, Int(funcId));
            using var reader = select.ExecuteReader();
            while (reader.Read())
            {
                present.Add(ProjectDb.ToInt(reader[0]));
            }
        }

        var expected = new HashSet<int>(finalOrder);
        if (expected.Count != finalOrder.Count || present.Count != expected.Count || !expected.SetEquals(present))
        {
            throw new InvalidDataException($"Kolejność szczebli funkcji {funcId} z planu nie zgadza się z zawartością bazy; zapis wycofano.");
        }

        for (var phase = 0; phase < 2; phase++)
        {
            for (var i = 0; i < finalOrder.Count; i++)
            {
                var value = phase == 0 ? TemporaryRenumberBase + i : i + 1;
                using var update = new OleDbCommand("UPDATE LdrStrips SET SeqNum = ?, ShowNum = ? WHERE StripID = ?", connection, transaction);
                Add(update, Int(value), Int(value), Int(finalOrder[i]));
                update.ExecuteNonQuery();
            }
        }
    }
}
