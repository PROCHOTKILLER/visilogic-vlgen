using System.Globalization;
using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Inspection.Xref;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary>
/// <c>vlgen xref --file plik --operand "&lt;typ&gt; &lt;adres&gt;[-&lt;adres&gt;]" [--operand ...]</c> (tylko odczyt): gdzie operand jest użyty
/// w drabince, HMI i trendach oraz czy jest przypisany do sprzętu.
/// </summary>
internal static class XrefCommand
{
    private const string OperandOption = "--operand";

    public static ToolResult Run(string[] args, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(context);

        // [ARCHITEKTURA I ADR]
        // CliOptions trzyma jedną wartość na klucz, a xref przyjmuje wiele --operand, więc te opcje zbieramy tu ze skanu argumentów,
        // a resztę (np. --file) oddajemy do CliOptions.
        var operandTexts = new List<string>();
        var rest = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            if (!string.Equals(args[i], OperandOption, StringComparison.OrdinalIgnoreCase))
            {
                rest.Add(args[i]);
                continue;
            }

            if (i + 1 >= args.Length)
            {
                throw new UsageException("Opcja --operand wymaga wartości, np. --operand \"MB 257\" albo --operand \"MI 10-14\".");
            }

            operandTexts.Add(args[++i]);
        }

        var options = CliOptions.Parse([.. rest]);
        var file = options.Require("--file");
        if (operandTexts.Count == 0)
        {
            throw new UsageException("Brak wymaganej opcji --operand (np. --operand \"MB 257\" albo --operand \"MI 10-14\"; można podać wiele).");
        }

        var queries = new List<XrefOperandSpec>();
        foreach (var text in operandTexts)
        {
            if (!XrefOperandSpec.TryParse(text, out var spec, out var error))
            {
                throw new UsageException($"Opcja --operand: {error}.");
            }

            queries.Add(spec);
        }

        var xref = ProjectInspector.CrossReference(context.Database, file, queries);
        var report = xref.Report;

        // Xref nie zapisuje plików, więc --dry-run nie zmienia jego działania.
        var result = new ToolResult("xref") { DryRun = context.DryRun, Data = InspectionJson.ToJson(report) };
        foreach (var issue in xref.Issues)
        {
            result.Issues.Add(issue);
        }

        result.Summary["kind"] = report.Kind;
        result.Summary["queries"] = report.Queries.Count;
        result.Summary["ladderReads"] = report.Queries.Sum(q => q.Summary.Reads);
        result.Summary["ladderWrites"] = report.Queries.Sum(q => q.Summary.Writes);
        result.Summary["hmiUses"] = report.Queries.Sum(q => q.Summary.HmiUses);
        FillMessages(result, report);
        return result;
    }

    private static void FillMessages(ToolResult result, XrefReport report)
    {
        var messages = result.Messages;
        messages.Add($"Plik: {report.File} (rodzaj: {report.Kind})");
        foreach (var query in report.Queries)
        {
            messages.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"Zapytanie {query.Query}: odczyty {query.Summary.Reads}, zapisy {query.Summary.Writes}, HMI {query.Summary.HmiUses}, adresów w wyniku {query.Items.Count}"));
            foreach (var item in query.Items)
            {
                var head = string.Create(
                    CultureInfo.InvariantCulture,
                    $"  {item.Operand}: odczyty {item.Summary.Reads}, zapisy {item.Summary.Writes}, HMI {item.Summary.HmiUses}");
                if (item.Description is not null)
                {
                    head += $" // {item.Description}";
                }

                if (item.PowerUp is not null)
                {
                    head += $" power-up {item.PowerUp}";
                }

                if (item.HardwareIo)
                {
                    head += " [sprzęt I/O]";
                }

                messages.Add(head);
                foreach (var use in item.Ladder)
                {
                    messages.Add(string.Create(
                        CultureInfo.InvariantCulture,
                        $"    {use.Subroutine} szczebel {use.Rung} ({use.X},{use.Y}) {use.Element} {use.Pin} {use.Access}{(use.Inferred == true ? " (wywnioskowano)" : string.Empty)}"));
                }

                foreach (var use in item.Hmi)
                {
                    var where = use.Screen is { } screen
                        ? string.Create(CultureInfo.InvariantCulture, $"ekran {screen}{(use.ScreenName is null ? string.Empty : $" {use.ScreenName}")}")
                        : $"{use.Source} {use.OwnerId?.ToString(CultureInfo.InvariantCulture)}".TrimEnd();
                    messages.Add($"    HMI {where} {use.Purpose} {use.Access}");
                }
            }
        }
    }
}
