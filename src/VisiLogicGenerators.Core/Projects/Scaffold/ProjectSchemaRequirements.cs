using VisiLogicGenerators.Core.Verification;

namespace VisiLogicGenerators.Core.Projects.Scaffold;

/// <summary>
/// Tabele i kolumny, których używają czytnik snapshotu, zapis projektu (także drabinki), podpis i weryfikator.
/// Paczka modelu bez któregoś z nich nie nadaje się do budowy projektu z manifestem.
/// </summary>
public static class ProjectSchemaRequirements
{
    private sealed record Requirement(string Table, string[] Columns);

    // [ARCHITEKTURA I ADR]
    // Lista jest utrzymywana ręcznie obok zapytań SQL w ProjectSnapshotReader, ProjectWriter (+ .Ladder), ProjectSigner
    // i ProjectVerifier. Zmiana zapytań w tych klasach wymaga aktualizacji tej listy; bramka chroni przed zapisem do
    // modelu o starszym schemacie (np. rodzina legacy bez widoków i bez części tabel).
    private static readonly Requirement[] Required =
    [
        Need("LdrFunctions", "FuncID", "FuncName", "FunctionType", "MdlID", "TreeID", "VscrlPos", "Protected", "Guid", "DataGuid"),
        Need("LdrOperands", "OprndType", "OprndAddress", "OprndDescription", "OprndPowerUp", "NetworkID", "AddressingType", "OprndEnablePowerUp", "ReferenceCount", "FormatView", "ResetTimerOnPowerUp", "TimerType"),
        Need(
            "HMI_Elements",
            "ID", "DisplayID", "GUID", "GroupID", "Type", "Xs", "Ys", "Dx", "Dy", "ColorBack", "ColorFore", "ColorHatch", "Flat3D", "PenStyle", "PenWidth",
            "HatchStyle", "ImageCRC", "FontNumber", "DescriptionFontNumber", "Text", "Alignment", "Binary", "TouchOprndAddr", "VarType", "VarKeyPadEntry",
            "VarOprndType", "VarOprndAddr", "GlobalVarID", "DefaultDisplay", "DownLoadDirtyBit", "EnabledOpAddr", "VisibleOpAddr", "HighlightOpAddr",
            "KeypadSuccessOpAddr", "TabIndex", "ColorBackTouch", "ColorForeTouch", "OrderIndex", "StorageText", "StorageLibNum", "StrStorageOprndType",
            "StrStorageOprndAddr", "StrStorageFont"),
        Need(
            "Pages",
            "Id", "Description", "GUID", "ModuleID", "DownLoadDirtyBit", "ConstrID", "FuncID", "DestrID", "Lock", "ColorBack", "PaletteID",
            "ColorDisabledGradient", "ColorDisabledText", "ColorFocusGradient", "ColorFocusText", "ColorMarkingGradient", "ColorMarkingText",
            "IsDisplayedOpType", "IsDisplayedOpAddress"),
        Need("Trends", "TrendID", "Name", "HistoryPoints", "SamplingInterval", "EraseHistoryOpAddress", "DescriptionOperandType", "DescriptionOperandAddress"),
        Need("Curves", "CurveID", "CurveLinkOpAddess", "MinValue", "MaxValue", "Name", "DefaultColor", "DecimalBefore", "StorageOprndType", "StorageOprndAddress", "StorageText", "StorageFont", "MinOprndType", "MaxOprndType"),
        Need("LdrElmsOprs", "ElmntID", "Elmnt_Oprnd_Type", "Elmnt_Oprnd_Adrs", "Elmnt_Oprnd_NetworkId", "OprndInIdx", "OprndOutIdx"),
        Need("ProjectTable", "ID", "StringField", "LongField"),
        Need(
            "LdrStrips",
            "StripID", "FuncID", "SeqNum", "StrpType", "ShowNum", "Height", "IsLoaded", "IsSelected", "IsCompilable", "IsReturnStrip", "CompileDirtyBit",
            "ShowPowerFlow", "LblName", "LbComment", "StrpNote", "Comment", "TokensInfo", "StlViewInfo", "ProblemsInfo", "ProblemsType", "JunctionsInfo",
            "JumpsInfo", "RiseFallInfo", "TokensAmount", "LdrBitsCount", "IsCollapsed", "OrgHeight", "RiseFallElementInfo", "ColorStrip"),
        Need("LdrElements", "ElmntID", "StripID", "ElmntType", "Xs", "Ys", "Dx", "Dy", "LineFlowDirection", "NumberOfInputs", "NumberOfOutputs", "MoreParamsStr", "MoreParamsLng", "MoreParamsBin", "IsMissing"),
        Need("RiseFallTbl", "RiseFallID", "ElementID", "StripID", "Check", "Index"),
        Need("DownloadDLUs", "Guid", "TopicType", "DLU_Data", "DLU_Type", "DownloadAddress", "DataLength", "DataChecksum", "CRC", "TemplateGuid", "InUse", "IsCompiled", "NeedToDownload"),
        Need("HMI_Operands", "ElementID", "OprndType", "OprndAddr", "OprndNetID", "OprndPurpose"),
        Need("HMIJumps", "PageNum", "JumpType", "JumpOpType", "JumpOpAddress", "JumpOpNetID", "DispOpType", "DispOpAddress", "DispOpNetID"),
        Need("LdrModules", "MdlID"),
    ];

