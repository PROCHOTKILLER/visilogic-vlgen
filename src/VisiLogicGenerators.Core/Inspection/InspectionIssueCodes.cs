namespace VisiLogicGenerators.Core.Inspection;

/// <summary>Kody ustaleń polecenia <c>inspect</c> (prefiks INS).</summary>
public static class InspectionIssueCodes
{
    /// <summary>Info: brak tabeli w bazie (dla .vlx/.vld to normalne).</summary>
    public const string MissingTable = "INS001";

    /// <summary>Warning: osierocone rungi lub elementy drabinki.</summary>
    public const string Orphans = "INS002";

    /// <summary>Warning: nieznane kody typów operandów.</summary>
    public const string UnknownOperandTypes = "INS003";

    /// <summary>Warning: błąd odczytu sekcji (schemat zależy od wersji VisiLogic).</summary>
    public const string ReadError = "INS004";
}
