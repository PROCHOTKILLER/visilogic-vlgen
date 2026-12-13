using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary><c>vlgen display --input def.json --output plik.vld [--templates katalog]</c></summary>
internal static class DisplayCommand
{
    public static ToolResult Run(string[] args, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var options = CliOptions.Parse(args);
        var input = options.Require("--input");
        var output = options.Require("--output");
        var templates = options.Get("--templates") ?? context.TemplatesDirectory;

        var definition = HmiDisplayDefinition.Load(input);
        var specs = definition.Resolve(Path.GetFileName(input));
        var plan = HmiPlanner.Plan(specs, definition.EffectiveScreen);

        var result = new ToolResult("display") { DryRun = context.DryRun };

        // [OSTRZEŻENIA I KONSEKWENCJE]
        // Pole 'trend' elementu ma sens tylko w manifeście polecenia project (trendy zapisuje się do bazy projektu);
        // polecenie display je ignoruje, więc użytkownik dostaje ostrzeżenie zamiast cichego pominięcia.
        var ignored = (definition.Displays ?? [])
            .SelectMany(d => d.Elements ?? [])
            .Count(e => !string.IsNullOrWhiteSpace(e.Trend));
        if (ignored > 0)
        {
            result.Issues.Add(new ToolIssue(
                ToolIssueSeverity.Warning,
                "DISPLAY_TREND_IGNORED",
                $"Pole 'trend' jest ignorowane przez polecenie display ({ignored.ToString(System.Globalization.CultureInfo.InvariantCulture)}); trendy obsługuje polecenie project."));
        }

        var fullPath = Path.GetFullPath(output);
        result.Summary["screen"] = definition.EffectiveScreen.ToString();
        result.Summary["displays"] = plan.Displays.Count;
        result.Summary["elements"] = plan.Elements.Count;
        result.Summary["jumps"] = plan.Jumps.Count;

        // [INTENCJA I POWÓD DZIAŁANIA]
        // Dry-run waliduje definicję, planuje ekrany i sprawdza obecność szablonu .udb; sam zapis (kopia bazy i pakowanie) jest pomijany.
        if (context.DryRun)
        {
            var templatePath = Path.Combine(templates, "template_hmi_buffer.udb");
            if (!File.Exists(templatePath))
            {
                throw new FileNotFoundException($"Brak szablonu ekranów HMI: {templatePath}", templatePath);
            }

            result.Messages.Add(
                $"Dry-run: ekranów: {plan.Displays.Count}, elementów: {plan.Elements.Count}, skoków: {plan.Jumps.Count}; nie zapisano: {fullPath}");
            return result;
        }

        HmiVldWriter.Write(context.Database, templates, output, plan);
        result.Outputs.Add(new ToolOutput(fullPath, "vld"));
        result.Messages.Add(
            $"Zapisano ekranów: {plan.Displays.Count}, elementów: {plan.Elements.Count}, skoków: {plan.Jumps.Count}: {fullPath}");
        return result;
    }
}
