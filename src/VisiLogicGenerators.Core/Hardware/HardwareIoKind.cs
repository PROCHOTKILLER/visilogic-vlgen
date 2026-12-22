namespace VisiLogicGenerators.Core.Hardware;

/// <summary>Kind of a memory linked input/output (<c>Memory Linked IO</c>, field <c>GeneralType</c> of the section).</summary>
/// <remarks>
/// [WARNINGS AND CONSEQUENCES]
/// The meanings of 6 (Temperature), 9 (LoadCell) and 11 (FastOutput) are preliminary: they follow from module names and comments
/// in ini files and need confirmation on the REF_HW files. The same applies to the <see cref="HardwareMemoryLinkedIo.AvailableOptions"/>
/// codes: they have no names and stay numbers. The raw <c>GeneralType</c> is always kept in <see cref="HardwareMemoryLinkedIo.GeneralType"/>.
/// </remarks>
public enum HardwareIoKind
{
    /// <summary>Value outside the known table.</summary>
    Unknown = 0,

    /// <summary>Analog input, 3.</summary>
    AnalogInput,

    /// <summary>Analog output, 4.</summary>
    AnalogOutput,

    /// <summary>High speed input (HSC counter, frequency), 5.</summary>
    HighSpeedInput,

    /// <summary>Temperature input (preliminary), 6.</summary>
    Temperature,

    /// <summary>Counter with reload (Reload), 7.</summary>
    CounterReload,

    /// <summary>PWM output (HSO), 8.</summary>
    Pwm,

    /// <summary>Load cell input (preliminary), 9.</summary>
    LoadCell,

    /// <summary>High speed output, e.g. stepper (preliminary), 11.</summary>
    FastOutput,
}
