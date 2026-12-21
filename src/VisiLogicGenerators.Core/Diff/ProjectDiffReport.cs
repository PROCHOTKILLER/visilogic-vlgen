namespace VisiLogicGenerators.Core.Diff;

/// <summary>
/// Wynik <c>vlgen diff</c> (serializowany do JSON camelCase). Sekcje pominięte filtrem mają wartość null i nie trafiają do JSON.
/// </summary>
/// <param name="Base">Plik bazowy (strona „przed”).</param>
/// <param name="File">Plik porównywany (strona „po”).</param>
public sealed record ProjectDiffReport(
    string Base,
    string File,
    DiffOperands? Operands,
    DiffLadder? Ladder,
    DiffDisplays? Displays,
    DiffHardware? Hardware);

/// <summary>Zmiana jednego pola: wartości jako tekst (null = brak wartości).</summary>
public sealed record DiffFieldChange(string Field, string? Before, string? After);

// ---------------------------------------------------------------- operandy

public sealed record DiffOperandRef(string Type, int Address, string? Description);

public sealed record DiffOperandChange(string Type, int Address, IReadOnlyList<DiffFieldChange> Fields);

public sealed record DiffOperands(
    IReadOnlyList<DiffOperandRef> Added,
    IReadOnlyList<DiffOperandRef> Removed,
    IReadOnlyList<DiffOperandChange> Changed);

// ---------------------------------------------------------------- drabinka

/// <summary>Szczebel dodany lub usunięty: <see cref="Number"/> liczony w pliku, w którym szczebel istnieje.</summary>
public sealed record DiffRungRef(int StripId, int Number, string? Comment, string? Fingerprint);

/// <summary>
/// Szczebel o tym samym <c>stripId</c> i innym odcisku. <see cref="LinesAdded"/> i <see cref="LinesRemoved"/> to linie
/// <c>E|typ|x|y|dx|dy|flow|pin=operand;...</c> występujące tylko po jednej stronie.
/// </summary>
public sealed record DiffRungChange(
    int StripId,
    int NumberBefore,
    int NumberAfter,
    string? FingerprintBefore,
    string? FingerprintAfter,
    IReadOnlyList<string> LinesAdded,
    IReadOnlyList<string> LinesRemoved);

public sealed record DiffRungComment(int StripId, int Number, string? Before, string? After);

public sealed record DiffRungMove(int StripId, int From, int To);

/// <summary>Zmiany drabinki jednego podprogramu występującego w obu plikach.</summary>
public sealed record DiffLadderSubroutine(
    string Name,
    IReadOnlyList<DiffRungRef> Added,
    IReadOnlyList<DiffRungRef> Removed,
    IReadOnlyList<DiffRungChange> Changed,
    IReadOnlyList<DiffRungComment> CommentChanged,
    IReadOnlyList<DiffRungMove> Moved);

/// <summary>Podprogram dodany lub usunięty razem z liczbą szczebli.</summary>
public sealed record DiffSubroutineRef(string Name, int Rungs);

/// <summary>
/// Szczebel o tym samym <c>stripId</c> przeniesiony z jednego podprogramu do innego (oba występują w obu plikach).
/// <see cref="Changed"/> oznacza dodatkowo inny odcisk szczebla po przeniesieniu.
/// </summary>
public sealed record DiffRungTransfer(
    int StripId,
    string FromSubroutine,
    string ToSubroutine,
    int FromNumber,
    int ToNumber,
    bool Changed);

public sealed record DiffLadder(
    IReadOnlyList<DiffSubroutineRef> AddedSubroutines,
    IReadOnlyList<DiffSubroutineRef> RemovedSubroutines,
    IReadOnlyList<DiffLadderSubroutine> Subroutines,
    IReadOnlyList<DiffRungTransfer> Transferred);

// ---------------------------------------------------------------- ekrany

public sealed record DiffDisplayRef(int Id, string? Name);

public sealed record DiffDisplayRename(int Id, string? Before, string? After);

public sealed record DiffElementRef(int Id, int Screen, int Type, string TypeName, string? Text);

public sealed record DiffElementChange(int Id, int Screen, IReadOnlyList<DiffFieldChange> Fields);

public sealed record DiffDisplays(
    IReadOnlyList<DiffDisplayRef> Added,
    IReadOnlyList<DiffDisplayRef> Removed,
    IReadOnlyList<DiffDisplayRename> Renamed,
    IReadOnlyList<DiffElementRef> ElementsAdded,
    IReadOnlyList<DiffElementRef> ElementsRemoved,
    IReadOnlyList<DiffElementChange> ElementsChanged);

// ---------------------------------------------------------------- sprzęt

/// <summary>Element sprzętu (moduł, jednostka, konfiguracja I/O) wskazany kluczem <c>typ/szyna/pozycja</c>.</summary>
public sealed record DiffHardwareElementRef(string Key, string Model);

public sealed record DiffHardwareElementChange(string Key, IReadOnlyList<DiffFieldChange> Fields);

/// <summary>Przypisanie Memory Linked IO wskazane kluczem <c>element, rodzaj kanału, indeks</c>.</summary>
public sealed record DiffHardwareAssignmentRef(string Key, string? Mode, string Operands);

public sealed record DiffHardwareAssignmentChange(string Key, IReadOnlyList<DiffFieldChange> Fields);

public sealed record DiffHardware(
    DiffFieldChange? PlcModel,
    IReadOnlyList<DiffHardwareElementRef> ElementsAdded,
    IReadOnlyList<DiffHardwareElementRef> ElementsRemoved,
    IReadOnlyList<DiffHardwareElementChange> ElementsChanged,
    IReadOnlyList<DiffHardwareAssignmentRef> AssignmentsAdded,
    IReadOnlyList<DiffHardwareAssignmentRef> AssignmentsRemoved,
    IReadOnlyList<DiffHardwareAssignmentChange> AssignmentsChanged);
