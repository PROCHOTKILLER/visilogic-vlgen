using System.Text;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Core.Hardware;

/// <summary>
/// Katalog elementów sprzętowych wczytany z katalogu plików <c>HW Cfg\*.ini</c> (domyślnie <c>templates\hwcfg</c> obok vlgen.exe).
/// </summary>
/// <remarks>
/// [ARCHITEKTURA I ADR]
/// Katalog jest tylko do odczytu i niezależny od baz Jet, więc działa także w testach bez VisiLogic.
/// Problemy (brak katalogu, nieczytelny plik, duplikat modelu, niezgodna liczba Memory Linked IO) są zbierane na liście
/// i nie przerywają wczytywania pozostałych plików.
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

    /// <summary>Pełna ścieżka katalogu, z którego wczytano elementy.</summary>
    public string DirectoryPath { get; }

    /// <summary>Elementy posortowane po <c>ElementModel</c> (bez rozróżniania wielkości liter).</summary>
    public IReadOnlyList<HardwareElement> Elements => _elements;

    /// <summary>Problemy zgłoszone przy wczytywaniu (kody HWC001-HWC004).</summary>
    public IReadOnlyList<HardwareProblem> Problems => _problems;

    /// <summary>Wczytuje wszystkie pliki <c>*.ini</c> z katalogu (bez podkatalogów).</summary>
    /// <remarks>
    /// [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    /// Brak katalogu to problem HWC001 (Error) i pusty katalog logiczny, a nie wyjątek. Przy zduplikowanym <c>ElementModel</c>
    /// zostaje element z pliku wcześniejszego w kolejności nazw, a drugi jest pomijany z ostrzeżeniem HWC003.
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
                $"Katalog sprzętu nie istnieje: {fullPath}",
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
                $"Nie udało się odczytać katalogu sprzętu {fullPath}: {ex.Message}",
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
                    $"Nie udało się odczytać pliku: {ex.Message}",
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
                    $"ElementModel '{element.ElementModel}' występuje też w pliku {byModel[element.ElementModel].SourceFile}; plik pominięto.",
                    name));
                continue;
            }

            if (element.MemoryLinkedIosCount != element.MemoryLinkedIos.Count)
            {
                problems.Add(new HardwareProblem(
                    ToolIssueSeverity.Warning,
                    HardwareIssueCodes.MemoryLinkedCountMismatch,
                    $"MemoryLinkedIOsCount = {element.MemoryLinkedIosCount}, a w pliku jest sekcji Memory Linked IO: {element.MemoryLinkedIos.Count}.",
                    name));
            }

            elements.Add(element);
        }

        elements.Sort((a, b) => string.Compare(a.ElementModel, b.ElementModel, StringComparison.OrdinalIgnoreCase));
        return new HardwareCatalog(fullPath, [.. elements], [.. problems]);
    }

    /// <summary>Znajduje element po <c>ElementModel</c>, a gdy go nie ma, po nazwie pliku (z rozszerzeniem lub bez); bez rozróżniania wielkości liter.</summary>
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

    /// <summary>Elementy zgodne z modelem (patrz <see cref="CompatibleWith(HardwareElement)"/>); nieznany model daje pustą listę.</summary>
    public IReadOnlyList<HardwareElement> CompatibleWith(string model)
    {
        var element = Find(model);
        if (element is null)
        {
            return [];
        }

        return CompatibleWith(element);
    }

    /// <summary>Elementy zgodne z podanym elementem, posortowane po <c>ElementModel</c>.</summary>
    /// <remarks>
    /// [INTENCJA I POWÓD DZIAŁANIA]
    /// Zgodność to heurystyka z pól plików ini, a nie dane producenta: dla jednostki (Unit, IntegratedUnit) zgodne konfiguracje I/O
    /// to IoConfiguration z tym samym PanelFamily (różnym od 0), a moduły rozszerzeń (ExpansionModule) są zgodne, gdy jednostka ma
    /// ExpansionsPort = 1; dla IoConfiguration zgodne jednostki to Unit z tym samym PanelFamily (różnym od 0).
    /// [OSTRZEŻENIA I KONSEKWENCJE]
    /// Rodziny panelu są szerokie (np. PanelFamily 1 mają V-570, V-1040, V530 i inne), więc lista może zawierać konfiguracje,
    /// których VisiLogic nie zaproponuje dla danej jednostki; do potwierdzenia na projektach referencyjnych. Dla modułów
    /// rozszerzeń, UMI i elementów nieznanych lista jest pusta. Moduły nie są sprawdzane pod kątem liczby slotów ani zasilania.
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
