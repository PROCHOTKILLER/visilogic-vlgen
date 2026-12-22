namespace VisiLogicGenerators.Core.Hardware;

/// <summary>Operand slot (<c>Details of Operand n k</c>) of a memory linked input/output.</summary>
/// <param name="Index">Slot number k from the section header.</param>
/// <param name="OperandType">Operand type (<c>OperandType</c>).</param>
/// <param name="EnableTypes">Allowed operand types (<c>OperandEnableTypes</c>).</param>
/// <param name="CaptionType">Caption kind (<c>OperandCaptionType</c>).</param>
public sealed record HardwareOperandSlot(int Index, int OperandType, IReadOnlyList<int> EnableTypes, int CaptionType);

/// <summary>Memory linked input/output (<c>Details of Memory Linked IO n</c>).</summary>
/// <param name="SectionIndex">Number n from the section header (operand sections are attached to it).</param>
/// <param name="IoGeneralIndex">Field <c>IOGeneralIndex</c>.</param>
/// <param name="GeneralType">Raw <c>GeneralType</c>.</param>
/// <param name="Kind">Kind derived from <paramref name="GeneralType"/> (preliminary meanings, see <see cref="HardwareIoKind"/>).</param>
/// <param name="IoIndexForType">Input/output number within the kind (<c>IOIndexForType</c>).</param>
/// <param name="AvailableOptions">Codes of available options; they have no names.</param>
/// <param name="OperandsCount">Declared number of operands (may exceed the number of operand sections).</param>
/// <param name="DestOperand">Field <c>DestOperand</c>.</param>
/// <param name="Operands">Operand sections actually present in the file.</param>
public sealed record HardwareMemoryLinkedIo(
    int SectionIndex,
    int IoGeneralIndex,
    int GeneralType,
    HardwareIoKind Kind,
    int IoIndexForType,
    IReadOnlyList<int> AvailableOptions,
    int OperandsCount,
    int DestOperand,
    IReadOnlyList<HardwareOperandSlot> Operands);

/// <summary>Hardware element read from one <c>HW Cfg\*.ini</c> file (section <c>Details of Element</c> and subsections).</summary>
/// <param name="SourceFile">File name or another source name.</param>
/// <param name="VersionNumber">Field <c>VesionNumber</c> (the vendor typo is kept in the file, not in the model).</param>
/// <param name="GeneralType">Raw <c>GeneralType</c>.</param>
/// <param name="Kind">Kind derived from <paramref name="GeneralType"/>.</param>
/// <param name="ElementModel">Model name (catalog key).</param>
/// <param name="ExpansionsPort">1 when the element has an expansion port.</param>
/// <param name="InternalAdapter">Field <c>InternalAdapter</c>.</param>
/// <param name="DigitalInputsCount">Number of digital inputs.</param>
/// <param name="DigitalInputsPnpStatus">Raw text of <c>DigitalInputsPNPStatus</c> (e.g. <c>12X1</c>).</param>
/// <param name="DigitalOutputsCount">Number of digital outputs.</param>
/// <param name="DigitalOutputsPnpStatus">Raw text of <c>DigitalOutputsPNPStatus</c> (e.g. <c>8X5</c>).</param>
/// <param name="Description">Description (may contain commas or be empty).</param>
/// <param name="MemoryLinkedIosCount">Declared number of Memory Linked IO (<c>MemoryLinkedIOsCount</c>).</param>
/// <param name="PanelVersion">Field <c>PanelVersion</c>.</param>
/// <param name="CompileIoType">Raw text of <c>CompileIOType</c> (e.g. <c>&amp;H75</c> or <c>-1</c>).</param>
/// <param name="NeedsUnits">Field <c>NeedsUnits</c> (other than 0).</param>
/// <param name="NeedsFilter">Field <c>NeedsFilter</c> (other than 0).</param>
/// <param name="NeedsPnp">Field <c>NeedsPNP</c> (other than 0).</param>
/// <param name="PanelFamily">Panel family; 0 means none (expansion modules).</param>
/// <param name="Caption">Caption displayed in VisiLogic.</param>
/// <param name="ValidImmediateInputs">Raw hexadecimal string <c>ValidImmediateInputs</c>.</param>
/// <param name="ValidImmediateOutputs">Raw hexadecimal string <c>ValidImmediateOutputs</c>.</param>
/// <param name="MemoryLinkedIos">Memory Linked IO actually present in the file.</param>
public sealed record HardwareElement(
    string SourceFile,
    int VersionNumber,
    int GeneralType,
    HardwareElementKind Kind,
    string ElementModel,
    int ExpansionsPort,
    int InternalAdapter,
    int DigitalInputsCount,
    string DigitalInputsPnpStatus,
    int DigitalOutputsCount,
    string DigitalOutputsPnpStatus,
    string Description,
    int MemoryLinkedIosCount,
    int PanelVersion,
    string CompileIoType,
    bool NeedsUnits,
    bool NeedsFilter,
    bool NeedsPnp,
    int PanelFamily,
    string Caption,
    string ValidImmediateInputs,
    string ValidImmediateOutputs,
    IReadOnlyList<HardwareMemoryLinkedIo> MemoryLinkedIos);
