using System.Data;
using System.Data.OleDb;
using System.Globalization;
using System.Runtime.InteropServices;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Database;

/// <summary>Access to the Jet 4.0 databases inside VisiLogic files (<c>VisiLogicDatabase</c> section).</summary>
public sealed class VisiLogicDatabaseOptions
{
    public const string SectionName = "VisiLogicDatabase";
    public const string JetProvider = "Microsoft.Jet.OLEDB.4.0";

    // [ARCHITECTURE AND ADR]
    // Fixed vendor password: VisiLogic protects the Jet databases with it in every installation, so it is not a secret
    // of a particular project (user decision 2026-11-25). Configuration can override it.
    public const string DefaultPassword = "UniOpenSesame";

    /// <summary>Password override (appsettings.Local.json / VisiLogicDatabase__Password); empty = <see cref="DefaultPassword"/>.</summary>
    public string? Password { get; set; }

    public bool IsPasswordOverridden => !string.IsNullOrEmpty(Password);

    public string EffectivePassword => IsPasswordOverridden ? Password! : DefaultPassword;

    /// <summary>OLE DB provider name; empty = <see cref="JetProvider"/>, the only allowed value (x86 process only).</summary>
    public string? Provider { get; set; }

    public string ResolveProvider() => ResolveProvider(Provider, Environment.Is64BitProcess);

    // [ARCHITECTURE AND ADR]
    // Decision 2026-12-07: ACE support (x64 process) removed. Writing .vlp files through Microsoft.ACE.OLEDB.16.0
    // produces a file that passes the vlgen checks, but VisiLogic Build All reports "Compile 34 -2147217887"
    // (duplicate in a Jet index). The same write through Jet 4.0 (x86 process) is correct, so vlgen runs
    // only as an x86 process and the only allowed provider is Microsoft.Jet.OLEDB.4.0.
    // [WARNINGS AND CONSEQUENCES]
    // Jet 4.0 is built into Windows only as 32-bit; in a 64-bit process the method throws PlatformNotSupportedException.
    public static string ResolveProvider(string? configured, bool is64BitProcess)
    {
        if (is64BitProcess)
        {
            throw new PlatformNotSupportedException(CoreText.Database_X86Only);
        }

        if (string.IsNullOrWhiteSpace(configured))
        {
            return JetProvider;
        }

        var provider = configured.Trim();
        if (!string.Equals(provider, JetProvider, StringComparison.OrdinalIgnoreCase))
        {
            throw new NotSupportedException(Msg.Format(CoreText.Database_ProviderNotSupported, provider, JetProvider));
        }

        return JetProvider;
    }

    /// <summary>Checks whether the OLE DB provider is registered for the architecture of the current process.</summary>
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
            // [ERROR HANDLING AND EDGE CASES]
            // A damaged provider registry is treated as missing; opening the database will show the real error.
            return false;
        }
    }

    /// <summary>
    /// Builds the connection string for the given provider; a null <paramref name="password"/> omits the database password.
    /// The method does not depend on the process architecture, so it can be tested in an x64 host.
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

    // [WARNINGS AND CONSEQUENCES]
    // The HMI screen template (.udb) has no password while .vlx files do; usePassword=false opens the database without one.
    public OleDbConnection CreateConnection(string databasePath, bool readOnly, bool usePassword = true) =>
        new(BuildConnectionString(ResolveProvider(), databasePath, readOnly, usePassword ? EffectivePassword : null));

    /// <summary>Creates and opens a connection; a missing provider becomes a readable <see cref="PlatformNotSupportedException"/>.</summary>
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
            // [ERROR HANDLING AND EDGE CASES]
            // OleDbConnection.Open() throws InvalidOperationException when the provider is not registered
            // for the process architecture.
            connection.Dispose();
            throw new PlatformNotSupportedException(Msg.Format(CoreText.Database_ProviderNotRegistered, ResolveProvider()), ex);
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }
}
