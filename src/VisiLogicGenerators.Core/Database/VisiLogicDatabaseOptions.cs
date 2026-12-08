using System.Data;
using System.Data.OleDb;
using System.Globalization;
using System.Runtime.InteropServices;

namespace VisiLogicGenerators.Core.Database;

/// <summary>Dostęp do baz Jet 4.0 wewnątrz plików VisiLogic (sekcja <c>VisiLogicDatabase</c>).</summary>
public sealed class VisiLogicDatabaseOptions
{
    public const string SectionName = "VisiLogicDatabase";
    public const string JetProvider = "Microsoft.Jet.OLEDB.4.0";

    // [ARCHITEKTURA I ADR]
    // Stałe hasło dostawcy: VisiLogic zabezpiecza nim bazy Jet w każdej instalacji, więc nie jest sekretem
    // konkretnego projektu (decyzja użytkownika 2026-11-25). Konfiguracja może je nadpisać.
    public const string DefaultPassword = "UniOpenSesame";

    /// <summary>Nadpisanie hasła (appsettings.Local.json / VisiLogicDatabase__Password); puste = <see cref="DefaultPassword"/>.</summary>
    public string? Password { get; set; }

    public bool IsPasswordOverridden => !string.IsNullOrEmpty(Password);

    public string EffectivePassword => IsPasswordOverridden ? Password! : DefaultPassword;

    /// <summary>Nazwa providera OLE DB; puste = <see cref="JetProvider"/>, jedyna dozwolona wartość (proces tylko x86).</summary>
    public string? Provider { get; set; }

    public string ResolveProvider() => ResolveProvider(Provider, Environment.Is64BitProcess);

    // [ARCHITEKTURA I ADR]
    // Decyzja 2026-12-07: obsługa ACE (proces x64) usunięta. Zapis plików .vlp przez Microsoft.ACE.OLEDB.16.0
    // daje plik, który przechodzi kontrole vlgen, ale VisiLogic Build All zgłasza "Compile 34 -2147217887"
    // (duplikat w indeksie Jet). Ten sam zapis przez Jet 4.0 (proces x86) jest poprawny, więc vlgen działa
    // wyłącznie jako proces x86, a jedynym dozwolonym providerem jest Microsoft.Jet.OLEDB.4.0.
    // [OSTRZEŻENIA I KONSEKWENCJE]
    // Jet 4.0 jest wbudowany w Windows tylko jako 32-bit; w procesie 64-bit metoda rzuca PlatformNotSupportedException.
    public static string ResolveProvider(string? configured, bool is64BitProcess)
    {
        if (is64BitProcess)
        {
            throw new PlatformNotSupportedException(
                "vlgen działa tylko jako proces x86 (Jet 4.0); użyj vlgen-x86-portable\\vlgen.exe.");
        }

        if (string.IsNullOrWhiteSpace(configured))
        {
            return JetProvider;
        }

        var provider = configured.Trim();
        if (!string.Equals(provider, JetProvider, StringComparison.OrdinalIgnoreCase))
        {
            throw new NotSupportedException(
                $"Provider '{provider}' nie jest obsługiwany: zapis przez ACE psuje projekty VisiLogic (Compile 34), " +
                $"dozwolony jest tylko {JetProvider}.");
        }

        return JetProvider;
    }

    /// <summary>Sprawdza, czy provider OLE DB jest zarejestrowany dla architektury bieżącego procesu.</summary>
    public static bool IsProviderRegistered(string provider)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        try
        {
            using var sources = new OleDbEnumerator().GetElements();
            return sources.Rows
                .Cast<DataRow>()
                .Any(r => string.Equals(
                    Convert.ToString(r["SOURCES_NAME"], CultureInfo.InvariantCulture),
                    provider,
                    StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is OleDbException or InvalidOperationException or COMException)
        {
            // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
            // Uszkodzony rejestr providerów: traktujemy jak brak; właściwy błąd pokaże próba otwarcia bazy.
            return false;
        }
    }

    /// <summary>
    /// Buduje connection string dla podanego providera; <paramref name="password"/> równe null pomija hasło bazy.
    /// Metoda nie zależy od architektury procesu, więc da się ją sprawdzić testami w hoście x64.
    /// </summary>
    public static string BuildConnectionString(string provider, string databasePath, bool readOnly, string? password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);

        var builder = new OleDbConnectionStringBuilder
        {
            Provider = provider,
            DataSource = databasePath,
        };
        builder["Mode"] = readOnly ? "Share Deny None" : "Share Exclusive";

        if (password is not null)
        {
            builder["Jet OLEDB:Database Password"] = password;
        }

        return builder.ConnectionString;
    }

    // [OSTRZEŻENIA I KONSEKWENCJE]
    // Szablon ekranów HMI (.udb) nie ma hasła, a pliki .vlx je mają; parametr usePassword=false otwiera bazę bez hasła.
    public OleDbConnection CreateConnection(string databasePath, bool readOnly, bool usePassword = true) =>
        new(BuildConnectionString(ResolveProvider(), databasePath, readOnly, usePassword ? EffectivePassword : null));

    /// <summary>Tworzy i otwiera połączenie; brak providera zamienia na czytelny <see cref="PlatformNotSupportedException"/>.</summary>
    public OleDbConnection OpenConnection(string databasePath, bool readOnly, bool usePassword = true)
    {
        var connection = CreateConnection(databasePath, readOnly, usePassword);
        try
        {
            connection.Open();
            return connection;
        }
        catch (InvalidOperationException ex)
        {
            // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
            // OleDbConnection.Open() rzuca InvalidOperationException, gdy provider nie jest zarejestrowany
            // dla architektury procesu.
            connection.Dispose();
            throw new PlatformNotSupportedException(
                $"Provider '{ResolveProvider()}' nie jest zarejestrowany dla tego procesu. " +
                "Jet 4.0 jest wbudowany w Windows tylko jako 32-bit; uruchom wersję x86 programu (vlgen-x86-portable\\vlgen.exe).",
                ex);
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }
}
