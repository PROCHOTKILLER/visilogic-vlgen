using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>Kontrola funkcji manifestu względem schematu bazy projektu (PRJ042).</summary>
public static partial class ProjectPlanner
{
    private sealed partial class Builder
    {
        // [ARCHITEKTURA I ADR]
        // Rodziny V130 (Compact) i legacy (DatabaseVersion 28) obsługują operandy, podprogramy, wywołania i sekcję ladder,
        // ale ekrany HMI i trendy mają inny schemat, którego writer jeszcze nie zapisuje. Kontrola jest jednym przebiegiem
        // na końcu planowania, więc nie zmienia kolejności ani wyniku wcześniejszych sprawdzeń. Snapshot bez profilu
        // (Schema = null) oznacza pełny schemat bieżącej rodziny i nie podlega ograniczeniom.
        private void CheckSchemaFeatures()
        {
            var schema = _snapshot.Schema;
            if (schema is null)
            {
                return;
            }

            var limitedFamily = schema.Family is ProjectSchemaFamily.Compact or ProjectSchemaFamily.Legacy;

            if (_manifest.Displays is not null && limitedFamily)
            {
                Error(
                    ProjectIssueCodes.SchemaFeatureUnsupported,
                    $"Ekrany HMI w rodzinie {schema.Describe()} nie są jeszcze obsługiwane.",
                    "displays");
            }

            if (_manifest.Trends.Count > 0 && (!schema.HasTrends || limitedFamily))
            {
                Error(
                    ProjectIssueCodes.SchemaFeatureUnsupported,
                    $"Trendy w rodzinie {schema.Describe()} nie są obsługiwane (schemat bazy: {(schema.HasTrends ? "inny układ trendów" : "brak tabel Trends i Curves")}).",
                    "trends");
            }

            if (schema.HasRiseFall)
            {
                return;
            }

            // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
            // Bez RiseFallTbl styk zboczowy (202, 203) nie ma gdzie zapisać indeksu zbocza; zgłaszamy go z nazwą podprogramu
            // i numerem szczebla (pozycja na liście szczebli zapisywanych w danym podprogramie, od 1).
            foreach (var function in _functions)
            {
                for (var i = 0; i < function.Strips.Count; i++)
                {
                    if (function.Strips[i].RiseFalls.Count > 0)
                    {
                        ReportEdgeContact(function.Name, i + 1);
                    }
                }
            }

            foreach (var edit in _ladderEdits)
            {
                var reported = new HashSet<int>();
                foreach (var rise in edit.RiseFallsAdded)
                {
                    if (!reported.Add(rise.StripId))
                    {
                        continue;
                    }

                    var number = RungNumberOf(edit.NewStrips, rise.StripId) ?? RungNumberOf(edit.ReplacedStrips, rise.StripId);
                    ReportEdgeContact(edit.Name, number);
                }

                foreach (var strip in edit.NewStrips.Concat(edit.ReplacedStrips))
                {
                    if (strip.RiseFalls.Count > 0 && reported.Add(strip.StripId))
                    {
                        ReportEdgeContact(edit.Name, RungNumberOf(edit.NewStrips, strip.StripId) ?? RungNumberOf(edit.ReplacedStrips, strip.StripId));
                    }
                }
            }
        }

        private static int? RungNumberOf(IReadOnlyList<PlannedProjectStrip> strips, int stripId)
        {
            for (var i = 0; i < strips.Count; i++)
            {
                if (strips[i].StripId == stripId)
                {
                    return i + 1;
                }
            }

            return null;
        }

        private void ReportEdgeContact(string subroutine, int? rung)
        {
            var place = rung is { } number ? $"podprogram '{subroutine}', szczebel {number}" : $"podprogram '{subroutine}'";
            Error(
                ProjectIssueCodes.SchemaFeatureUnsupported,
                "Styki zboczowe (narastające i opadające) wymagają tabeli RiseFallTbl, której brak w schemacie bazy projektu.",
                place);
        }
    }
}
