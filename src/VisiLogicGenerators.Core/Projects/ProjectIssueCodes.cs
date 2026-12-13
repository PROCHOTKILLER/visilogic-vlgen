namespace VisiLogicGenerators.Core.Projects;

/// <summary>Kody ustaleń polecenia <c>vlgen project</c> (PRJ0xx: planowanie i zapis) i weryfikatora projektu (PRJ1xx).</summary>
public static class ProjectIssueCodes
{
    /// <summary>Prefiks kodów polecenia project i weryfikatora projektu (lista w <c>capabilities</c>).</summary>
    public const string Prefix = "PRJ";

    /// <summary>Błąd: adres operandu poza zakresem typu.</summary>
    public const string OperandOutOfRange = "PRJ010";

    /// <summary>Ostrzeżenie: nowy szczebel zapisuje operand będący już celem zapisu w projekcie.</summary>
    public const string MultipleWrite = "PRJ011";

    /// <summary>Ostrzeżenie: nadpisanie niepustego opisu operandu innym opisem.</summary>
    public const string DescriptionOverwritten = "PRJ012";

    /// <summary>Błąd: operand dotyku przycisku HMI nie jest bitem MB.</summary>
    public const string TouchNotMb = "PRJ013";

    /// <summary>Ostrzeżenie: bit MB ustawiany dotykiem HMI jest też celem zapisu w LAD (zamierzone tylko przy kasowaniu bitu po obsłużeniu).</summary>
    public const string TouchWrittenByLad = "PRJ014";

    /// <summary>Błąd: nazwa podprogramu już istnieje w projekcie.</summary>
    public const string SubroutineExists = "PRJ020";

    /// <summary>Błąd: wywołanie nieistniejącego podprogramu.</summary>
    public const string CallTargetMissing = "PRJ021";

    /// <summary>Błąd: element trend bez nazwy trendu albo z nieznaną nazwą.</summary>
    public const string TrendReference = "PRJ022";

    /// <summary>Błąd: nazwa ekranu koliduje z istniejącą stroną.</summary>
    public const string PageNameExists = "PRJ023";

    /// <summary>Błąd: przekroczony limit pamięci historii trendów.</summary>
    public const string TrendHistoryLimit = "PRJ024";

    /// <summary>Błąd: nazwa trendu już istnieje albo powtarza się w manifeście.</summary>
    public const string TrendNameExists = "PRJ025";

    /// <summary>Błąd: przekroczony zakres identyfikatorów (65535).</summary>
    public const string IdRangeExceeded = "PRJ026";

    /// <summary>Błąd: szablon property bag trendu nie zawiera wymaganych kluczy albo rekordów krzywych.</summary>
    public const string TrendBagTemplate = "PRJ027";

    /// <summary>Błąd: element trend mniejszy niż 200x140.</summary>
    public const string TrendTooSmall = "PRJ028";

    /// <summary>Ostrzeżenie: brak podpisu COM, nowe podprogramy wyeksportowane do osobnych plików .vlx.</summary>
    public const string SubroutineExported = "PRJ030";

    /// <summary>Ostrzeżenie: pominięty szczebel wywołujący nowy podprogram (brak podpisu COM).</summary>
    public const string RungSkipped = "PRJ031";

    /// <summary>Błąd: ekran startowy w trybie base (projekt ma już ekran startowy).</summary>
    public const string StartupInBase = "PRJ032";

    /// <summary>Błąd: w trybie szablonu więcej niż jeden ekran z manifestu ma <c>startup</c>.</summary>
    public const string MultipleStartup = "PRJ033";

    /// <summary>Błąd: ekran startowy szablonu ma już elementy HMI, więc nie można go przejąć.</summary>
    public const string StartupNotEmpty = "PRJ034";

    /// <summary>Informacja: z istniejącej funkcji szablonu usunięto puste szczeble (raz na funkcję).</summary>
    public const string EmptyRungsRemoved = "PRJ035";

    /// <summary>Błąd: schemat paczki modelu nie zawiera tabel lub kolumn, których używa zapis manifestu (<c>project --new</c> z <c>--manifest</c>).</summary>
    public const string ModelSchemaIncomplete = "PRJ036";

