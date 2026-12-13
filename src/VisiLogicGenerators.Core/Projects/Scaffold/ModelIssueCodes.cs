namespace VisiLogicGenerators.Core.Projects.Scaffold;

/// <summary>Kody problemów poleceń <c>model import</c> i <c>model list</c> (prefiks MOD).</summary>
public static class ModelIssueCodes
{
    /// <summary>Błąd: plik paczki o tym identyfikatorze już istnieje (użyj --force).</summary>
    public const string PackExists = "MOD001";

    /// <summary>Błąd: samosprawdzenie wykryło różnice między paczką a bazą zbudowaną z niej i ponownie zaimportowaną.</summary>
    public const string SelfCheckDifference = "MOD010";

    /// <summary>Ostrzeżenie: budowa bazy zgłosiła uwagę (np. relacja bez wymuszania zapisana przez ADOX zamiast DAO).</summary>
    public const string BuilderWarning = "MOD011";

    /// <summary>Ostrzeżenie: schemat paczki nie spełnia wymagań zapisu manifestu (project --new z manifestem zakończy się błędem PRJ036).</summary>
    public const string ManifestUnsupported = "MOD020";

    /// <summary>Ostrzeżenie: plik w katalogu modeli nie jest poprawną paczką i został pominięty.</summary>
    public const string PackUnreadable = "MOD030";
}
