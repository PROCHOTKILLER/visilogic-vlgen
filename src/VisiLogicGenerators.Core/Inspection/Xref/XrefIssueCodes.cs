namespace VisiLogicGenerators.Core.Inspection.Xref;

/// <summary>Kody ustaleń polecenia <c>xref</c> (prefiks XRF); wszystkie mają ważność Info, bo opisują stan projektu, a nie błąd użycia.</summary>
public static class XrefIssueCodes
{
    /// <summary>Info: nieznany kod elementu drabinki; kierunek dostępu (odczyt albo zapis) wywnioskowano z pinu (jedno ustalenie na kod).</summary>
    public const string UnknownElementCode = "XRF001";

    /// <summary>Info: operand jest odczytywany, ale nikt go nie zapisuje (drabinka, HMI, sprzęt).</summary>
    public const string NoWriter = "XRF002";

    /// <summary>Info: operand jest zapisywany, ale nikt go nie odczytuje.</summary>
    public const string NoReader = "XRF003";

    /// <summary>Info: operand zapisuje zarówno drabinka, jak i HMI.</summary>
    public const string WrittenByLadderAndHmi = "XRF004";

    /// <summary>Info: kilka cewek bezpośrednich (coil-direct) steruje tym samym bitem; wygrywa ostatnia wykonana.</summary>
    public const string MultipleDirectCoils = "XRF005";
}
