using VisiLogicGenerators.Core.Hardware;

namespace VisiLogicGenerators.Tests;

// [INTENT AND RATIONALE]
// Shared access to the repository ini catalog for hardware rule and verifier tests; the catalog is searched for up the tree,
// so the tests work from Visual Studio and from the command line.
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
            $"src/VisiLogicGenerators.Cli/templates/hwcfg not found above {AppContext.BaseDirectory}.");
    }

    /// <summary>First pair of I/O configuration channels sharing the same physical point (direction and DestOperand).</summary>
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

        throw new InvalidOperationException("The catalog contains no pair of channels with a shared physical point.");
    }

    /// <summary>First pair of I/O configuration channels without a shared physical point (analog or different points).</summary>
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

        throw new InvalidOperationException("The catalog contains no I/O configuration with two analog inputs.");
    }
}
