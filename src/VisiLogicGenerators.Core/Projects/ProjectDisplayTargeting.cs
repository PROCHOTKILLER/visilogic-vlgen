using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.HmiDisplays;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>Adjusts the screens of a resolved manifest to the schema family and panel of the target project.</summary>
/// <remarks>
/// [ARCHITECTURE AND ADR]
/// The manifest is resolved before the project is read, with the color panel rules. Compact and legacy projects have
/// monochrome panels, so their screens are resolved again from the definition, with the fonts of the project.
/// </remarks>
public static class ProjectDisplayTargeting
{
    public static ResolvedProjectManifest Apply(ResolvedProjectManifest manifest, ProjectSnapshot snapshot, string? panelModel, string source)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(source);

        if (manifest.Displays is not { Definition: { } definition } displays)
        {
            return manifest;
        }

        var family = snapshot.Schema?.Family;
        if (family is not (ProjectSchemaFamily.Compact or ProjectSchemaFamily.Legacy))
        {
            if (displays.Deferred is { } deferred)
            {
                var errors = new DefinitionErrors();
                foreach (var issue in deferred.Issues)
                {
                    var location = string.IsNullOrEmpty(issue.Location)
                        ? ProjectManifest.DisplaysLocation
                        : $"{ProjectManifest.DisplaysLocation}, {issue.Location}";
                    errors.Add(location, issue.Message);
                }

                errors.ThrowIfAny(source);
            }

            return manifest;
        }

        var flavor = family == ProjectSchemaFamily.Compact ? HmiFlavor.Compact : HmiFlavor.Legacy;
        var panel = HmiPanel.TryCreate(flavor, panelModel, ReadFonts(snapshot, flavor));

        // [ERROR HANDLING AND EDGE CASES]
        // Without a supported panel no screens are planned; the planner reports the unsupported schema feature.
        if (panel is null)
        {
            return manifest with
            {
                Displays = displays with { Specs = [], TrendNames = [], Deferred = null, Flavor = HmiFlavor.Color },
            };
        }

        var specs = HmiPanelResolver.Resolve(definition, panel, source);
        var trendNames = specs
            .Select(s => (IReadOnlyList<string?>)new string?[s.Elements.Count])
            .ToList();
        var screen = definition.HasScreen && HmiScreen.TryParseMono(definition.Screen, out var declared) ? declared : panel.Screen;
        return manifest with
        {
            Displays = displays with
            {
                Specs = specs,
                TrendNames = trendNames,
                Screen = screen,
                ScreenDeclared = true,
                Deferred = null,
                Flavor = flavor,
            },
        };
    }

    private static Dictionary<int, HmiFontMetrics> ReadFonts(ProjectSnapshot snapshot, HmiFlavor flavor)
    {
        var fonts = new Dictionary<int, HmiFontMetrics>();
        foreach (var (id, data) in snapshot.HmiFonts)
        {
            var metrics = flavor == HmiFlavor.Compact ? HmiFontMetrics.Parse(data) : HmiFontMetrics.ParseLegacy(data);
            if (metrics is not null)
            {
                fonts[id] = metrics;
            }
        }

        return fonts;
    }
}
