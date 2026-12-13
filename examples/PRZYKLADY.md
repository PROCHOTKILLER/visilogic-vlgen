# Przykłady wejść dla vlgen

Każdy plik JSON w tym katalogu jest kompletnym, neutralnym wejściem jednego generatora. Polecenia zakładają uruchomienie z katalogu rozwiązania; szablony `template*` pochodzą z katalogu `templates\` obok `vlgen.exe`.

| Plik | Polecenie |
| :--- | :--- |
| `operands.json` | `vlgen operands --input examples\operands.json --output wynik\operands.csv` |
| `subroutine.json` | `vlgen subroutine --input examples\subroutine.json --output wynik\Pompa1.vlx` |
| `subroutine-parallel.json` | `vlgen subroutine --input examples\subroutine-parallel.json --output wynik\Pompa2.vlx` (grupy OR `parallel` i wiele wyjść `outputs`) |
| `datatable.json` | `vlgen datatable --input examples\datatable.json --output wynik\tabele.xml` |
| `display.json` | `vlgen display --input examples\display.json --output wynik\ekrany.vld` |
| `project-manifest.json` | `vlgen project --manifest examples\project-manifest.json --base projekt.vlp --output wynik\projekt.vlp` |
| `project-ladder-edit.json` | `vlgen project --manifest examples\project-ladder-edit.json --base projekt.vlp --output wynik\projekt.vlp` (edycja istniejącej drabinki; nazwy i komentarze trzeba dopasować do własnego projektu) |
| `project-template-startup.json` | `vlgen project --manifest examples\project-template-startup.json --template pusty_V350.vlp --output wynik\nowy.vlp` (tylko tryb `--template`: ekran `startup` przejmuje pusty ekran startowy szablonu, a puste szczeble `! Main Routine` są usuwane przed dopisaniem nowego) |
| `project-display.json` | ekrany dla `project-manifest.json` (bez ekranu startowego, bo tryb `--base` go nie przyjmuje) |

Weryfikacja wyników (kod wyjścia 3 przy błędach):

```powershell
vlgen verify operands --file wynik\operands.csv
vlgen verify vlx --file wynik\Pompa1.vlx
vlgen verify datatable --file wynik\tabele.xml
vlgen verify display --file wynik\ekrany.vld
```

## Schematy wejścia

- **operands**: `{"operands":[{"address":"MB 22","description":"..."}]}`. Adres: typ (MB, MI, MF, ML, MDW, I, O, T, C, XB, XI, XL, XDW) i numer 0..8191, zapis `MB 22` lub `MB22`. Opis do 50 znaków. Typy systemowe (SB, SI, SL, SDW) są odrzucane. Opcje: `--scan <plik.vlx|katalog>` uzupełnia puste opisy z podprogramów, `--auto-name` nadaje nazwy `Auto_TYP_adres` pozostałym operandom.
- **subroutine**: `name`, `operands[{address, description, preset}]`, `rungs[{comment, elements[], output}]`. Elementy: `contact` (kind: no, nc, rising, falling), `compare` (kind: lt, gt, eq, le, ge, ne; left, right), `math` (kind: add, sub, mul, div, mod; left, right, destination), `store` (source, destination), `inc`, `dec` (operand), `linearize` (input, x1, y1, x2, y2, destination), `call` (name). Wyjście (`output`): `coil` (kind: direct, inverted, set, reset, toggle) albo `timer`. Wartość stała to tekst niezaczynający się od litery (np. `100`).
  - **OR (`parallel`):** element szeregowy `{"type":"parallel","branches":[{"elements":[...]},{"elements":[...]}]}` (co najmniej 2 gałęzie; gałąź zawiera tylko `contact` i `compare`; bez zagnieżdżeń). Pierwsza gałąź leży w rzędzie głównym, kolejne poniżej; grupa zajmuje szerokość najszerszej gałęzi, a krótsza jest dopełniana linią. Grupa może stać w dowolnym miejscu listy `elements`.
  - **Wiele wyjść (`outputs`):** zamiast `output` rung może mieć `outputs` (tablica; `coil`, `timer`, `store`, `math`, `inc`, `dec`, `call`; `linearize` tylko jako jedyne wyjście), ułożone jedno pod drugim. Dokładnie jedno z pól `output` i `outputs`; `outputs` z jedną pozycją jest równoważne `output`.
  - **Geometria szczebla (od beta.11, natywna dla VisiLogic):** elementy szeregowe stykają się bez przewodów (styk 6, cewka 6, porównanie/math/store/inc/dec 13, CALL 12, linearize 17 kolumn). Jedyny przewód prowadzi od końca warunków (`ce`) do wyjścia. Cewka i timer stoją w kolumnie 30; store, inc, dec są wyrównane do prawej krawędzi kolumny 36 (X 23), CALL w X 24. Math i linearize (blok inline) stoją tuż za warunkami (X = `ce`), bez przewodu za sobą.
  - **Limity warunków (`ce`, kolumny zajęte przed wyjściem):** cewka lub timer `ce` ≤ 30; store, inc, dec `ce` ≤ 23; CALL `ce` ≤ 24; blok inline `ce` + szerokość ≤ 36 (math `ce` ≤ 23, linearize `ce` ≤ 19). Kilka wyjść, wszystkie cewkowe: szyna w kolumnie 30 (`ce` ≤ 30); kilka wyjść z blokiem: szyna mieszana w kolumnie 22 (`ce` ≤ 22), z liniami do X wyjścia (cewka X 30, store/inc/dec/math X 23, CALL X 24). Po math w stosie wyjść następny rząd jest o 14 niżej (po pozostałych wyjściach o 7). Gdy rung przekracza limit, generator zgłasza błąd z podaniem limitu.
  - **Kolizja szyny wyjść:** jeśli ostatnią pozycją warunków jest grupa OR kończąca się dokładnie w kolumnie szyny (30 albo 22), a rung ma kilka wyjść, generator odrzuca rung; skróć warunki o jedną pozycję albo rozdziel wyjścia na osobne szczeble.
  - **Wysokość szczebla:** `LdrStrips.Height` = max(14, dolny brzeg najniższego elementu + 3); porównanie w rzędzie 4 daje 17, math lub linearize 21. Pliki wygenerowane przed beta.11 (cewka w kolumnie 74) weryfikator oznacza ostrzeżeniem `VLX038` (wygeneruj ponownie).
  - Rung z grupą OR albo wieloma wyjściami zajmuje więcej niż jeden rząd siatki (`LdrStrips.Height` rośnie), a weryfikatory sprawdzają szczelność linii pionowych (`VLX037`, w projekcie `PRJ125`).
- **datatable**: `tables[{name, rows, partOfProject, readOnly, columns[{name, type, size, format}], data[[...]]}]`. Typy: Byte, Integer, UInt16, Long, UInt32, Float, Boolean, String, Timer (albo numery 1..9). Rozmiar to liczba znaków (String) lub elementów tablicy. Komórka tablicowa: `[1,2,3]`. Wejście CSV: pierwszy wiersz to nagłówki, typ można podać w nagłówku (`Nazwa:string:20`).
- **display**: `displays[{name, startup, elements[], jumps[{touch, target}]}]`. Elementy: `rectangle`, `line`, `label`, `button`, `numeric`, `bargraph`, `tank`, `gauge`, `trend`, `binarytext`. Opcjonalne pole `screen` (`"SZERxWYS"`, domyślnie `320x240`) ustala rozdzielczość: 320x240 (V350, V560, V570, SM35, V-Color), 480x272 (V430, SM43), 800x480 (V700, SM70), 800x600 (V1040, V1210); elementy muszą się w niej mieścić (`verify display --screen WxH`). W poleceniu `project` rozdzielczość jest porównywana z panelem modelu (`PRJ038`, `PRJ039`). Maksymalnie 4 skoki na ekran (V350).
  - **Kolory** (indeksy palety VisiLogic): Red 0, Green 1, Blue 2, Yellow 3, Magenta 4, Cyan 5, White 6, Black 7, Gray 68, SteelBlue 74 (tło ekranu), ButtonRed 96, ButtonGreen 97, Olive 99, Silver/LightGray 100, DarkGray 102, LightSteelBlue 103, ButtonBlue 104, Transparent -1 albo dowolny indeks -1..255.
  - **Domyślne kolory:** etykieta czarna na LightSteelBlue, przycisk biały na ButtonBlue, zmienna liczbowa biała na czarnym, ramka czarna bez wypełnienia.
  - **Czcionki** (`font`): Small (domyślna, komórka 13 px, ok. 6 px na znak), Medium (16/7), MediumBold (16/8), Large (20/9), XLarge (24/11), ArialSmall (14/6), ArialLarge (22/11) albo numer z tblFonts szablonu.
  - **Zmienna liczbowa:** `format` (cyfry `9`, opcjonalnie jedna kropka, domyślnie `9999`) i `postfix` (np. ` %`).
  - **Reguły, bez których VisiLogic nie skompiluje elementu:** wysokość ≥ komórka czcionki + 1 px; szerokość ≥ liczba znaków × szerokość znaku + 2 px (przycisk: + 4 px). Przycisk wymaga `operand` (bit MB), a każdy skok musi mieć na swoim ekranie przycisk z tym samym bitem.

## Użycie przez agenta AI

Opcje globalne `--json` i `--dry-run` działają w dowolnym miejscu wiersza poleceń. Z `--json` na stdout trafia wyłącznie jedna koperta JSON (czysty ASCII, polskie znaki jako `\uXXXX`), także dla błędów użycia i nieznanego polecenia.

```powershell
vlgen capabilities --json
vlgen schema subroutine
vlgen subroutine --input examples\subroutine.json --output wynik\Pompa1.vlx --dry-run --json
vlgen subroutine --input examples\subroutine.json --output wynik\Pompa1.vlx --json
vlgen verify vlx --file wynik\Pompa1.vlx --json
```

Zalecany przebieg: (1) `capabilities --json` (architektura, provider baz, szablony, polecenia, kody) → (2) `schema <nazwa>` (JSON Schema pliku wejściowego) → (3) zapis pliku wejściowego → (4) `--dry-run --json` (pełna walidacja bez zapisu wyniku) → (5) właściwe wywołanie → (6) `verify ... --json`. `--dry-run` dotyczy tylko `operands`, `subroutine`, `datatable`, `display`; dla pozostałych poleceń daje błąd użycia.

Przykład koperty (błąd walidacji wejścia):

```json
{
  "schemaVersion": 1,
  "tool": "vlgen",
  "version": "2.0.0-beta.3",
  "command": "subroutine",
  "ok": false,
  "exitCode": 3,
  "dryRun": true,
  "outputs": [],
  "summary": {},
  "issues": [
    { "severity": "error", "code": "INPUT_INVALID", "message": "brak rungów (oczekiwano niepustej tablicy 'rungs')", "location": "rungs" }
  ],
  "messages": []
}
```

- `ok` jest prawdą tylko dla `exitCode` 0 (0 = sukces, 1 = błędne użycie, 3 = błąd wykonania lub weryfikacji).
- `issues[].code`: kody ogólne (`USAGE`, `UNKNOWN_COMMAND`, `INPUT_INVALID`, `JSON_INVALID`, `FILE_NOT_FOUND`, `IO_ERROR`, `ACCESS_DENIED`, `PROVIDER_MISSING`, `DATABASE_ERROR`, `INVALID_DATA`, `INVALID_ARGUMENT`) oraz kody weryfikatorów z prefiksami `VLX`, `VLD`, `DT`, `OP`. `issues[].location` wskazuje miejsce w pliku wejściowym (np. `rungs`) i bywa pominięte.
- `outputs` zawiera tylko pliki faktycznie zapisane (przy `--dry-run` jest puste); `summary` niesie liczniki polecenia.
- Pliki wejściowe zapisuj jako plik UTF-8 (np. narzędziem do zapisu plików), a nie przez potok stdin: Windows PowerShell 5.1 psuje polskie znaki w potokach.

### Odczyt istniejącego projektu (`inspect`)

Przed dopisaniem elementów do istniejącego projektu sprawdź zajęte adresy, podprogramy i ekrany. Polecenie tylko czyta plik i działa także na projekcie otwartym w VisiLogic:

```powershell
vlgen inspect --file projekt.vlp --json
vlgen inspect --file projekt.vlp --section operands,subroutines --json
vlgen inspect --file Pompa1.vlx --section subroutines,operands --json
vlgen inspect --file Ekrany.vld --section displays,tables --json
```

- Sekcje: `hardware`, `subroutines`, `operands`, `displays`, `trends`, `tables`, `all` (domyślnie; nie obejmuje `ladder`) oraz `ladder` (szczeble i elementy, patrz niżej).
- Wynik trafia do `data`, a liczniki do `summary`. W `data.operands[].ranges` są zajęte zakresy adresów (np. `0-3,7`), więc nowe operandy wybieraj spoza nich.
- Kody ustaleń: `INS001` (brak tabeli, informacja), `INS002` (osierocone rungi lub elementy), `INS003` (nieznany typ operandu), `INS004` (błąd odczytu tabeli; reszta raportu powstaje).

### Drabinka istniejącego projektu (`inspect --section ladder` i sekcja `ladder` manifestu)

Przed edycją szczebli odczytaj drabinkę: numery szczebli (od 1, w kolejności wykonania, Return Strip ostatni), ich komentarze, nazwy typów elementów, pozycje (`x`, `y`) i operandy na pinach:

```powershell
vlgen inspect --file projekt.vlp --section ladder --subroutine Pompa1Sterowanie --json
```

W `data.ladder[].rungs[]` każdy szczebel ma `number`, `comment`, `label`, `isReturn`, `height` i `elements[]` (`x`, `y`, `type`, opcjonalnie `dx`, `dy`, `flow`, `operands[{pin, operand}]`). Operand ma postać `MB 257`, stała `#100`, wywołanie podprogramu `call:<nazwa>`; piny to `in1`..`in5` i `out1`. W trybie tekstowym każdy element to jedna linia. `--subroutine` ogranicza raport do jednej funkcji.

