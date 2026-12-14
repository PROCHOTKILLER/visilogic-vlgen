namespace VisiLogicGenerators.Core.Hardware;

/// <summary>Kody problemów katalogu sprzętu i polecenia <c>vlgen hardware</c> (prefiks HWC).</summary>
public static class HardwareIssueCodes
{
    /// <summary>Błąd: katalog z plikami <c>*.ini</c> nie istnieje.</summary>
    public const string CatalogMissing = "HWC001";

    /// <summary>Ostrzeżenie: plik ini nieczytelny albo z błędem parsowania (nieparsowalna liczba, uszkodzony nagłówek sekcji).</summary>
    public const string FileUnreadable = "HWC002";

    /// <summary>Ostrzeżenie: ten sam <c>ElementModel</c> w więcej niż jednym pliku (zostaje pierwszy w kolejności nazw).</summary>
    public const string DuplicateModel = "HWC003";

    /// <summary>Ostrzeżenie: <c>MemoryLinkedIOsCount</c> różni się od liczby sekcji Memory Linked IO w pliku.</summary>
    public const string MemoryLinkedCountMismatch = "HWC004";

    /// <summary>Błąd: model nie został znaleziony w katalogu.</summary>
    public const string ModelNotFound = "HWC010";

    /// <summary>Błąd: nieprawidłowa wartość opcji <c>--type</c>.</summary>
    public const string InvalidType = "HWC011";
}
