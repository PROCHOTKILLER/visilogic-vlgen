using System.Globalization;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Tests;

/// <summary>Resolution of the interface language and its effect on localized Core messages.</summary>
[Collection("UiLanguage")]
public sealed class LocalizationTests
{
    [Theory]
    [InlineData("de-DE", "de")]
    [InlineData("de-AT", "de")]
    [InlineData("pl-PL", "pl")]
    [InlineData("en-US", "en")]
    [InlineData("fr-FR", "en")]
    [InlineData("", "en")]
    public void Resolve_SystemCultureOnly_MapsToSupportedLanguageOrEnglish(string systemCulture, string expected)
    {
        var culture = CultureInfo.GetCultureInfo(systemCulture);

        Assert.Equal(expected, UiLanguage.Resolve(null, null, culture));
    }

    [Fact]
    public void Resolve_InvariantCulture_FallsBackToEnglish()
    {
        Assert.Equal("en", UiLanguage.Resolve(null, null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Resolve_EnvironmentBeatsSystem()
    {
        Assert.Equal("pl", UiLanguage.Resolve(null, "pl", CultureInfo.GetCultureInfo("de-DE")));
    }

    [Fact]
    public void Resolve_RequestedBeatsEnvironmentAndSystem()
    {
        Assert.Equal("de", UiLanguage.Resolve("de", "pl", CultureInfo.GetCultureInfo("en-US")));
    }

    [Fact]
    public void Resolve_UnsupportedEnvironmentValue_IsIgnored()
    {
        Assert.Equal("pl", UiLanguage.Resolve(null, "xx", CultureInfo.GetCultureInfo("pl-PL")));
    }

    [Fact]
    public void Resolve_UnsupportedRequestedValue_IsUsageError()
    {
        var ex = Assert.Throws<ArgumentException>(() => UiLanguage.Resolve("xx", null, CultureInfo.GetCultureInfo("pl-PL")));

        Assert.Contains("en, de, pl", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("DE", "de")]
    [InlineData(" pl ", "pl")]
    public void Resolve_RequestedValue_IsCaseInsensitiveAndTrimmed(string requested, string expected)
    {
        Assert.Equal(expected, UiLanguage.Resolve(requested, null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Apply_SetsUiCultureButNotFormattingCulture()
    {
        var formattingBefore = CultureInfo.CurrentCulture;
        try
        {
            var applied = UiLanguage.Apply("de");

            Assert.Equal("de", applied);
            Assert.Equal("de", UiLanguage.Current);
            Assert.Equal("de", CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
            Assert.Same(formattingBefore, CultureInfo.CurrentCulture);
        }
        finally
        {
            UiLanguage.Apply("en");
        }
    }

    [Theory]
    [InlineData("en", "Verification finished")]
    [InlineData("de", "Prüfung abgeschlossen")]
    [InlineData("pl", "Weryfikacja zakończona")]
    public void AddVerification_UsesActiveLanguage(string language, string expectedFragment)
    {
        try
        {
            UiLanguage.Apply(language);
            var result = new ToolResult("verify");
            result.AddVerification(new VisiLogicGenerators.Core.Verification.VerificationReport("x"));

            Assert.Contains(result.Messages, m => m.Contains(expectedFragment, StringComparison.Ordinal));
        }
        finally
        {
            UiLanguage.Apply("en");
        }
    }

    [Fact]
    public void ToolResultJson_CarriesActiveLanguage()
    {
        try
        {
            UiLanguage.Apply("pl");
            var json = ToolResultJson.Serialize(new ToolResult("capabilities"), "2.0.0-test");

            using var document = System.Text.Json.JsonDocument.Parse(json);
            Assert.Equal("pl", document.RootElement.GetProperty("language").GetString());
        }
        finally
        {
            UiLanguage.Apply("en");
        }
    }
}

/// <summary>Switching the UI language is process-wide state, so these tests must not run in parallel with each other.</summary>
[CollectionDefinition("UiLanguage", DisableParallelization = true)]
public sealed class UiLanguageSerialGroup;
