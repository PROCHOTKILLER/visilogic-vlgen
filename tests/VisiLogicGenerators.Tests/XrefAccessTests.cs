using VisiLogicGenerators.Core.Inspection.Xref;

namespace VisiLogicGenerators.Tests;

/// <summary>Classifier of a ladder element's access to an operand (xref), without a database.</summary>
public sealed class XrefAccessTests
{
    [Theory]
    [InlineData(200, 1, 0, XrefAccess.Read)]
    [InlineData(201, 1, 0, XrefAccess.Read)]
    [InlineData(202, 1, 0, XrefAccess.Read)]
    [InlineData(203, 1, 0, XrefAccess.Read)]
    [InlineData(300, 1, 0, XrefAccess.Read)]
    [InlineData(300, 2, 0, XrefAccess.Read)]
    [InlineData(305, 1, 0, XrefAccess.Read)]
    public void Classify_ContactAndCompare_ReadInputPins(int type, int inIdx, int outIdx, string expected)
    {
        var info = XrefAccess.Classify(type, inIdx, outIdx);

        Assert.Equal(new XrefAccessInfo(expected, false), info);
    }

    [Theory]
    [InlineData(204)]
    [InlineData(205)]
    [InlineData(206)]
    [InlineData(207)]
    [InlineData(212)]
    public void Classify_Coil_WritesOutputPin(int type)
    {
        Assert.Equal(new XrefAccessInfo(XrefAccess.Write, false), XrefAccess.Classify(type, 0, 1));
    }

    [Fact]
    public void Classify_ContactOnOutputPin_IsUnknownNotInferred()
    {
        Assert.Equal(new XrefAccessInfo(XrefAccess.Unknown, false), XrefAccess.Classify(200, 0, 1));
        Assert.Equal(new XrefAccessInfo(XrefAccess.Unknown, false), XrefAccess.Classify(204, 1, 0));
    }

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    [InlineData(405)]
    [InlineData(406)]
    [InlineData(407)]
    [InlineData(900)]
    [InlineData(1300)]
    public void Classify_MathMovAndLinearize_FollowPinDirection(int type)
    {
        Assert.Equal(new XrefAccessInfo(XrefAccess.Read, false), XrefAccess.Classify(type, 1, 0));
        Assert.Equal(new XrefAccessInfo(XrefAccess.Read, false), XrefAccess.Classify(type, 2, 0));
        Assert.Equal(new XrefAccessInfo(XrefAccess.Write, false), XrefAccess.Classify(type, 0, 1));
        Assert.Null(XrefAccess.Classify(type, 0, 0));
    }

    [Theory]
    [InlineData(1500)]
    [InlineData(1501)]
    public void Classify_IncAndDec_ReadWrite(int type)
    {
        Assert.Equal(new XrefAccessInfo(XrefAccess.ReadWrite, false), XrefAccess.Classify(type, 0, 1));
    }

    [Theory]
    [InlineData(601)]
    [InlineData(603)]
    public void Classify_CallAndLoadHmi_Call(int type)
    {
        Assert.Equal(new XrefAccessInfo(XrefAccess.Call, false), XrefAccess.Classify(type, 1, 0));
    }

    [Theory]
    [InlineData(100)]
    [InlineData(101)]
    [InlineData(602)]
    public void Classify_WireAndReturn_Unknown(int type)
    {
        Assert.Equal(new XrefAccessInfo(XrefAccess.Unknown, false), XrefAccess.Classify(type, 1, 0));
    }

    [Theory]
    [InlineData(1217, 1, 0, XrefAccess.Read)]
    [InlineData(1218, 0, 1, XrefAccess.Write)]
    [InlineData(1844, 2, 0, XrefAccess.Read)]
    public void Classify_UnknownOpcode_InfersFromPin(int type, int inIdx, int outIdx, string expected)
    {
        Assert.Equal(new XrefAccessInfo(expected, true), XrefAccess.Classify(type, inIdx, outIdx));
    }

    [Fact]
    public void Classify_UnknownOpcodeWithoutPins_ReturnsNull()
    {
        Assert.Null(XrefAccess.Classify(1400, 0, 0));
    }

    [Fact]
    public void IsKnownElement_DistinguishesKnownAndUnknownCodes()
    {
        Assert.True(XrefAccess.IsKnownElement(200));
        Assert.True(XrefAccess.IsKnownElement(900));
        Assert.True(XrefAccess.IsKnownElement(603));
        Assert.True(XrefAccess.IsKnownElement(100));
        Assert.False(XrefAccess.IsKnownElement(1217));
    }
}