    /// <summary>Ostrzeżenie: weryfikacja PRJ1xx niedostępna dla schematu modelu (pusty projekt <c>project --new</c> z modelu spoza rodzin A/B).</summary>
    public const string VerificationUnavailable = "PRJ037";

    /// <summary>Błąd: ekrany przygotowane dla większej rozdzielczości niż panel modelu sterownika.</summary>
    public const string PanelScreenMismatch = "PRJ038";

    /// <summary>Ostrzeżenie: rozdzielczość ekranów różna od panelu (mniejsza) albo model sterownika bez znanej rozdzielczości; ekrany nie zostały porównane z panelem.</summary>
    public const string PanelScreenNotChecked = "PRJ039";

    /// <summary>Informacja: Data Tables zapisane do osobnego pliku XML.</summary>
    public const string DataTablesExported = "PRJ040";

    /// <summary>Błąd: numer szczebla spoza zakresu albo komentarz-strażnik niezgodny z komentarzem szczebla w projekcie.</summary>
    public const string RungGuardMismatch = "PRJ050";

    /// <summary>Błąd: sprzeczne operacje na tych samych szczeblach (usunięty i użyty ponownie, dwa replace/move, kotwica usunięta lub przenoszona).</summary>
    public const string LadderConflict = "PRJ051";

    /// <summary>Błąd: Return Strip nie może być celem edycji ani kotwicą after.</summary>
    public const string ReturnStripProtected = "PRJ052";

    /// <summary>Ostrzeżenie: zmieniany szczebel ma etykietę (<c>LblName</c>); skoki do etykiety mogą wymagać poprawy.</summary>
    public const string LabelledRungChanged = "PRJ053";

    /// <summary>Błąd: element nie został znaleziony we wskazanych współrzędnych (brak, kilka albo inny typ lub operand niż oczekiwany).</summary>
    public const string ElementNotFound = "PRJ054";

    /// <summary>Błąd: edycja elementu jest nieobsługiwana (inna rodzina typu, brak linii do wstawienia, złączenie w miejscu wstawienia, zły pin).</summary>
    public const string ElementEditUnsupported = "PRJ055";

    /// <summary>Błąd: zamiana operandu między niezgodnymi klasami (bit, liczba, timer, licznik).</summary>
    public const string OperandClassMismatch = "PRJ056";

    /// <summary>Błąd: rebind nie znalazł żadnego powiązania z podanym operandem.</summary>
    public const string RebindNoMatch = "PRJ057";

    /// <summary>Błąd: podprogram nie istnieje albo nie jest edytowalny (<c>_Start</c> i nowe podprogramy z manifestu).</summary>
    public const string FunctionNotEditable = "PRJ058";

    // Weryfikator projektu.
    public const string VerifySummary = "PRJ100";
    public const string VerifyNotZip = "PRJ101";
    public const string VerifyNoDatabase = "PRJ102";
    public const string VerifyOrphans = "PRJ110";
    public const string VerifySequence = "PRJ111";
    public const string VerifyReturnStrip = "PRJ112";
    public const string VerifyOperandMissing = "PRJ113";
    public const string VerifyPageDlu = "PRJ114";
    public const string VerifyElementPage = "PRJ115";
    public const string VerifyElementDlu = "PRJ116";
    public const string VerifyDluCount = "PRJ117";
    public const string VerifyGuidDuplicate = "PRJ118";
    public const string VerifyFunctionDlu = "PRJ119";
    public const string VerifyCallTarget = "PRJ120";
    public const string VerifyTrendHistory = "PRJ121";
    public const string VerifySignature = "PRJ122";

    /// <summary>Informacja / ostrzeżenie: podpis sprawdzony tylko ze wzorem, bez CRC tabeli funkcji (brak COM lub jego błąd).</summary>
    public const string VerifySignatureUnchecked = "PRJ123";

    /// <summary>Błąd: w jednym szczeblu dwa elementy niebędące liniami mają te same współrzędne (Xs, Ys).</summary>
    public const string VerifyElementOverlap = "PRJ124";

    /// <summary>Ostrzeżenie: odcinek linii pionowej (101) nie dotyka końca linii 100 ani krawędzi elementu albo linia 100 przechodzi przez punkt styku bez podziału.</summary>
    public const string VerifyJunctionGap = "PRJ125";
}
