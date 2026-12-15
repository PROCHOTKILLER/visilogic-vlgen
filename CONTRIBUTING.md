# Współtworzenie vlgen

## Wymagania

- Windows x86
- Visual Studio 2026 lub .NET 10 SDK
- Microsoft Jet OLEDB 4.0 dla testów integrujących prawdziwe pliki VisiLogic

## Przygotowanie

```powershell
dotnet restore
dotnet build
dotnet test
```

Zmiany programistyczne kieruj do gałęzi `test`; gałąź `main` jest przeznaczona dla przyjętych wydanych wersji.

## Zasady

- Nie commituj plików `.vlp`, baz, sekretów ani danych pochodzących z rzeczywistych projektów.
- Nie commituj `appsettings.Local.json`, wyników generatorów i katalogów `bin`, `obj` oraz `publish`.
- Dodaj testy xUnit dla zmian logiki.
- Zachowaj kody błędów i formaty JSON zgodne z istniejącymi wzorcami.
- Sprawdzaj wynik w VisiLogic i uruchom **Build All** przed rozpowszechnieniem wygenerowanych projektów.
- Nie zmieniaj centralnych wersji pakietów bez osobnego uzasadnienia i sprawdzenia zależności.

Przed wysłaniem pull requestu uruchom `dotnet build` i `dotnet test`, a następnie opisz zakres zmian, wpływ na formaty wejściowe i sposób weryfikacji.
