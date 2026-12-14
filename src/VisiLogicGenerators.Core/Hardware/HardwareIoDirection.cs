namespace VisiLogicGenerators.Core.Hardware;

/// <summary>Kierunek fizycznego punktu szybkiego wejścia lub wyjścia kanału Memory Linked IO.</summary>
public enum HardwareIoDirection
{
    /// <summary>Szybkie wejście (HSC, HSC z przeładowaniem).</summary>
    Input,

    /// <summary>Szybkie wyjście (PWM, sterowanie krokowe).</summary>
    Output,
}
