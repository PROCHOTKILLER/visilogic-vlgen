using VisiLogicGenerators.Core.Projects;

namespace VisiLogicGenerators.Tests;

public sealed class ProjectSignerTests
{
    // Fikcyjne znaczniki czasu i CRC (nie pochodzą z żadnego projektu);
    // wzór: DD | MM*1e8+YY*1e6+HMS+CRC (10 cyfr, zera wiodące) | DD-1 | MM+84 | 16 | HMS+282606.
    private const string TwoDigitDay = "17_12_26_09_30_15";
    private const string SingleDigitDay = "07_12_26_09_30_15";
    private const long Crc = 123456;
    private const long NegativeCrc = -935757848;
    private const string TwoDigitDaySignature = "171226216471169616375621";
    private const string SingleDigitDaySignature = "7122621647169616375621";
    private const string NegativeCrcSignature = "170290335167169616375621";

    [Fact]
    public void TryBuild_TwoDigitDay_Gives24Chars()
    {
        Assert.True(ProjectSignature.TryBuild(TwoDigitDay, Crc, out var signature));
        Assert.Equal(TwoDigitDaySignature, signature);
        Assert.Equal(24, signature.Length);
    }

    [Fact]
    public void TryBuild_SingleDigitDay_Gives22Chars()
    {
        Assert.True(ProjectSignature.TryBuild(SingleDigitDay, Crc, out var signature));
        Assert.Equal(SingleDigitDaySignature, signature);
        Assert.Equal(22, signature.Length);
    }

    [Fact]
    public void TryBuild_SingleDigitMonth_PadsMiddleTo10Digits()
    {
        Assert.True(ProjectSignature.TryBuild("07_05_26_09_30_15", Crc, out var signature));
        Assert.Equal("7052621647168916375621", signature);
    }

    // [INTENCJA I POWÓD DZIAŁANIA]
    // COM VisiLogic zwraca CRC 32-bitowe ze znakiem; przy ujemnym CRC część środkowa ma 9 cyfr i VisiLogic dopełnia ją zerem
    // (stan potwierdzony na projektach rodziny V zapisanych przez VisiLogic), więc podpis ma tę samą długość co przy CRC dodatnim.
    [Fact]
    public void TryBuild_NegativeCrc_PadsMiddleWithLeadingZero()
    {
        Assert.True(ProjectSignature.TryBuild(TwoDigitDay, NegativeCrc, out var signature));
        Assert.Equal(NegativeCrcSignature, signature);
        Assert.Equal(24, signature.Length);
    }

    [Theory]
    [InlineData(-1_226_093_016L)]
    [InlineData(9_000_000_000L)]
    public void TryBuild_MiddleOutside10Digits_ReturnsFalse(long crc)
    {
        Assert.False(ProjectSignature.TryBuild(TwoDigitDay, crc, out _));
    }