Sekcja manifestu `ladder` (`examples\project-ladder-edit.json`) edytuje istniejący podprogram (00_MAIN albo użytkownika; `_Start` i nowe podprogramy z sekcji `subroutines` są odrzucane, `PRJ058`). Operacje (`op`) odnoszą się do numerów szczebli z pliku źródłowego, niezależnie od kolejności operacji; każde odwołanie do szczebla (`rung`, `before`, `after`) zawiera numer i komentarz-strażnik (`PRJ050` przy niezgodności):

- `delete` (rung), `move` (rung + dokładnie jedno z `before`, `after`, `position: "end"`), `insert` (jedno z `before`, `after`, `position: "end"` + `rungs`), `replace` (rung + dokładnie jeden szczebel w `rungs`; pominięty `comment` zachowuje stary), `comment` (rung + `text`), `rebind` (`from`, `to`, opcjonalnie `rung`; ta sama klasa operandu: bit z bitem, liczba z liczbą, T z T, C z C).
- `element` (rung, `at {x, y}`, `expect {type, operand}`, `action`): `set-kind` (`kind` w obrębie rodziny: styki no/nc/rising/falling, cewki direct/inverted/set/reset/toggle, porównania lt..ne, matematyka add..mod), `set-operand` (`operand`, opcjonalnie `pin`), `remove` (styk lub porównanie zastępowane linią), `insert-before` / `insert-after` (`element`: contact albo compare, wstawiany w istniejącą linię poziomą), `add-parallel` (gałąź OR równoległa do zakresu styków lub porównań w jednym rzędzie: `at` + `expect` wskazują pierwszy element zakresu, opcjonalne `until` + `untilExpect` ostatni (ten sam `y`, `until.x >= at.x`; domyślnie zakres to jeden element), `branch` to niepusta lista elementów contact/compare łączonych szeregowo, szersza niż zakres daje `PRJ055`; gałąź ląduje w nowym rzędzie pod rzędem kotwicy, a kolidujące elementy poniżej są przesuwane w dół; zakres z cewką, blokiem funkcyjnym lub pionową linią 101 w środku daje `PRJ055`).
- Return Strip nie może być celem ani kotwicą `after` (`PRJ052`); kotwica `before` na Return Strip oznacza koniec podprogramu. Szczebel z etykietą daje ostrzeżenie `PRJ053`. Gałąź OR w istniejącym szczeblu dodasz akcją `add-parallel` (nie `insert-before`/`insert-after`); pełny szczebel z OR wstawisz też operacją `insert` albo `replace` (szczebel w formacie jak w sekcji `rungs` podprogramu).
- Kody: `PRJ050` komentarz-strażnik lub numer szczebla, `PRJ051` konflikt operacji (np. ten sam szczebel w dwóch operacjach strukturalnych albo podprogram dwa razy w `ladder`), `PRJ052` Return Strip chroniony, `PRJ053` szczebel z etykietą zmieniony, `PRJ054` nie znaleziono elementu lub typ/operand niezgodny z `expect`, `PRJ055` edycja elementu nieobsługiwana (inna rodzina, brak miejsca, złączenie), `PRJ056` niezgodna klasa operandu w `rebind`, `PRJ057` `rebind` bez trafień, `PRJ058` funkcja nieedytowalna.

