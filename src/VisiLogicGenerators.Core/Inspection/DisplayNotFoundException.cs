namespace VisiLogicGenerators.Core.Inspection;

/// <summary>
/// Wskazany w <c>--display</c> ekran nie istnieje w projekcie (INS007); CLI zamienia go na błąd użycia (kod wyjścia 1).
/// </summary>
public sealed class DisplayNotFoundException(string message) : Exception(message);