    [Fact]
    public void TryExtractCrc_LeadingZeroMiddle_GivesNegativeCrc()
    {
        Assert.True(ProjectSignature.TryExtractCrc(TwoDigitDay, NegativeCrcSignature, out var crc));
        Assert.Equal(NegativeCrc, crc);
        Assert.Equal(ProjectSignatureState.Verified, ProjectSignature.Check(TwoDigitDay, NegativeCrcSignature, NegativeCrc));
        Assert.Equal(ProjectSignatureState.Consistent, ProjectSignature.Check(TwoDigitDay, NegativeCrcSignature, null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2026-12-07 09:30:15")]
    [InlineData("7_12_26_09_30_15")]
    public void TryBuild_BadTimestamp_ReturnsFalse(string? pt121)
    {
        Assert.False(ProjectSignature.TryBuild(pt121, Crc, out _));
    }

    [Theory]
    [InlineData(TwoDigitDay, TwoDigitDaySignature)]
    [InlineData(SingleDigitDay, SingleDigitDaySignature)]
    public void TryExtractCrc_RoundTrips(string pt121, string pt58)
    {
        Assert.True(ProjectSignature.TryExtractCrc(pt121, pt58, out var crc));
        Assert.Equal(Crc, crc);
    }

    [Fact]
    public void Check_WithMatchingCrc_IsVerified()
    {
        Assert.Equal(ProjectSignatureState.Verified, ProjectSignature.Check(SingleDigitDay, SingleDigitDaySignature, Crc));
    }

    [Fact]
    public void Check_WithoutCrc_IsConsistent()
    {
        Assert.Equal(ProjectSignatureState.Consistent, ProjectSignature.Check(SingleDigitDay, SingleDigitDaySignature, null));
    }

    [Theory]
    [InlineData(null, ProjectSignatureState.Missing)]
    [InlineData("", ProjectSignatureState.Missing)]
    [InlineData("7122621647169616375620", ProjectSignatureState.Malformed)]
    [InlineData("8122621647169616375621", ProjectSignatureState.Malformed)]
    [InlineData("70122621647169616375621", ProjectSignatureState.Malformed)]
    [InlineData("712262164769616375621", ProjectSignatureState.Malformed)]
    public void Check_BadSignature_IsDetected(string? pt58, ProjectSignatureState expected)
    {
        Assert.Equal(expected, ProjectSignature.Check(SingleDigitDay, pt58, Crc));
    }

    [Fact]
    public void Check_BadTimestamp_IsDetected()
    {
        Assert.Equal(ProjectSignatureState.BadTimestamp, ProjectSignature.Check("07.12.26", SingleDigitDaySignature, Crc));
    }

    // [OSTRZEŻENIA I KONSEKWENCJE]
    // Przesunięcie części środkowej o złą pozycję (cięcie 22-znakowego podpisu jak 24-znakowego) zachowuje strukturę wzoru:
    // bez CRC (bez COM) wygląda poprawnie, wykrywa je dopiero porównanie z CRC tabeli funkcji (z COM).
    [Fact]
    public void Check_MisalignedMiddleShift_DetectedOnlyWithCrc()
    {
        const string Shifted = "7122621647669616375621";

        Assert.Equal(ProjectSignatureState.Consistent, ProjectSignature.Check(SingleDigitDay, Shifted, null));
        Assert.Equal(ProjectSignatureState.CrcMismatch, ProjectSignature.Check(SingleDigitDay, Shifted, Crc));
    }

    [Fact]
    public void TryComputeSignature_BuildsWholeSignatureForNewCrc()
    {
        var ok = ProjectSigner.TryComputeSignature(TwoDigitDay, TwoDigitDaySignature, Crc, Crc + 50, out var signature);

        Assert.True(ok);
        Assert.Equal("171226216521169616375621", signature);
    }

    [Fact]
    public void TryComputeSignature_ReferenceNotReproduced_ReturnsFalse()
    {
        Assert.False(ProjectSigner.TryComputeSignature(TwoDigitDay, TwoDigitDaySignature, Crc + 1, Crc + 50, out var signature));
        Assert.Null(signature);
        Assert.False(ProjectSigner.ReferenceMatches(TwoDigitDay, TwoDigitDaySignature, Crc + 1));
    }

    [Theory]
    [InlineData(-1_226_093_016L)]
    [InlineData(9_000_000_000L)]
    public void TryComputeSignature_MiddleOutside10Digits_ReturnsFalse(long crcNew)
    {
        Assert.True(ProjectSigner.ReferenceMatches(TwoDigitDay, TwoDigitDaySignature, Crc));
        Assert.False(ProjectSigner.TryComputeSignature(TwoDigitDay, TwoDigitDaySignature, Crc, crcNew, out _));
    }

    [Fact]
    public void TryComputeSignature_NegativeCrc_KeepsLengthAndSigns()
    {
        Assert.True(ProjectSigner.TryComputeSignature(TwoDigitDay, TwoDigitDaySignature, Crc, NegativeCrc, out var signature));
        Assert.Equal(NegativeCrcSignature, signature);
        Assert.True(ProjectSigner.ReferenceMatches(TwoDigitDay, NegativeCrcSignature, NegativeCrc));
    }

    [Fact]
    public void SignatureFields_ToString_DoesNotRevealValues()
    {
        var text = new SignatureFields(TwoDigitDay, TwoDigitDaySignature).ToString();

        Assert.DoesNotContain(TwoDigitDaySignature, text, StringComparison.Ordinal);
        Assert.DoesNotContain(TwoDigitDay, text, StringComparison.Ordinal);
    }
}