    // [ARCHITEKTURA I ADR]
    // Listy rodzin odpowiadają zapisowi sterowanemu profilem w ProjectWriter: rodzina Compact (V130) nie ma 9 kolumn HMI i stron
    // (ColorBackTouch, ColorForeTouch, StorageText, StorageLibNum, StrStorageOprndType, StrStorageOprndAddr, StrStorageFont,
    // ColorMarkingGradient, ColorMarkingText), a rodzina Legacy (wersja 28) nie ma rejestru DLU, GUID-ów, zboczy, trendów
    // i większości kolumn ekranów; ekrany i trendy w obu rodzinach blokuje planer kodem PRJ042.
    private static readonly HashSet<string> CompactMissingColumns = new(StringComparer.OrdinalIgnoreCase)
    {
        "HMI_Elements.ColorBackTouch",
        "HMI_Elements.ColorForeTouch",
        "HMI_Elements.StorageText",
        "HMI_Elements.StorageLibNum",
        "HMI_Elements.StrStorageOprndType",
        "HMI_Elements.StrStorageOprndAddr",
        "HMI_Elements.StrStorageFont",
        "Pages.ColorMarkingGradient",
        "Pages.ColorMarkingText",
    };

    private static readonly Requirement[] RequiredCompact =
        [.. Required.Select(r => new Requirement(r.Table, [.. r.Columns.Where(c => !CompactMissingColumns.Contains(r.Table + "." + c))]))];

    private static readonly Requirement[] RequiredLegacy =
    [
        Need("LdrFunctions", "FuncID", "FuncName", "FunctionType", "MdlID", "TreeID", "VscrlPos", "Protected"),
        SameAsCurrent("LdrOperands"),
        SameAsCurrent("LdrElmsOprs"),
        SameAsCurrent("ProjectTable"),
        SameAsCurrent("LdrElements"),
        SameAsCurrent("HMI_Operands"),
        SameAsCurrent("HMIJumps"),
        SameAsCurrent("LdrModules"),
        new Requirement("LdrStrips", [.. SameAsCurrent("LdrStrips").Columns.Where(c => !string.Equals(c, "RiseFallElementInfo", StringComparison.OrdinalIgnoreCase))]),
        Need("Pages", "Id", "Description", "FuncID", "ModuleID", "Lock"),
        Need(
            "HMI_Elements",
            "ID", "DisplayID", "GroupID", "Type", "Xs", "Ys", "Dx", "Dy", "ColorBack", "ColorFore", "ColorHatch", "PenStyle", "PenWidth",
            "HatchStyle", "FontNumber", "Text", "Binary", "TouchOprndAddr", "VarType", "VarKeyPadEntry", "VarOprndType", "VarOprndAddr",
            "GlobalVarID", "DefaultDisplay"),
    ];

    private static Requirement SameAsCurrent(string table) => Required.First(r => string.Equals(r.Table, table, StringComparison.OrdinalIgnoreCase));

    // [ARCHITEKTURA I ADR]
    // Tabele sprzętu są wymagane tylko przez sekcję hardware manifestu (ProjectPlanner.Hardware, ProjectWriter.Hardware), więc
    // mają osobną listę i bramkę (FindMissingHardware): dodanie ich do Required zablokowałoby PRJ036 każdy manifest bez sekcji hardware
    // dla schematów, które tych tabel nie mają. Lista musi odpowiadać zapytaniom ProjectSnapshotReader i ProjectWriter.Hardware.
    private static readonly Requirement[] RequiredHardware =
    [
        Need("HW_Elements", "ElementID", "GeneralType", "ElementModel", "RailIndex", "ElementPosition", "InputsPNPStatus", "OutputsPNPstatus", "BinaryData", "VAC_Value", "NumZeroCrossOutputs", "ZeroCrossElementType", "ExtenConfig"),
        Need("HW_Elements_Operands", "ElementID", "IOID", "IOGeneralType", "IOType", "IOgeneralIndex", "OperandIndex", "HW_Elmnt_Oprnd_Type", "HW_Elmnt_Oprnd_Adrs", "HW_Elmnt_Oprnd_NetworkId", "FilterType", "Units"),
    ];

    private static Requirement Need(string table, params string[] columns) => new(table, columns);

