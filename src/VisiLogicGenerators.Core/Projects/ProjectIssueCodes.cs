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

    /// <summary>Ostrzeżenie: trend używa przestarzałego pola 'run' zamiast 'eraseHistory' (bit MB kasowania historii).</summary>
    public const string TrendLegacyRunKey = "PRJ041";

    /// <summary>Błąd: manifest wymaga funkcji, której schemat bazy projektu nie obsługuje (ekrany HMI i trendy w rodzinach V130 i legacy, styki zboczowe bez tabeli <c>RiseFallTbl</c>).</summary>
    public const string SchemaFeatureUnsupported = "PRJ042";

    /// <summary>Błąd: <c>rungExpect</c> operacji ladder nie zgadza się z szczeblem w projekcie (inny stripId albo odcisk zawartości); plan jest odrzucony, także przy <c>--dry-run</c>.</summary>
    public const string RungExpectMismatch = "PRJ043";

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

    /// <summary>Błąd: przeniesienie szczebla do innego podprogramu (<c>toSubroutine</c>) jest niemożliwe: cel nie istnieje, jest <c>_Start</c>, nowym podprogramem z manifestu, tym samym podprogramem albo szczebel ma etykietę.</summary>
    public const string RungTransferInvalid = "PRJ059";

    // Sekcja hardware manifestu (konfiguracja I/O, moduły rozszerzeń, Memory Linked IO).

    /// <summary>Błąd: model sprzętu nieznany w katalogu albo zła klasa (konfiguracja I/O musi być typu 2, moduł typu 3).</summary>
    public const string HardwareModelUnknown = "PRJ060";

    /// <summary>Błąd: model niezgodny z jednostką projektu (<c>CompatibleWith</c>).</summary>
    public const string HardwareIncompatible = "PRJ061";

    /// <summary>Błąd: pozycja modułu poza zakresem 1..8, powtórzona, usunięcie pustej pozycji albo moduł z adapterem wewnętrznym obok innych.</summary>
    public const string HardwarePositionInvalid = "PRJ062";

    /// <summary>Błąd: kanał Memory Linked nieznany (brak elementu w pozycji albo brak kanału o danym IOGeneralIndex).</summary>
    public const string HardwareChannelUnknown = "PRJ063";

    /// <summary>Błąd: tryb kanału spoza opcji kanału albo nieznana nazwa trybu.</summary>
    public const string HardwareModeInvalid = "PRJ064";

    /// <summary>Błąd: operandy, filtr albo jednostki przypisania niezgodne z kanałem.</summary>
    public const string HardwareOperandsInvalid = "PRJ065";

    /// <summary>Ostrzeżenie: zmiana albo usunięcie elementu skasowała jego przypisania Memory Linked.</summary>
    public const string HardwareAssignmentsRemoved = "PRJ066";

    /// <summary>Błąd: wejścia lub wyjścia usuwanego elementu są używane w LAD albo HMI.</summary>
    public const string HardwareIoInUse = "PRJ067";

    /// <summary>Informacja: konfiguracja bez zmian albo zachowano opisane wiersze I/O poza nowym zakresem.</summary>
    public const string HardwareInfo = "PRJ068";

    /// <summary>Błąd: projekt nie ma jednostki (GT1) albo wiersza konfiguracji I/O (GT2) w <c>HW_Elements</c>.</summary>
    public const string HardwareBaseMissing = "PRJ069";

    /// <summary>
    /// Błąd (ostrzeżenie, gdy konflikt jest już w pliku bazowym i manifest go nie dotyka): dwa przypisania Memory Linked
    /// na tym samym fizycznym szybkim wejściu lub wyjściu (<c>DestOperand</c>) albo ten sam kanał przypisany dwa razy.
    /// </summary>
    public const string HardwareIoConflict = "PRJ070";

    // Edycja istniejących ekranów HMI (displays.operations).

    /// <summary>Błąd: ekran albo element HMI wskazany operacją nie istnieje w projekcie (lub jest niejednoznaczny).</summary>
    public const string HmiTargetNotFound = "PRJ071";

    /// <summary>Błąd: wartość z pola 'expect' operacji HMI różni się od stanu projektu; plan przerwany, nic nie zapisano.</summary>
    public const string HmiExpectMismatch = "PRJ072";

    /// <summary>Błąd: operacja HMI nie jest obsługiwana dla tego typu elementu albo ma niedozwoloną kombinację pól.</summary>
    public const string HmiOperationUnsupported = "PRJ073";

    /// <summary>Błąd: dwa elementy tego samego ekranu miałyby ten sam operand dotyku.</summary>
    public const string HmiTouchCollision = "PRJ074";

    /// <summary>Błąd: prostokąt elementu po operacji nie mieści się na ekranie panelu.</summary>
    public const string HmiGeometryOutOfScreen = "PRJ075";

    /// <summary>Błąd: projekt nie ma wolnego slotu DLU (TopicType -1, InUse False) potrzebnego do usunięcia elementu.</summary>
    public const string HmiNoFreeDluSlot = "PRJ076";

    /// <summary>Błąd: nowa nazwa ekranu jest pusta, zbyt długa, zawiera znaki sterujące albo powtarza nazwę innego ekranu.</summary>
    public const string HmiDisplayNameInvalid = "PRJ077";

    /// <summary>Błąd: operacja dotyczy elementu usuniętego wcześniejszą operacją manifestu.</summary>
    public const string HmiElementRemoved = "PRJ078";

    /// <summary>Błąd: alias klona jest nieznany (użyty przed klonowaniem) albo powtórzony.</summary>
    public const string HmiAliasInvalid = "PRJ079";

    /// <summary>Błąd: property bag elementu nie przechodzi kontroli (round-trip, brak klucza, zły typ wartości albo niezgodny odczyt po zmianie).</summary>
    public const string HmiBagMismatch = "PRJ080";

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

    /// <summary>Informacja: schemat bazy (np. legacy, DatabaseVersion 28) nie ma rejestru DLU lub kolumn GUID, więc zależne od nich kontrole pominięto.</summary>
    public const string VerifySchemaLimited = "PRJ126";

    /// <summary>Błąd: ten sam kanał Memory Linked ma kilka przypisań albo kilka kanałów dzieli fizyczne szybkie wejście lub wyjście (VisiLogic zgłosi duplicate definition).</summary>
    public const string VerifyHardwareIoConflict = "PRJ127";

    /// <summary>Ostrzeżenie: operand wejścia (I) lub wyjścia (O) użyty w LAD albo HMI nie ma wiersza prostego I/O (IOID -1) w <c>HW_Elements_Operands</c>.</summary>
    public const string VerifyIoWithoutHardware = "PRJ128";

    /// <summary>Ostrzeżenie: ten sam operand jest przypisany do dwóch różnych przypisań Memory Linked.</summary>
    public const string VerifyHardwareOperandShared = "PRJ129";

    /// <summary>Błąd: przypisanie Memory Linked jest sprzeczne z plikiem ini elementu (nieznany kanał, tryb poza opcjami, zła liczba lub typ operandów).</summary>
    public const string VerifyHardwareChannelInvalid = "PRJ130";

    /// <summary>Błąd lub ostrzeżenie: niepoprawny układ sprzętu (liczba jednostek i konfiguracji I/O, pozycje modułów, osierocone operandy, moduł niezgodny z jednostką).</summary>
    public const string VerifyHardwareLayout = "PRJ131";

    /// <summary>Informacja: kontrole sprzętu wymagające katalogu pominięto (brak katalogu, katalog z błędem albo modele spoza katalogu).</summary>
    public const string VerifyHardwareUnchecked = "PRJ132";

    /// <summary>Ostrzeżenie: tekst elementu HMI (typ 4, 5 albo 11) nie mieści się w polu według metryk czcionki projektu; etykieta wskaźnika jest liczona jako szerszy z tekstów stanów.</summary>
    public const string VerifyHmiTextOverflow = "PRJ133";

    /// <summary>Ostrzeżenie: czcionka elementu HMI nie występuje w <c>tblFonts</c> projektu, więc dopasowania tekstu nie sprawdzono.</summary>
    public const string VerifyHmiFontUnknown = "PRJ134";

    /// <summary>Ostrzeżenie: elementy tekstowe, zmienne i przyciski (typy 4, 5, 11) nakładają się na tym samym ekranie.</summary>
    public const string VerifyHmiOverlap = "PRJ135";

    /// <summary>Błąd: kolumna lustrzana elementu HMI (<c>TouchOprndAddr</c> albo <c>VisibleOpAddr</c>) różni się od operandu w <c>HMI_Operands</c>.</summary>
    public const string VerifyHmiMirrorMismatch = "PRJ136";

    /// <summary>Błąd: ten sam operand dotyku MB występuje w dwóch elementach jednego ekranu (Build All: same touch operand address).</summary>
    public const string VerifyHmiDuplicateTouch = "PRJ137";
}
