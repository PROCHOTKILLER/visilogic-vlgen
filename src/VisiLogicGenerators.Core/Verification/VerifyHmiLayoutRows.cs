namespace VisiLogicGenerators.Core.Verification;

/// <summary>
/// Element HMI z geometrią i kolumnami lustrzanymi (<c>HMI_Elements</c>) dla kontroli PRJ133-PRJ137.
/// <see cref="TouchOprndAddr"/> i <see cref="VisibleOpAddr"/> równe -1 oznaczają brak operandu, -2 (dotyk) pole wpisu z klawiatury;
/// <see cref="Binary"/> to property bag, a <see cref="Text"/> kolumna <c>Text</c>.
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

/// <summary>Wiersz <c>HMI_Operands</c> z celem operandu (<c>OprndPurpose</c>: 1 = zmienna, 2 = dotyk, 5 = widoczność).</summary>
public sealed record VerifyHmiPurposeRow(int ElementId, int Purpose, int Type, int Address);

/// <summary>Wiersz <c>tblFonts</c>: <see cref="FontCrc"/> to klucz używany w <c>HMI_Elements.FontNumber</c>, <see cref="Header"/> to <c>FontHeader</c>.</summary>
public sealed record VerifyFontRow(int FontCrc, byte[]? Header);
