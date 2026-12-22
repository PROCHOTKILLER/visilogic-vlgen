using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Reporting;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>Check of the manifest features against the database schema of the project (PRJ042).</summary>
public static partial class ProjectPlanner
{
    private sealed partial class Builder
    {
        // [ARCHITECTURE AND ADR]
        // The V130 (Compact) and legacy (DatabaseVersion 28) families support operands, subroutines, calls and the ladder section,
        // but HMI screens and trends have a different schema that the writer does not write yet. The check is a single pass
        // at the end of planning, so it does not change the order or the result of earlier checks. A snapshot without a profile
        // (Schema = null) means the full schema of the current family and is not subject to restrictions.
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
                    Msg.Format(ProjectText.Schema_HmiUnsupported, schema.Describe()),
                    "displays");
            }

            if (_manifest.Trends.Count > 0 && (!schema.HasTrends || limitedFamily))
            {
                Error(
                    ProjectIssueCodes.SchemaFeatureUnsupported,
                    Msg.Format(schema.HasTrends ? ProjectText.Schema_TrendsOtherLayout : ProjectText.Schema_TrendsNoTables, schema.Describe()),
                    "trends");
            }

            if (schema.HasRiseFall)
            {
                return;
            }

            // [ERROR HANDLING AND EDGE CASES]
            // Without RiseFallTbl an edge contact (202, 203) has nowhere to store the edge index; we report it with the subroutine name
            // and the rung number (position on the list of rungs written in the given subroutine, from 1).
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
            var place = rung is { } number
                ? Msg.Format(ProjectText.Schema_PlaceSubroutineRung, subroutine, number)
                : Msg.Format(ProjectText.Planner_PlaceSubroutine, subroutine);
            Error(
                ProjectIssueCodes.SchemaFeatureUnsupported,
                ProjectText.Schema_EdgeContactsUnsupported,
                place);
        }
    }
}
