namespace VisiLogicGenerators.Core.Hardware;

/// <summary>Rodzaj wejścia/wyjścia powiązanego z pamięcią (<c>Memory Linked IO</c>, pole <c>GeneralType</c> sekcji).</summary>
/// <remarks>
/// [OSTRZEŻENIA I KONSEKWENCJE]
/// Znaczenia 6 (Temperature), 9 (LoadCell) i 11 (FastOutput) są wstępne: wynikają z nazw modułów i komentarzy w plikach ini
/// i wymagają potwierdzenia na plikach REF_HW. Tak samo kody <see cref="HardwareMemoryLinkedIo.AvailableOptions"/>:
/// nie mają nazw i pozostają liczbami. Surowy <c>GeneralType</c> jest zawsze zachowany w <see cref="HardwareMemoryLinkedIo.GeneralType"/>.
/// </remarks>
public enum HardwareIoKind
{
    /// <summary>Wartość spoza znanej tabeli.</summary>
    Unknown = 0,

    /// <summary>Wejście analogowe, 3.</summary>
    AnalogInput,

    /// <summary>Wyjście analogowe, 4.</summary>
    AnalogOutput,

    /// <summary>Wejście szybkie (licznik HSC, częstotliwość), 5.</summary>
    HighSpeedInput,

    /// <summary>Wejście temperaturowe (wstępnie), 6.</summary>
    Temperature,

    /// <summary>Licznik z przeładowaniem (Reload), 7.</summary>
    CounterReload,

    /// <summary>Wyjście PWM (HSO), 8.</summary>
    Pwm,

    /// <summary>Wejście tensometryczne (wstępnie), 9.</summary>
    LoadCell,

    /// <summary>Szybkie wyjście, np. krokowe (wstępnie), 11.</summary>
    FastOutput,
}
