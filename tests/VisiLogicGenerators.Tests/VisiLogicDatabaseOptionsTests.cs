using System.Data.OleDb;
using VisiLogicGenerators.Core.Database;

namespace VisiLogicGenerators.Tests;

public sealed class VisiLogicDatabaseOptionsTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" Microsoft.Jet.OLEDB.4.0 ")]
    public void ResolveProvider_In32BitProcess_ReturnsJet(string? configured)
    {
        Assert.Equal(VisiLogicDatabaseOptions.JetProvider, VisiLogicDatabaseOptions.ResolveProvider(configured, is64BitProcess: false));
    }

    [Fact]
    public void ResolveProvider_In64BitProcess_IsNotSupported()
    {
        Assert.Throws<PlatformNotSupportedException>(
            () => VisiLogicDatabaseOptions.ResolveProvider(null, is64BitProcess: true));
    }

    [Theory]
    [InlineData("Microsoft.ACE.OLEDB.16.0")]
    [InlineData("Microsoft.ACE.OLEDB.12.0")]
    public void ResolveProvider_RejectsAceProviders(string configured)
    {
        Assert.Throws<NotSupportedException>(
            () => VisiLogicDatabaseOptions.ResolveProvider(configured, is64BitProcess: false));
    }

    // [WARNINGS AND CONSEQUENCES]
    // The test host may be an x64 process, and CreateConnection calls ResolveProvider(), which depends on the process architecture,
    // so the connection string is checked through the static BuildConnectionString with an explicit provider.
    [Fact]
    public void BuildConnectionString_WriteModeIsExclusive()
    {
        var connectionString = VisiLogicDatabaseOptions.BuildConnectionString(
            VisiLogicDatabaseOptions.JetProvider, @"C:\temp\routine.vlx", readOnly: false, password: null);
        var builder = new OleDbConnectionStringBuilder(connectionString);

        Assert.Equal(VisiLogicDatabaseOptions.JetProvider, builder.Provider);
        Assert.Contains("Share Exclusive", connectionString, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void EffectivePassword_FallsBackToVendorDefault(string? configured)
    {
        var options = new VisiLogicDatabaseOptions { Password = configured };

        Assert.False(options.IsPasswordOverridden);
        Assert.Equal(VisiLogicDatabaseOptions.DefaultPassword, options.EffectivePassword);
    }

    [Fact]
    public void BuildConnectionString_UsesConfiguredOverride()
    {
        var options = new VisiLogicDatabaseOptions { Provider = VisiLogicDatabaseOptions.JetProvider, Password = "test-only" };

        var connectionString = VisiLogicDatabaseOptions.BuildConnectionString(
            VisiLogicDatabaseOptions.JetProvider, @"C:\temp\routine.vlx", readOnly: true, options.EffectivePassword);
        var builder = new OleDbConnectionStringBuilder(connectionString);

        Assert.True(options.IsPasswordOverridden);
        Assert.Equal("test-only", builder["Jet OLEDB:Database Password"]);
    }

    [Fact]
    public void BuildConnectionString_WithoutPassword_OmitsPasswordProperty()
    {
        var connectionString = VisiLogicDatabaseOptions.BuildConnectionString(
            VisiLogicDatabaseOptions.JetProvider, @"C:\temp\screens.udb", readOnly: true, password: null);

        Assert.DoesNotContain("Database Password", connectionString, StringComparison.OrdinalIgnoreCase);
    }
}