### Pełny projekt (`project`)

Jedno polecenie dopisuje do projektu .vlp operandy, nowe podprogramy, szczeble do istniejących podprogramów, ekrany HMI, trendy oraz Data Tables. Manifest (`examples\project-manifest.json`) ma sekcje opcjonalne: `operands`, `subroutines`, `append`, `displays`, `trends`, `dataTables`, `trendHistoryLimit`; ścieżki `file` są względne do katalogu manifestu. Dokładnie jedno z `--base <projekt.vlp>` (zmiany w kopii istniejącego projektu) albo `--template <pusty.vlp>` (pusty projekt utworzony w VisiLogic dla danego modelu PLC). Ekrany z `startup: true` są dozwolone tylko w trybie `--template` (w `--base` błąd `PRJ032`), dlatego przykład używa `project-display.json` bez ekranu startowego.

```powershell
vlgen schema project
vlgen project --manifest examples\project-manifest.json --base projekt.vlp --output wynik\projekt.vlp --dry-run --json
vlgen project --manifest examples\project-manifest.json --base projekt.vlp --output wynik\projekt.vlp --json
vlgen project --manifest examples\project-manifest.json --template pusty_V350.vlp --output wynik\nowy.vlp --force
vlgen verify project --file wynik\projekt.vlp --json
```

