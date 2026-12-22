using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;
using VisiLogicGenerators.Core.Verification;

namespace VisiLogicGenerators.Core.Projects.Scaffold;

/// <summary>
/// Tables and columns used by the snapshot reader, the project writer (ladder included), the signer and the verifier.
/// A model pack lacking any of them is not suitable for building a project with a manifest.
/// </summary>
public static class ProjectSchemaRequirements
{
    private sealed record Requirement(string Table, string[] Columns);

    // [ARCHITECTURE AND ADR]
    // The list is maintained by hand alongside the SQL queries in ProjectSnapshotReader, ProjectWriter (+ .Ladder),
    // ProjectSigner and ProjectVerifier. Changing the queries in those classes requires updating this list; the gate protects
    // against writing to a model with an older schema (e.g. the legacy family without views and without some tables).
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

    // [ARCHITECTURE AND ADR]
    // The family lists correspond to the profile-driven writing in ProjectWriter: the Compact family (V130) lacks 9 HMI and page
    // columns (ColorBackTouch, ColorForeTouch, StorageText, StorageLibNum, StrStorageOprndType, StrStorageOprndAddr,
    // StrStorageFont, ColorMarkingGradient, ColorMarkingText), and the Legacy family (version 28) has no DLU registry, GUIDs,
    // edge contacts, trends or most screen columns; the planner blocks screens and trends in both families with code PRJ042.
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

    // [ARCHITECTURE AND ADR]
    // The hardware tables are required only by the manifest's hardware section (ProjectPlanner.Hardware, ProjectWriter.Hardware),
    // so they have a separate list and gate (FindMissingHardware): adding them to Required would block with PRJ036 every manifest
    // without a hardware section for schemas that lack these tables. The list must match the queries of ProjectSnapshotReader
    // and ProjectWriter.Hardware.
    private static readonly Requirement[] RequiredHardware =
    [
        Need("HW_Elements", "ElementID", "GeneralType", "ElementModel", "RailIndex", "ElementPosition", "InputsPNPStatus", "OutputsPNPstatus", "BinaryData", "VAC_Value", "NumZeroCrossOutputs", "ZeroCrossElementType", "ExtenConfig"),
        Need("HW_Elements_Operands", "ElementID", "IOID", "IOGeneralType", "IOType", "IOgeneralIndex", "OperandIndex", "HW_Elmnt_Oprnd_Type", "HW_Elmnt_Oprnd_Adrs", "HW_Elmnt_Oprnd_NetworkId", "FilterType", "Units"),
    ];

    private static Requirement Need(string table, params string[] columns) => new(table, columns);

    /// <summary>Like <see cref="FindMissing(ProjectSchemaProfile)"/>, for the hardware tables (<c>HW_Elements</c>, <c>HW_Elements_Operands</c>) needed by the hardware section.</summary>
    public static IReadOnlyList<string> FindMissingHardware(ProjectSchemaProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return FindMissing(profile, RequiredHardware);
    }

    /// <summary>Like <see cref="FindMissingHardware(ProjectSchemaProfile)"/>, for the schema of a model pack.</summary>
    public static IReadOnlyList<string> FindMissingHardware(ModelPackSchema schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        return FindMissing(ProjectSchemaProfile.FromModelPack(schema, databaseVersion: null), RequiredHardware);
    }

    /// <summary>The required "Table.Column" pairs (in the order of the requirement list).</summary>
    public static IEnumerable<string> All() =>
        Required.SelectMany(r => r.Columns.Select(c => r.Table + "." + c));

    /// <summary>
    /// Returns the list of missing items in the form "Table" (the whole table is absent) or "Table.Column";
    /// empty = the schema meets the write requirements. Names are compared case-insensitively.
    /// </summary>
    public static IReadOnlyList<string> FindMissing(ModelPackSchema schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        return FindMissing(ProjectSchemaProfile.FromModelPack(schema, databaseVersion: null));
    }

    /// <summary>
    /// Like <see cref="FindMissing(ModelPackSchema)"/>, with the requirement list of the schema family that follows from the pack's
    /// database version (<paramref name="databaseVersion"/> null or unknown = the full list).
    /// </summary>
    public static IReadOnlyList<string> FindMissing(ModelPackSchema schema, int? databaseVersion)
    {
        ArgumentNullException.ThrowIfNull(schema);
        return FindMissing(ProjectSchemaProfile.FromModelPack(schema, databaseVersion));
    }

    /// <summary>Like <see cref="FindMissing(ModelPackSchema)"/>, for a schema read from a project database (<c>--base</c>, <c>--template</c>).</summary>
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
    /// The verification report of an empty project from a model pack (<c>project --new</c> without a manifest). When the verifier
    /// could not read the database (PRJ102) and the model schema does not meet the requirements (<paramref name="missing"/> not
    /// empty), returns a report with a single PRJ037 warning instead of the error; in every other case returns the report unchanged.
    /// </summary>
    public static VerificationReport AdaptEmptyProjectReport(VerificationReport report, IReadOnlyList<string> missing, string modelId)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(missing);

        // [ERROR HANDLING AND EDGE CASES]
        // The PRJ1xx verifier queries match the schema of families A/B; older schemas (the legacy family) lack some columns,
        // so Jet reports a missing parameter value and the verifier ends with PRJ102. The empty project is then a faithful
        // copy of the pack, whose conformity with the source file was checked by model import (self-check), so the error is
        // turned into a warning that no verification was done. Other errors (including PRJ102 with a full schema) stay unchanged.
        if (missing.Count == 0 || !report.Has(ProjectIssueCodes.VerifyNoDatabase) || report.ErrorCount != 1)
        {
            return report;
        }

        var adapted = new VerificationReport(report.Target);
        adapted.Warning(
            ProjectIssueCodes.VerificationUnavailable,
            Msg.Format(ProjectText.Scaffold_EmptyProjectNotVerified, modelId, missing.Count, missing[0]));
        return adapted;
    }
}
