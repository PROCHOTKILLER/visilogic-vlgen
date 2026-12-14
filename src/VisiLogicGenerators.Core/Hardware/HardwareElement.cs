namespace VisiLogicGenerators.Core.Hardware;

/// <summary>Slot operandu (<c>Details of Operand n k</c>) wejścia/wyjścia powiązanego z pamięcią.</summary>
/// <param name="Index">Numer slotu k z nagłówka sekcji.</param>
/// <param name="OperandType">Typ operandu (<c>OperandType</c>).</param>
/// <param name="EnableTypes">Dozwolone typy operandów (<c>OperandEnableTypes</c>).</param>
/// <param name="CaptionType">Rodzaj opisu (<c>OperandCaptionType</c>).</param>
public sealed record HardwareOperandSlot(int Index, int OperandType, IReadOnlyList<int> EnableTypes, int CaptionType);

/// <summary>Wejście/wyjście powiązane z pamięcią (<c>Details of Memory Linked IO n</c>).</summary>
/// <param name="SectionIndex">Numer n z nagłówka sekcji (do którego przypisane są sekcje operandów).</param>
/// <param name="IoGeneralIndex">Pole <c>IOGeneralIndex</c>.</param>
/// <param name="GeneralType">Surowy <c>GeneralType</c>.</param>
/// <param name="Kind">Rodzaj wyliczony z <paramref name="GeneralType"/> (znaczenia wstępne, patrz <see cref="HardwareIoKind"/>).</param>
/// <param name="IoIndexForType">Numer wejścia/wyjścia w obrębie rodzaju (<c>IOIndexForType</c>).</param>
/// <param name="AvailableOptions">Kody dostępnych opcji; nie mają nazw.</param>
/// <param name="OperandsCount">Deklarowana liczba operandów (może być większa niż liczba sekcji operandów).</param>
/// <param name="DestOperand">Pole <c>DestOperand</c>.</param>
/// <param name="Operands">Sekcje operandów faktycznie obecne w pliku.</param>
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

/// <summary>Element sprzętowy odczytany z jednego pliku <c>HW Cfg\*.ini</c> (sekcja <c>Details of Element</c> i podsekcje).</summary>
/// <param name="SourceFile">Nazwa pliku albo inna nazwa źródła.</param>
/// <param name="VersionNumber">Pole <c>VesionNumber</c> (literówka dostawcy zachowana w pliku, nie w modelu).</param>
/// <param name="GeneralType">Surowy <c>GeneralType</c>.</param>
/// <param name="Kind">Rodzaj wyliczony z <paramref name="GeneralType"/>.</param>
/// <param name="ElementModel">Nazwa modelu (klucz katalogu).</param>
/// <param name="ExpansionsPort">1, gdy element ma port rozszerzeń.</param>
/// <param name="InternalAdapter">Pole <c>InternalAdapter</c>.</param>
/// <param name="DigitalInputsCount">Liczba wejść cyfrowych.</param>
/// <param name="DigitalInputsPnpStatus">Surowy tekst <c>DigitalInputsPNPStatus</c> (np. <c>12X1</c>).</param>
/// <param name="DigitalOutputsCount">Liczba wyjść cyfrowych.</param>
/// <param name="DigitalOutputsPnpStatus">Surowy tekst <c>DigitalOutputsPNPStatus</c> (np. <c>8X5</c>).</param>
/// <param name="Description">Opis (może zawierać przecinki albo być pusty).</param>
/// <param name="MemoryLinkedIosCount">Deklarowana liczba Memory Linked IO (<c>MemoryLinkedIOsCount</c>).</param>
/// <param name="PanelVersion">Pole <c>PanelVersion</c>.</param>
/// <param name="CompileIoType">Surowy tekst <c>CompileIOType</c> (np. <c>&amp;H75</c> albo <c>-1</c>).</param>
/// <param name="NeedsUnits">Pole <c>NeedsUnits</c> (różne od 0).</param>
/// <param name="NeedsFilter">Pole <c>NeedsFilter</c> (różne od 0).</param>
/// <param name="NeedsPnp">Pole <c>NeedsPNP</c> (różne od 0).</param>
/// <param name="PanelFamily">Rodzina panelu; 0 oznacza brak (moduły rozszerzeń).</param>
/// <param name="Caption">Podpis wyświetlany w VisiLogic.</param>
/// <param name="ValidImmediateInputs">Surowy ciąg szesnastkowy <c>ValidImmediateInputs</c>.</param>
/// <param name="ValidImmediateOutputs">Surowy ciąg szesnastkowy <c>ValidImmediateOutputs</c>.</param>
/// <param name="MemoryLinkedIos">Memory Linked IO faktycznie obecne w pliku.</param>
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