- `--sign auto|com|none` (domyślnie `auto`): nowa funkcja w `.vlp` wymaga podpisu projektu (ProjectTable 58) przez COM VisiLogic, dostępny tylko w procesie x86 (`capabilities --json`, pole `comSigning`). Bez podpisu nowe podprogramy trafiają do `<output>.<nazwa>.vlx`, a Data Tables do `<output>.datatables.xml`; plik `.vlp` nie zawiera wtedy nowych funkcji.
- Przykładowy manifest jest neutralny i na istniejącym projekcie może kolidować z zajętymi adresami (`PRJ011`, `PRJ012`, `PRJ014`). Przed zapisem do projektu dobierz wolne adresy na podstawie `vlgen inspect`.
- Plik wynikowy nie może być plikiem źródłowym; istniejący plik wynikowy i pliki boczne wymagają `--force`. Źródło nigdy nie jest modyfikowane.
- Elementy ekranu typu `trend` mogą wskazywać trend z sekcji `trends` polem `trend` (nazwa). W poleceniu `display` pole `trend` jest ignorowane (ostrzeżenie `DISPLAY_TREND_IGNORED`).
- Kody planowania: `PRJ010` adres poza zakresem, `PRJ011` wielokrotny zapis operandu (ostrzeżenie), `PRJ012` nadpisany opis, `PRJ013` operand dotyku spoza MB, `PRJ014` bit MB dotyku zapisywany też w LAD (ostrzeżenie; zamierzone tylko, gdy LAD kasuje bit po obsłużeniu), `PRJ020` podprogram już istnieje, `PRJ021` wywołanie nieistniejącego podprogramu, `PRJ022` nieznany trend, `PRJ023` nazwa ekranu zajęta, `PRJ024` limit historii trendów, `PRJ025` nazwa trendu zajęta, `PRJ026` przekroczony zakres identyfikatorów, `PRJ027` szablon trendu, `PRJ028` trend za mały, `PRJ030` podprogram wyeksportowany do `.vlx`, `PRJ031` pominięty szczebel, `PRJ032` startup w projekcie bazowym, `PRJ033` więcej niż jeden ekran `startup` w trybie `--template`, `PRJ034` ekran startowy szablonu nie jest pusty (ma elementy HMI), `PRJ035` (informacja) usunięto puste szczeble szablonu z funkcji, do której plan dopisuje szczeble, `PRJ040` Data Tables w pliku XML.
- Tryb `--template`: ekran z `startup: true` nie tworzy nowej strony, tylko przejmuje pustą stronę startową szablonu (jej `Id`, GUID i wiersz DLU, który dostaje `TopicType` 3); skoki na ten ekran wskazują jego `Id`. Puste szczeble (bez elementów, komentarza i etykiety, poza Return Strip) w `! Main Routine` i podprogramach użytkownika, do których dopisuje sekcja `append`, są usuwane; funkcje objęte sekcją `ladder` i `_Start` nie są ruszane. W `--json` pola `summary.startupReplaced` (bool) i `summary.emptyRungsRemoved` (liczba) opisują te zmiany.

