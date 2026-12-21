using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Tests;

/// <summary>Odcisk szczebla drabinki (RungFingerprint) i jego udział w <c>inspect --section ladder</c>.</summary>
public sealed class RungFingerprintTests
{
    private static readonly ExtractedDatabase RawSource = new("x.udb", VisiLogicFileKind.Database, null);

    private static FingerprintElement Contact(int address = 1) =>
        new(200, 0, 0, 0, 0, 0, [new FingerprintPin(1, 0, RungFingerprint.OperandText(1, address, _ => null, _ => null))]);

    private static FingerprintElement Coil(int address = 2) =>
        new(204, 9, 0, 0, 0, 0, [new FingerprintPin(0, 1, RungFingerprint.OperandText(1, address, _ => null, _ => null))]);

    [Fact]
    public void Canonical_ContactToCoil_HasDocumentedFormat()
    {
        var text = RungFingerprint.Canonical([Coil(), Contact()]);

        Assert.Equal("E|200|0|0|0|0|0|i1o0=1:1\nE|204|9|0|0|0|0|i0o1=1:2", text);
    }

    [Fact]
    public void Compute_HasPrefixAndSixteenLowercaseHexDigits()
    {
        var fingerprint = RungFingerprint.Compute([Contact(), Coil()]);

        Assert.StartsWith("fp1:", fingerprint, StringComparison.Ordinal);
        Assert.Equal(4 + 16, fingerprint.Length);
        Assert.True(RungFingerprint.IsValid(fingerprint));
    }

    [Fact]
    public void Compute_IsIndependentOfElementOrder()
    {
        Assert.Equal(
            RungFingerprint.Compute([Contact(), Coil()]),
            RungFingerprint.Compute([Coil(), Contact()]));
    }

    [Fact]
    public void Compute_ChangesWithOperandAddress()
    {
        Assert.NotEqual(
            RungFingerprint.Compute([Contact(1), Coil()]),
            RungFingerprint.Compute([Contact(5), Coil()]));
    }

    [Fact]
    public void Compute_ChangesWithGeometryAndType()
    {
        var baseline = RungFingerprint.Compute([Contact(), Coil()]);
        var moved = new FingerprintElement(204, 10, 0, 0, 0, 0, [new FingerprintPin(0, 1, "1:2")]);
        var retyped = new FingerprintElement(205, 9, 0, 0, 0, 0, [new FingerprintPin(0, 1, "1:2")]);

        Assert.NotEqual(baseline, RungFingerprint.Compute([Contact(), moved]));
        Assert.NotEqual(baseline, RungFingerprint.Compute([Contact(), retyped]));
    }

    [Fact]
    public void OperandText_FormatsConstantsCallsPagesAndUnknowns()
    {
        static string? Constant(int address) => address == 5 ? "100" : null;
        static string? Name(int id) => id == 4 ? "Pomocnicza" : null;

        Assert.Equal("k:100", RungFingerprint.OperandText(37, 5, Constant, Name));
        Assert.Equal("k?6", RungFingerprint.OperandText(37, 6, Constant, Name));
        Assert.Equal("f:Pomocnicza", RungFingerprint.OperandText(31, 4, Constant, Name));
        Assert.Equal("f#9", RungFingerprint.OperandText(31, 9, Constant, Name));
        Assert.Equal("p:3", RungFingerprint.OperandText(30, 3, Constant, Name));
        Assert.Equal("3:12", RungFingerprint.OperandText(3, 12, Constant, Name));
    }

    [Fact]
    public void Canonical_EscapesNonAsciiOperandText()
    {
        var element = new FingerprintElement(601, 0, 0, 0, 0, 0, [new FingerprintPin(1, 0, "f:Zażółć")]);

        var text = RungFingerprint.Canonical([element]);

        Assert.All(text, c => Assert.True(c is >= ' ' and <= '~' || c == '\n'));
        Assert.Contains("\\u017c", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("100", "100")]
    [InlineData("100.0", "100")]
    [InlineData(" 1.50 ", "1.5")]
    [InlineData("abc", "abc")]
    public void NormalizeConstant_Text_UsesInvariantDecimalForm(string text, string expected)
    {
        Assert.Equal(expected, RungFingerprint.NormalizeConstant(text));
    }

    [Fact]
    public void NormalizeConstant_EmptyText_ReturnsNull()
    {
        Assert.Null(RungFingerprint.NormalizeConstant((string?)null));
        Assert.Null(RungFingerprint.NormalizeConstant("  "));
        Assert.Equal("100", RungFingerprint.NormalizeConstant(100m));
        Assert.Equal("1.5", RungFingerprint.NormalizeConstant(1.50m));
    }

    [Fact]
    public void NormalizeName_TrimsAndCutsAtNul()
    {
        Assert.Equal("Main", RungFingerprint.NormalizeName(" Main\0junk"));
        Assert.Equal(string.Empty, RungFingerprint.NormalizeName(null));
    }

    [Theory]
    [InlineData("fp1:0123456789abcdef", true)]
    [InlineData("fp1:0123456789ABCDEF", false)]
    [InlineData("fp1:0123456789abcde", false)]
    [InlineData("fp2:0123456789abcdef", false)]
    [InlineData("fp1:0123456789abcdeg", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsValid_ChecksPrefixLengthAndLowercaseHex(string? text, bool expected)
    {
        Assert.Equal(expected, RungFingerprint.IsValid(text));
    }

    private static InspectionSnapshot Snapshot(string comment, int elementId, int stripId, int address) => new()
    {
        LadderFunctions = [new LadderFunctionRow(3, "Sterowanie", 3)],
        LadderStrips = [new LadderStripRow(stripId, 3, 1, false, comment, "L1", 14)],
        LadderElements =
        [
            new LadderElementRow(elementId, stripId, 200, 0, 4, 0, 0, 0),
            new LadderElementRow(elementId + 1, stripId, 204, 9, 4, 0, 0, 0),
        ],
        LadderBindings =
        [
            new LadderBindingRow(elementId, 1, address, 1, 0),
            new LadderBindingRow(elementId + 1, 1, 22, 0, 1),
        ],
    };

    private static LadderRungInfo FirstRung(InspectionSnapshot snapshot) =>
        InspectionBuilder.Build("p.vlp", RawSource, snapshot, InspectSections.Ladder, "Sterowanie").Report.Ladder![0].Rungs[0];

    [Fact]
    public void Build_Ladder_FingerprintIgnoresIdsCommentAndLabel()
    {
        var a = FirstRung(Snapshot("Pierwszy", 100, 10, 20));
        var b = FirstRung(Snapshot("Inny komentarz", 500, 77, 20));

        Assert.Equal(10, a.StripId);
        Assert.Equal(77, b.StripId);
        Assert.NotNull(a.Fingerprint);
        Assert.True(RungFingerprint.IsValid(a.Fingerprint));
        Assert.Equal(a.Fingerprint, b.Fingerprint);
    }

    [Fact]
    public void Build_Ladder_FingerprintChangesWhenOperandChanges()
    {
        var a = FirstRung(Snapshot("K", 100, 10, 20));
        var b = FirstRung(Snapshot("K", 100, 10, 21));

        Assert.NotEqual(a.Fingerprint, b.Fingerprint);
    }
}
