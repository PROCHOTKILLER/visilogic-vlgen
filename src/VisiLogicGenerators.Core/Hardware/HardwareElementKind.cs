namespace VisiLogicGenerators.Core.Hardware;

/// <summary>Hardware element kind from a <c>HW Cfg\*.ini</c> file (field <c>GeneralType</c> of section <c>Details of Element</c>).</summary>
/// <remarks>
/// [WARNINGS AND CONSEQUENCES]
/// The raw <c>GeneralType</c> is always kept in <see cref="HardwareElement.GeneralType"/>; a value outside the table gives <see cref="Unknown"/>.
/// </remarks>
public enum HardwareElementKind
{
    /// <summary>Value outside the known table.</summary>
    Unknown = 0,

    /// <summary>Unit (controller/panel), <c>GeneralType</c> 1.</summary>
    Unit,

    /// <summary>I/O configuration of a unit or a snap-in, <c>GeneralType</c> 2.</summary>
    IoConfiguration,

    /// <summary>I/O expansion module, <c>GeneralType</c> 3.</summary>
    ExpansionModule,

    /// <summary>Unit with integrated I/O (e.g. V570-57-T34), <c>GeneralType</c> 5.</summary>
    IntegratedUnit,

    /// <summary>UMI panel, <c>GeneralType</c> 7.</summary>
    Umi,
}