### Projekt od zera (`project --new`, `model import`, `model list`)

Zamiast gotowego pustego projektu `--template` można użyć **paczki modelu** (`<Id>.vlmodel.json.gz`: schemat Jet i dane startowe pustego projektu). Paczkę importuje się raz z pustego projektu utworzonego w VisiLogic dla danego modelu; potem `project --new` buduje bazę z paczki.

```powershell
vlgen model import --file pusty_V350.vlp --json
vlgen model list --json
vlgen project --new V350-35-R34 --output wynik\pusty.vlp --json
vlgen project --manifest examples\project-template-startup.json --new V350-35-R34 --output wynik\nowy.vlp --dry-run --json
vlgen project --manifest examples\project-template-startup.json --new V350-35-R34 --output wynik\nowy.vlp --force --json
```

- `model import --file <pusty.vlp|.udb> [--output <katalog>] [--id <Id>] [--force]`: domyślny katalog to `templates\models`; istniejącą paczkę nadpisuje tylko `--force` (`MOD001`). Id wynika z `HW_Elements`: samo `Cpu` bez konfiguracji I/O, `Io` gdy zaczyna się od `Cpu` (np. `V350-35-R34`), w innym razie `Cpu_Io` (np. `V-1210_V200-18-E1`); `--id` zastępuje wyliczone Id. Po zapisie samosprawdzenie (budowa bazy z paczki, ponowny import, porównanie): różnice to `MOD010` i kod wyjścia 3. `summary`: `id`, `plcModel`, `cpu`, `io`, `databaseVersion`, `tables`, `views`, `rows`, `manifestSupported`, `manifestMissing`, `packBytes`, `selfCheckDifferences`. Paczka nie zawiera ścieżki projektu (`ProjectTable` 24 pusta) ani artefaktów kompilacji: dziennika `Events` i wierszy `DownloadDLUs` spoza slotów szablonu (`TemplateGuid = false`; VisiLogic zapisuje w nich m.in. ścieżkę i nazwę konta Windows). Odtworzy je Build All. Importuj wyłącznie puste projekty.
- `model list`: paczki z `templates\models` (`summary.models[]`: `id`, `cpu`, `io`, `databaseVersion`, `manifestSupported`); te same dane są w `capabilities --json` (`data.models`).
- `project --new <model>`: `<model>` to Id, Cpu lub Io paczki (bez wielkości liter); wzajemnie wykluczające się z `--base` i `--template`. `--manifest` jest opcjonalny: bez niego powstaje sam pusty projekt (z weryfikacją). Z manifestem działa ten sam potok co `--template` (ekran `startup` przejmuje pusty ekran startowy modelu). `summary.mode` = `new`, dodatkowo `model`, `modelDatabaseVersion` i `builderWarnings`.
- `PRJ036`: schemat paczki nie zawiera tabel lub kolumn potrzebnych do zapisu manifestu (lista w komunikacie), nic nie zapisano; dotyczy modeli starszej rodziny. Sam pusty projekt bez manifestu nadal powstaje.
- `PRJ037` (ostrzeżenie): pusty projekt `--new` bez manifestu z modelu starszej rodziny; weryfikator PRJ1xx nie czyta tego schematu, więc plik nie jest sprawdzany (odpowiada paczce sprawdzonej przy `model import`). Potwierdź otwarciem i Build All w VisiLogic.
- `PRJ038` (błąd): ekrany przygotowane dla większej rozdzielczości (pole `screen`) niż panel modelu sterownika; ekrany nie są planowane, nic nie zapisano. Zmień `screen` i układ elementów.
- `PRJ039` (ostrzeżenie): rozdzielczość ekranów mniejsza niż panel (ekrany zajmą lewy górny róg) albo model sterownika bez znanej rozdzielczości (ekrany sprawdzone tylko względem pola `screen`). `summary.panelModel` i `summary.panelScreen` pokazują model i rozdzielczość panelu.
- `--dry-run` z `--new` sprawdza paczkę, manifest i bramkę schematu, ale nie buduje bazy Jet (pełny plan zależy od zbudowanej bazy).
- Inne kody: `MOD011` ostrzeżenie budowy bazy (np. relacja bez wymuszania zapisana bez DAO), `MOD020` model bez obsługi manifestu (ostrzeżenie importu), `MOD030` nieczytelny plik w katalogu modeli.