    /// <summary>Jak <see cref="FindMissing(ProjectSchemaProfile)"/>, dla tabel sprzętu (<c>HW_Elements</c>, <c>HW_Elements_Operands</c>) potrzebnych sekcji hardware.</summary>
    public static IReadOnlyList<string> FindMissingHardware(ProjectSchemaProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return FindMissing(profile, RequiredHardware);
    }

    /// <summary>Jak <see cref="FindMissingHardware(ProjectSchemaProfile)"/>, dla schematu paczki modelu.</summary>
    public static IReadOnlyList<string> FindMissingHardware(ModelPackSchema schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        return FindMissing(ProjectSchemaProfile.FromModelPack(schema, databaseVersion: null), RequiredHardware);
    }

    /// <summary>Wymagane pary „Tabela.Kolumna” (kolejność listy wymagań).</summary>
    public static IEnumerable<string> All() =>
        Required.SelectMany(r => r.Columns.Select(c => r.Table + "." + c));

    /// <summary>
    /// Zwraca listę brakujących pozycji w postaci „Tabela” (cała tabela nieobecna) albo „Tabela.Kolumna”;
    /// puste = schemat spełnia wymagania zapisu. Nazwy porównywane bez rozróżniania wielkości liter.
    /// </summary>
    public static IReadOnlyList<string> FindMissing(ModelPackSchema schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        return FindMissing(ProjectSchemaProfile.FromModelPack(schema, databaseVersion: null));
    }

    /// <summary>
    /// Jak <see cref="FindMissing(ModelPackSchema)"/>, z listą wymagań rodziny schematu wynikającej z wersji bazy paczki
    /// (<paramref name="databaseVersion"/> null albo nieznana = pełna lista).
    /// </summary>
    public static IReadOnlyList<string> FindMissing(ModelPackSchema schema, int? databaseVersion)
    {
        ArgumentNullException.ThrowIfNull(schema);
        return FindMissing(ProjectSchemaProfile.FromModelPack(schema, databaseVersion));
    }

    /// <summary>Jak <see cref="FindMissing(ModelPackSchema)"/>, dla schematu odczytanego z bazy projektu (<c>--base</c>, <c>--template</c>).</summary>
    public static IReadOnlyList<string> FindMissing(ProjectSchemaProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var requirements = profile.Family switch
        {
            ProjectSchemaFamily.Compact => RequiredCompact,
            ProjectSchemaFamily.Legacy => RequiredLegacy,
            _ => Required,
        };
        return FindMissing(profile, requirements);
    }

    private static List<string> FindMissing(ProjectSchemaProfile profile, Requirement[] requirements)
    {
        var missing = new List<string>();
        foreach (var requirement in requirements)
        {
            if (!profile.HasTable(requirement.Table))
            {
                missing.Add(requirement.Table);
                continue;
            }

            missing.AddRange(requirement.Columns.Where(c => !profile.HasColumn(requirement.Table, c)).Select(c => requirement.Table + "." + c));
        }

        return missing;
    }

    /// <summary>
    /// Raport weryfikacji pustego projektu z paczki modelu (<c>project --new</c> bez manifestu). Gdy weryfikator nie mógł
    /// odczytać bazy (PRJ102), a schemat modelu nie spełnia wymagań (<paramref name="missing"/> niepuste), zwraca raport
    /// z jednym ostrzeżeniem PRJ037 zamiast błędu; w każdym innym przypadku zwraca raport bez zmian.
    /// </summary>
    public static VerificationReport AdaptEmptyProjectReport(VerificationReport report, IReadOnlyList<string> missing, string modelId)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(missing);

        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // Zapytania weryfikatora PRJ1xx odpowiadają schematowi rodzin A/B; w starszych schematach (rodzina legacy) brakuje
        // kolumn, więc Jet zgłasza „brak wartości parametru” i weryfikator kończy się PRJ102. Pusty projekt jest wtedy
        // wierną kopią paczki, której zgodność z plikiem źródłowym sprawdził model import (self-check), więc błąd zamieniamy
        // na ostrzeżenie o braku weryfikacji. Inne błędy (w tym PRJ102 przy pełnym schemacie) zostają bez zmian.
        if (missing.Count == 0 || !report.Has(ProjectIssueCodes.VerifyNoDatabase) || report.ErrorCount != 1)
        {
            return report;
        }

        var adapted = new VerificationReport(report.Target);
        adapted.Warning(
            ProjectIssueCodes.VerificationUnavailable,
            $"Weryfikacja PRJ1xx nie obsługuje schematu modelu '{modelId}' (brakuje {missing.Count} pozycji, np. {missing[0]}); " +
            "pusty projekt odpowiada paczce modelu sprawdzonej przy imporcie. Potwierdź otwarciem i Build All w VisiLogic.");
        return adapted;
    }
}
