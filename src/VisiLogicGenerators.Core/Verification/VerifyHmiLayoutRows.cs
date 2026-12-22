namespace VisiLogicGenerators.Core.Verification;

/// <summary>
/// An HMI element with geometry and mirror columns (<c>HMI_Elements</c>) for checks PRJ133-PRJ137.
/// <see cref="TouchOprndAddr"/> and <see cref="VisibleOpAddr"/> equal to -1 mean no operand, -2 (touch) a keypad entry field;
/// <see cref="Binary"/> is the property bag and <see cref="Text"/> the <c>Text</c> column.
/// </summary>
public sealed record VerifyHmiLayoutRow(
    int Id,
    int DisplayId,
    int Type,
    int VarType,
    int Xs,
    int Ys,
    int Dx,
    int Dy,
    int Flat3D = 0,
    int FontNumber = 0,
    int TouchOprndAddr = -1,
    int VisibleOpAddr = -1,
    byte[]? Binary = null,
    string? Text = null);

/// <summary>A <c>HMI_Operands</c> row with the operand purpose (<c>OprndPurpose</c>: 1 = variable, 2 = touch, 5 = visibility).</summary>
public sealed record VerifyHmiPurposeRow(int ElementId, int Purpose, int Type, int Address);

/// <summary>
/// A project font: <see cref="FontCrc"/> is the key used in <c>HMI_Elements.FontNumber</c>, <see cref="Header"/> is
/// <c>tblFonts.FontHeader</c>, or <c>Fonts.FontBitmaps</c> when <see cref="IsLegacy"/>.
/// </summary>
public sealed record VerifyFontRow(int FontCrc, byte[]? Header, bool IsLegacy = false);
