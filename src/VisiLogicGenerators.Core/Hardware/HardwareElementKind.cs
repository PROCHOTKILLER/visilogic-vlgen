namespace VisiLogicGenerators.Core.Hardware;

/// <summary>Rodzaj elementu sprzętowego z pliku <c>HW Cfg\*.ini</c> (pole <c>GeneralType</c> sekcji <c>Details of Element</c>).</summary>
/// <remarks>
/// [OSTRZEŻENIA I KONSEKWENCJE]
/// Surowy <c>GeneralType</c> jest zawsze zachowany w <see cref="HardwareElement.GeneralType"/>; wartość spoza tabeli daje <see cref="Unknown"/>.
/// </remarks>
public enum HardwareElementKind
{
    /// <summary>Wartość spoza znanej tabeli.</summary>
    Unknown = 0,

    /// <summary>Jednostka (kontroler/panel), <c>GeneralType</c> 1.</summary>
    Unit,

    /// <summary>Konfiguracja I/O jednostki albo snap-in, <c>GeneralType</c> 2.</summary>
    IoConfiguration,

    /// <summary>Moduł rozszerzeń I/O, <c>GeneralType</c> 3.</summary>
    ExpansionModule,

    /// <summary>Jednostka ze zintegrowanym I/O (np. V570-57-T34), <c>GeneralType</c> 5.</summary>
    IntegratedUnit,

    /// <summary>Panel UMI, <c>GeneralType</c> 7.</summary>
    Umi,
}
