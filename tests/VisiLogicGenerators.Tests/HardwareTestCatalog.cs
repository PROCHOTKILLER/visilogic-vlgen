using VisiLogicGenerators.Core.Hardware;

namespace VisiLogicGenerators.Tests;

// [INTENCJA I POWÓD DZIAŁANIA]
// Wspólny dostęp do katalogu ini z repozytorium dla testów reguł sprzętowych i weryfikatora; katalog szukamy w górę drzewa,
// dzięki czemu testy działają z Visual Studio i z wiersza poleceń.
internal static class HardwareTestCatalog
{
    private static readonly Lazy<HardwareCatalog> Shared = new(() => HardwareCatalog.Load(Directory()));

    public static HardwareCatalog Catalog => Shared.Value;

    public static string Directory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "src", "VisiLogicGenerators.Cli", "templates", "hwcfg");
            if (System.IO.Directory.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException(
            $"Nie znaleziono src/VisiLogicGenerators.Cli/templates/hwcfg powyżej {AppContext.BaseDirectory}.");
    }

    /// <summary>Pierwsza para kanałów konfiguracji I/O dzieląca ten sam punkt fizyczny (kierunek i DestOperand).</summary>
    public static (HardwareElement Element, HardwareMemoryLinkedIo First, HardwareMemoryLinkedIo Second) FindSharedPointPair()
    {
        foreach (var element in Catalog.Elements.Where(e => e.Kind == HardwareElementKind.IoConfiguration))
        {
            var physical = element.MemoryLinkedIos
                .Where(m => m.DestOperand >= 0 && HardwareRules.PhysicalDirection(m.Kind) is not null)
                .ToList();
            foreach (var first in physical)
            {
                var second = physical.FirstOrDefault(m =>
                    m.IoGeneralIndex != first.IoGeneralIndex
                    && m.DestOperand == first.DestOperand
                    && HardwareRules.PhysicalDirection(m.Kind) == HardwareRules.PhysicalDirection(first.Kind));
                if (second is not null)
                {
                    return (element, first, second);
                }
            }
        }

        throw new InvalidOperationException("Katalog nie zawiera pary kanałów ze wspólnym punktem fizycznym.");
    }

    /// <summary>Pierwsza para kanałów konfiguracji I/O bez wspólnego punktu fizycznego (analogowe lub różne punkty).</summary>
    public static (HardwareElement Element, HardwareMemoryLinkedIo First, HardwareMemoryLinkedIo Second) FindIndependentPair()
    {
        foreach (var element in Catalog.Elements.Where(e => e.Kind == HardwareElementKind.IoConfiguration))
        {
            var analog = element.MemoryLinkedIos.Where(m => m.Kind == HardwareIoKind.AnalogInput && m.AvailableOptions.Count > 0).ToList();
            if (analog.Count >= 2)
            {
                return (element, analog[0], analog[1]);
            }
        }

        throw new InvalidOperationException("Katalog nie zawiera konfiguracji I/O z dwoma wejściami analogowymi.");
    }
}
