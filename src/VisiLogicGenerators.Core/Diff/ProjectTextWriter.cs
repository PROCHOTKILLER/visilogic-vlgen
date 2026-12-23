using System.Globalization;
using System.Text;
using VisiLogicGenerators.Core.Inspection;

namespace VisiLogicGenerators.Core.Diff;

/// <summary>Stable text form of a project for <c>git diff</c> (<c>vlgen textconv</c>).</summary>
/// <remarks>
/// [ARCHITECTURE AND ADR]
/// The output depends only on the project content: no paths, no rung numbers and no reference counts, so a change in one
/// place does not move other lines. It is always English and invariant, with LF line endings, because git compares and
/// caches it regardless of the language of the user.
/// </remarks>
public static class ProjectTextWriter
{
    public const string Header = "# vlgen textconv 1";

    /// <summary>Writes a report read with all sections and the ladder; empty sections are omitted.</summary>
    public static string Write(InspectionReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var text = new StringBuilder();
        Line(text, Header);
        WriteHardware(text, report.Hardware);
        WriteOperands(text, report);
        WriteLadder(text, report.Ladder);
        WriteDisplays(text, report.Displays);
        WriteTrends(text, report.Trends);
        WriteTables(text, report.DataTables);
        return text.ToString();
    }

    private static void WriteHardware(StringBuilder text, HardwareInfo? hardware)
    {
        if (hardware is null || (hardware.PlcModel is null && hardware.Elements.Count == 0))
        {
            return;
        }

        Line(text, "## hardware");
        if (hardware.PlcModel is { } model)
        {
            Line(text, "model: " + Escape(model));
        }

        var elements = ProjectDiffBuilder.KeyElements(hardware);
        foreach (var (key, item) in elements.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var element = item.Element;
            Fields(
                text,
                "element " + key + " | " + Escape(element.Model),
                ("inputsPnp", element.InputsPnp),
                ("outputsPnp", element.OutputsPnp),
                ("inputs", ProjectDiffBuilder.RangesText(element.Inputs)),
                ("outputs", ProjectDiffBuilder.RangesText(element.Outputs)));
        }

        foreach (var (key, item) in ProjectDiffBuilder.KeyAssignments(elements).OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var linked = item.Linked;
            Fields(
                text,
                "assignment " + key,
                ("ioType", Number(linked.IoType)),
                ("mode", linked.Mode),
                ("filter", linked.Filter),
                ("fast", linked.Fast is { } fast ? (fast ? "true" : "false") : null),
                ("operands", ProjectDiffBuilder.BindingsText(linked)));
        }
    }

    private static void WriteOperands(StringBuilder text, InspectionReport report)
    {
        var operands = ProjectDiffBuilder.FlattenOperands(report);
        if (operands.Count == 0)
        {
            return;
        }

        Line(text, "## operands");
        var ordered = operands
            .OrderBy(p => OperandTypeCodes.OrderOf(p.Key.Type))
            .ThenBy(p => p.Key.Type, StringComparer.Ordinal)
            .ThenBy(p => p.Key.Address);
        foreach (var (key, info) in ordered)
        {
            Line(text, key.Type + " " + Number(key.Address) + " | " + Escape(info.Description) + " | " + Escape(info.PowerUp));
        }
    }

    private static void WriteLadder(StringBuilder text, IReadOnlyList<LadderSubroutineInfo>? ladder)
    {
        if (ladder is not { Count: > 0 })
        {
            return;
        }

        Line(text, "## ladder");
        foreach (var subroutine in ladder.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Name, StringComparer.Ordinal))
        {
            Line(text, "subroutine " + Escape(subroutine.Name));
            foreach (var rung in subroutine.Rungs.OrderBy(r => r.Number))
            {
                Line(text, "rung " + (rung.StripId is { } id ? Number(id) : "-"));
                if (!string.IsNullOrEmpty(rung.Comment))
                {
                    Line(text, "comment: " + Escape(rung.Comment));
                }

                if (!string.IsNullOrEmpty(rung.Label))
                {
                    Line(text, "label: " + Escape(rung.Label));
                }

                var lines = rung.Elements.Select(e => Escape(ProjectDiffBuilder.RungLine(e))).ToList();
                lines.Sort(StringComparer.Ordinal);
                foreach (var line in lines)
                {
                    Line(text, line);
                }
            }
        }
    }

    private static void WriteDisplays(StringBuilder text, IReadOnlyList<DisplayInfo>? displays)
    {
        if (displays is not { Count: > 0 })
        {
            return;
        }

        Line(text, "## displays");
        foreach (var screen in displays.OrderBy(d => d.Id))
        {
            Line(text, "screen " + Number(screen.Id) + " " + Escape(screen.Name));
            foreach (var element in (screen.Details ?? []).OrderBy(e => e.Id))
            {
                Line(text, "element " + Number(element.Id) + " " + Escape(element.TypeName));
                foreach (var (field, value) in ProjectDiffBuilder.ElementValues(screen.Id, element))
                {
                    // The screen is already given by the heading above.
                    if (value is not null && field != "screen")
                    {
                        Line(text, "  " + field + "=" + Escape(value));
                    }
                }
            }
        }
    }

    private static void WriteTrends(StringBuilder text, IReadOnlyList<TrendInfo>? trends)
    {
        if (trends is not { Count: > 0 })
        {
            return;
        }

        Line(text, "## trends");
        foreach (var trend in trends.OrderBy(t => t.Id))
        {
            Fields(
                text,
                "trend " + Number(trend.Id) + " | " + Escape(trend.Name),
                ("samplingInterval", Number(trend.SamplingInterval)),
                ("historyPoints", Number(trend.HistoryPoints)),
                ("curves", Number(trend.Curves)));
        }
    }

    private static void WriteTables(StringBuilder text, IReadOnlyList<DataTableInfo>? tables)
    {
        if (tables is not { Count: > 0 })
        {
            return;
        }

        Line(text, "## data tables");
        foreach (var table in tables.OrderBy(t => t.Id))
        {
            Fields(
                text,
                "table " + Number(table.Id) + " " + Escape(table.Name),
                ("rows", table.Rows.ToString(CultureInfo.InvariantCulture)),
                ("partOfProject", table.PartOfProject ? "true" : "false"));
            foreach (var column in table.Columns.OrderBy(c => c.Id))
            {
                Fields(
                    text,
                    "  column " + Number(column.Id) + " " + Escape(column.Name),
                    ("type", column.Type),
                    ("elements", Number(column.Elements)),
                    ("bytes", Number(column.Bytes)));
            }
        }
    }

    // One line "head | name=value | ..."; fields without a value are left out.
    private static void Fields(StringBuilder text, string head, params (string Name, string? Value)[] fields)
    {
        text.Append(head);
        foreach (var (name, value) in fields)
        {
            if (value is not null)
            {
                text.Append(" | ").Append(name).Append('=').Append(Escape(value));
            }
        }

        text.Append('\n');
    }

    private static void Line(StringBuilder text, string line) => text.Append(line).Append('\n');

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    // A value never breaks its line: backslash and control characters are written as escapes.
    private static string Escape(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var result = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            switch (c)
            {
                case '\\':
                    result.Append(@"\\");
                    break;
                case '\n':
                    result.Append(@"\n");
                    break;
                case '\r':
                    result.Append(@"\r");
                    break;
                case '\t':
                    result.Append(@"\t");
                    break;
                default:
                    if (char.IsControl(c))
                    {
                        result.Append(@"\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        result.Append(c);
                    }

                    break;
            }
        }

        return result.ToString();
    }
}
