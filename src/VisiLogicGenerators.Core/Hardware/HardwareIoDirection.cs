namespace VisiLogicGenerators.Core.Hardware;

/// <summary>Direction of the physical high speed input or output point of a Memory Linked IO channel.</summary>
public enum HardwareIoDirection
{
    /// <summary>High speed input (HSC, HSC with reload).</summary>
    Input,

    /// <summary>High speed output (PWM, stepper control).</summary>
    Output,
}