### Przykładowy program z pełną logiką i ekranami (`demo-zbiornik/`)

Katalog `examples/demo-zbiornik/` zawiera kompletny program demonstracyjny: symulację zbiornika z pompą i zaworem. Logika jest wspólna, a ekrany są osobno dla każdej rozdzielczości panelu.

| Plik | Zawartość |
| :--- | :--- |
| `symulacja.json` | Podprogram `Symulacja` (10 szczebli): takt 0,5 s (T10), pompa SET/RESET z warunkami min/max (porównania), OR wyłączenia, zawór, INC/DEC poziomu, licznik cykli napełniania, alarm czasu napełniania, blokada awaryjna i reset |
| `manifest-<WxH>.json` | Operandy z `powerUp`, podprogram z pliku, 2 szczeble w `! Main Routine` (Start/Stop z podtrzymaniem i OR, wywołanie `Symulacja`), trend `TrendPoziom`, ekrany z `ekrany-<WxH>.json` |
| `ekrany-<WxH>.json` | 4 ekrany: `1_Glowny` (startowy: bargraf, stany, START/STOP, blokada), `2_Ustawienia` (min/max/limit z klawiaturą), `3_Alarmy` (alarm, blokada, RESET), `4_Trend`; nawigacja przyciskami MB 1-4 |

