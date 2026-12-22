using System.Text;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Reporting;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Hardware;

/// <summary>
/// Catalog of hardware elements loaded from a directory of <c>HW Cfg\*.ini</c> files (by default <c>templates\hwcfg</c> next to vlgen.exe).
/// </summary>
/// <remarks>
/// [ARCHITECTURE AND ADR]
/// The catalog is read-only and independent of Jet databases, so it also works in tests without VisiLogic.
/// Problems (missing directory, unreadable file, duplicate model, Memory Linked IO count mismatch) are collected in a list
/// and do not stop loading of the remaining files.
/// </remarks>
public sealed class HardwareCatalog
{
    private const string IniExtension = ".ini";

    private readonly HardwareElement[] _elements;
    private readonly HardwareProblem[] _problems;

    private HardwareCatalog(string directoryPath, HardwareElement[] elements, HardwareProblem[] problems)
    {
        DirectoryPath = directoryPath;
        _elements = elements;
        _problems = problems;
    }

    /// <summary>Full path of the directory the elements were loaded from.</summary>
    public string DirectoryPath { get; }

    /// <summary>Elements sorted by <c>ElementModel</c> (letter case ignored).</summary>
    public IReadOnlyList<HardwareElement> Elements => _elements;

    /// <summary>Problems reported during loading (codes HWC001-HWC004).</summary>
    public IReadOnlyList<HardwareProblem> Problems => _problems;

    /// <summary>Loads all <c>*.ini</c> files from the directory (without subdirectories).</summary>
    /// <remarks>
    /// [ERROR HANDLING AND EDGE CASES]
    /// A missing directory is problem HWC001 (Error) and a logically empty catalog, not an exception. For a duplicated
    /// <c>ElementModel</c> the element from the file that comes first in name order stays and the other one is skipped with warning HWC003.
    /// </remarks>
    public static HardwareCatalog Load(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        var fullPath = Path.GetFullPath(directory);
        var problems = new List<HardwareProblem>();
        var elements = new List<HardwareElement>();

        if (!Directory.Exists(fullPath))
        {
            problems.Add(new HardwareProblem(
                ToolIssueSeverity.Error,
                HardwareIssueCodes.CatalogMissing,
                Msg.Format(CoreText.Hardware_CatalogMissing, fullPath),
                fullPath));
            return new HardwareCatalog(fullPath, [], [.. problems]);
        }

        string[] files;
        try
        {
            files = Directory.EnumerateFiles(fullPath)
                .Where(f => f.EndsWith(IniExtension, StringComparison.OrdinalIgnoreCase))
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            problems.Add(new HardwareProblem(
                ToolIssueSeverity.Error,
                HardwareIssueCodes.CatalogMissing,
                Msg.Format(CoreText.Hardware_CatalogUnreadable, fullPath, ex.Message),
                fullPath));
            return new HardwareCatalog(fullPath, [], [.. problems]);
        }

        var byModel = new Dictionary<string, HardwareElement>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            var name = Path.GetFileName(file);
            string text;
            try
            {
                text = File.ReadAllText(file, Encoding.Latin1);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                problems.Add(new HardwareProblem(
                    ToolIssueSeverity.Warning,
                    HardwareIssueCodes.FileUnreadable,
                    Msg.Format(CoreText.Hardware_FileUnreadable, ex.Message),
                    name));
                continue;
            }

            var parsed = HardwareIniReader.Parse(text, name);
            problems.AddRange(parsed.Problems);
            var element = parsed.Element;
            if (element is null)
            {
                continue;
            }

            if (!byModel.TryAdd(element.ElementModel, element))
            {
                problems.Add(new HardwareProblem(
                    ToolIssueSeverity.Warning,
                    HardwareIssueCodes.DuplicateModel,
                    Msg.Format(CoreText.Hardware_DuplicateModel, element.ElementModel, byModel[element.ElementModel].SourceFile),
                    name));
                continue;
            }

            if (element.MemoryLinkedIosCount != element.MemoryLinkedIos.Count)
            {
                problems.Add(new HardwareProblem(
                    ToolIssueSeverity.Warning,
                    HardwareIssueCodes.MemoryLinkedCountMismatch,
                    Msg.Format(CoreText.Hardware_MemoryLinkedCountMismatch, element.MemoryLinkedIosCount, element.MemoryLinkedIos.Count),
                    name));
            }

            elements.Add(element);
        }

        elements.Sort((a, b) => string.Compare(a.ElementModel, b.ElementModel, StringComparison.OrdinalIgnoreCase));
        return new HardwareCatalog(fullPath, [.. elements], [.. problems]);
    }

    /// <summary>Finds an element by <c>ElementModel</c> and, if there is none, by file name (with or without extension); letter case ignored.</summary>
    public HardwareElement? Find(string model)
    {
        if (string.IsNullOrWhiteSpace(model))
        {
            return null;
        }

        var name = model.Trim();
        var byModel = _elements.FirstOrDefault(e => string.Equals(e.ElementModel, name, StringComparison.OrdinalIgnoreCase));
        if (byModel is not null)
        {
            return byModel;
        }

        return _elements.FirstOrDefault(e =>
            string.Equals(e.SourceFile, name, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(Path.GetFileNameWithoutExtension(e.SourceFile), name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Elements compatible with the model (see <see cref="CompatibleWith(HardwareElement)"/>); an unknown model gives an empty list.</summary>
    public IReadOnlyList<HardwareElement> CompatibleWith(string model)
    {
        var element = Find(model);
        if (element is null)
        {
            return [];
        }

        return CompatibleWith(element);
    }

    /// <summary>Elements compatible with the given element, sorted by <c>ElementModel</c>.</summary>
    /// <remarks>
    /// [INTENT AND RATIONALE]
    /// Compatibility is a heuristic based on ini file fields, not vendor data: for a unit (Unit, IntegratedUnit) the compatible
    /// I/O configurations are IoConfiguration with the same PanelFamily (other than 0), and expansion modules (ExpansionModule)
    /// are compatible when the unit has ExpansionsPort = 1; for IoConfiguration the compatible units are Unit with the same PanelFamily (other than 0).
    /// [WARNINGS AND CONSEQUENCES]
    /// Panel families are broad (e.g. PanelFamily 1 contains V-570, V-1040, V530 and others), so the list may contain configurations
    /// that VisiLogic will not offer for a given unit; to be confirmed on reference projects. For expansion modules,
    /// UMI and unknown elements the list is empty. Modules are not checked for the number of slots or for power supply.
    /// </remarks>
    public IReadOnlyList<HardwareElement> CompatibleWith(HardwareElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        IEnumerable<HardwareElement> matches;
        switch (element.Kind)
        {
            case HardwareElementKind.Unit or HardwareElementKind.IntegratedUnit:
                matches = _elements.Where(e =>
                    (e.Kind == HardwareElementKind.IoConfiguration && element.PanelFamily != 0 && e.PanelFamily == element.PanelFamily) ||
                    (e.Kind == HardwareElementKind.ExpansionModule && element.ExpansionsPort == 1));
                break;
            case HardwareElementKind.IoConfiguration:
                matches = _elements.Where(e =>
                    e.Kind == HardwareElementKind.Unit && element.PanelFamily != 0 && e.PanelFamily == element.PanelFamily);
                break;
            default:
                return [];
        }

        return [.. matches.OrderBy(e => e.ElementModel, StringComparer.OrdinalIgnoreCase)];
    }
}
