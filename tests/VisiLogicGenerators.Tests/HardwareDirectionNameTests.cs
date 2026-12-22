using VisiLogicGenerators.Core.Hardware;
using VisiLogicGenerators.Core.Localization;

namespace VisiLogicGenerators.Tests;

/// <summary>Translations of the direction name used in hardware messages.</summary>
[Collection("UiLanguage")]
public sealed class HardwareDirectionNameTests
{
    [Theory]
    [InlineData("de", "Eingang")]
    [InlineData("pl", "wejście")]
    public void DirectionName_UnderOtherLanguage_IsTranslated(string language, string expected)
    {
        try
        {
            UiLanguage.Apply(language);

            Assert.Equal(expected, HardwareRules.DirectionName(HardwareIoDirection.Input));
        }
        finally
        {
            UiLanguage.Apply("en");
        }
    }
}