| Manifest | Modele (`project --new`) |
| :--- | :--- |
| `manifest-320x240.json` | `V350-35-R34`, `V560-60`, `V-570`, `SM35-J-T20`, `V-Color` |
| `manifest-480x272.json` | `V430-J-R34`, `SM43-J-T20` |
| `manifest-800x480.json` | `V-700`, `SM70-J-T20` |
| `manifest-800x600.json` | `V-1040`, `V-1210_V200-18-E1` |

```powershell
vlgen project --manifest examples\demo-zbiornik\manifest-480x272.json --new SM43-J-T20 --sign com --output wynik\demo_SM43.vlp --json
```

- Podpis COM (`--sign com`, vlgen x86 na stacji z VisiLogic) jest potrzebny, bo manifest dodaje podprogram. Bez COM podprogram trafia do osobnego `.vlx` (`PRJ030`), a szczebel wywołania jest pomijany (`PRJ031`).
- Oczekiwane ostrzeżenia: `PRJ011` (MB 43, MB 44, MB 46, MI 40, MI 45 zapisywane w kilku szczeblach SET/RESET/INC/DEC, celowo) i `PRJ035` (usunięte puste szczeble szablonu).
- Modele starszej rodziny (V120, V130, V230, V260, V280, V290, V530) nie obsługują manifestu (`PRJ036`); dla nich tylko pusty projekt `project --new <model>`.

### Weryfikacja projektu (`verify project`)

- Kody weryfikatora (`verify project`, uruchamiany także po zapisie): `PRJ100` podsumowanie, `PRJ101` nie archiwum ZIP, `PRJ102` brak bazy, `PRJ110`-`PRJ120` spójność szczebli, operandów, HMI, DLU i wywołań (`PRJ112`: podprogram i procedura główna mają dokładnie jeden Return Strip na końcu, start modułu `_Start` żadnego), `PRJ121` historia trendów, `PRJ122` podpis niezgodny ze wzorem z `ProjectTable 121` lub z CRC tabeli funkcji (VisiLogic odrzuci plik, Error 20101025), `PRJ123` podpis sprawdzony tylko ze wzorem (bez COM VisiLogic; pełna kontrola wymaga COM), `PRJ124` dwa elementy (poza liniami 100/101) w tym samym polu siatki jednego szczebla, `PRJ125` (ostrzeżenie) pionowa linia złączenia (101) bez styku z elementem lub linią sąsiedniego rzędu. Błąd weryfikacji po zapisie daje kod 3 i komunikat, by nie otwierać pliku w VisiLogic.
