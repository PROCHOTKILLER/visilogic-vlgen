using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Projects.Scaffold;
using static VisiLogicGenerators.Tests.ScaffoldTestData;

namespace VisiLogicGenerators.Tests;

public sealed class ProjectSchemaRequirementsTests
{
    [Fact]
    public void FindMissing_FullSchema_ReturnsEmpty()
    {
        Assert.Empty(ProjectSchemaRequirements.FindMissing(FullRequirementsSchema()));
    }

    [Fact]
    public void FindMissing_EmptySchema_ListsEveryRequiredTable()
    {
        var missing = ProjectSchemaRequirements.FindMissing(Schema());

        Assert.Contains("LdrFunctions", missing);
        Assert.Contains("ProjectTable", missing);
        Assert.DoesNotContain(missing, m => m.Contains('.', StringComparison.Ordinal));
    }

    [Fact]
    public void FindMissing_MissingColumn_IsReportedAsTableDotColumn()
    {
        var schema = FullRequirementsSchema();
        var tables = schema.Tables
            .Select(t => t.Name == "LdrFunctions"
                ? t with { Columns = t.Columns.Where(c => c.Name != "VscrlPos").ToList() }
                : t)
            .ToList();

        var missing = ProjectSchemaRequirements.FindMissing(new ModelPackSchema(tables, []));

        Assert.Equal(new[] { "LdrFunctions.VscrlPos" }, missing);
    }

    [Fact]
    public void FindMissing_IgnoresCaseOfNames()
    {
        var schema = FullRequirementsSchema();
        var tables = schema.Tables
            .Select(t => t with { Name = t.Name.ToUpperInvariant(), Columns = t.Columns.Select(c => c with { Name = c.Name.ToLowerInvariant() }).ToList() })
            .ToList();

        Assert.Empty(ProjectSchemaRequirements.FindMissing(new ModelPackSchema(tables, [])));
    }

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Tabele i kolumny rodziny Legacy (DatabaseVersion 28) według zrzutu projektu V280: tylko tabele używane przez zapis manifestu.
    private static readonly (string Table, string[] Columns)[] LegacyDump =
    [
        ("HMI_Elements", ["ID", "DisplayID", "GroupID", "Type", "Xs", "Ys", "Dx", "Dy", "ColorBack", "ColorFore", "ColorHatch", "PenStyle", "PenWidth", "HatchStyle", "FontNumber", "Text", "Binary", "TouchOprndAddr", "VarType", "VarKeyPadEntry", "VarOprndType", "VarOprndAddr", "GlobalVarID", "DefaultDisplay"]),
        ("HMI_Operands", ["ElementID", "OprndType", "OprndAddr", "OprndNetID", "OprndPurpose"]),
        ("HMIJumps", ["PageNum", "JumpType", "JumpOpType", "JumpOpAddress", "JumpOpNetID", "DispOpType", "DispOpAddress", "DispOpNetID"]),
        ("LdrElements", ["ElmntID", "StripID", "ElmntType", "Xs", "Ys", "Dx", "Dy", "LineFlowDirection", "NumberOfInputs", "NumberOfOutputs", "MoreParamsStr", "MoreParamsLng", "MoreParamsBin", "IsMissing"]),
        ("LdrElmsOprs", ["ElmntID", "Elmnt_Oprnd_Type", "Elmnt_Oprnd_Adrs", "Elmnt_Oprnd_NetworkId", "OprndInIdx", "OprndOutIdx"]),
        ("LdrFunctions", ["FuncID", "MdlID", "TreeID", "FuncName", "VscrlPos", "FunctionType", "Protected"]),
        ("LdrModules", ["MdlID", "TreeID", "MdlName", "ActiveFuncID"]),
        ("LdrOperands", ["OprndType", "OprndAddress", "NetworkID", "AddressingType", "OprndDescription", "OprndPowerUp", "OprndEnablePowerUp", "ReferenceCount", "FormatView", "ResetTimerOnPowerUp", "TimerType"]),
        ("LdrStrips", ["StripID", "FuncID", "SeqNum", "StrpType", "ShowNum", "Height", "IsLoaded", "IsSelected", "IsCompilable", "IsReturnStrip", "CompileDirtyBit", "ShowPowerFlow", "LblName", "LbComment", "StrpNote", "Comment", "TokensInfo", "StlViewInfo", "ProblemsInfo", "ProblemsType", "JunctionsInfo", "JumpsInfo", "RiseFallInfo", "TokensAmount", "LdrBitsCount", "IsCollapsed", "OrgHeight", "ColorStrip"]),
        ("Pages", ["Id", "Description", "FuncID", "ModuleID", "Lock"]),
        ("ProjectTable", ["ID", "EnumForUse", "StringField", "LongField", "MemoField", "DescriptionField"]),
    ];

    private static readonly string[] CompactAbsent =
    [
        "HMI_Elements.ColorBackTouch", "HMI_Elements.ColorForeTouch", "HMI_Elements.StorageText", "HMI_Elements.StorageLibNum",
        "HMI_Elements.StrStorageOprndType", "HMI_Elements.StrStorageOprndAddr", "HMI_Elements.StrStorageFont",
        "Pages.ColorMarkingGradient", "Pages.ColorMarkingText",
    ];

    private static ModelPackSchema LegacySchema() => Schema(LegacyDump.Select(t => Table(t.Table, t.Columns)).ToArray());

    [Fact]
    public void FindMissing_LegacyProfileWithDumpColumns_ReturnsEmpty()
    {
        var columns = LegacyDump.SelectMany(t => t.Columns.Select(c => (t.Table, c))).ToList();

        var missing = ProjectSchemaRequirements.FindMissing(ProjectSchemaProfile.Create(28, columns));

        Assert.Empty(missing);
    }

    [Fact]
    public void FindMissing_CompactProfileWithoutNineColumns_ReturnsEmpty()
    {
        var columns = ProjectSchemaRequirements.All()
            .Where(pair => !CompactAbsent.Contains(pair, StringComparer.Ordinal))
            .Select(pair => pair.Split('.', 2))
            .Select(parts => (parts[0], parts[1]))
            .ToList();

        Assert.Empty(ProjectSchemaRequirements.FindMissing(ProjectSchemaProfile.Create(313, columns)));
    }

    [Fact]
    public void FindMissing_CurrentProfileWithoutFunctionGuid_ReportsIt()
    {
        var columns = ProjectSchemaRequirements.All()
            .Where(pair => pair != "LdrFunctions.Guid")
            .Select(pair => pair.Split('.', 2))
            .Select(parts => (parts[0], parts[1]))
            .ToList();

        var missing = ProjectSchemaRequirements.FindMissing(ProjectSchemaProfile.Create(156, columns));

        Assert.Equal(new[] { "LdrFunctions.Guid" }, missing);
    }

    [Fact]
    public void FindMissing_CompactColumnsOnCurrentFamily_AreReported()
    {
        var columns = ProjectSchemaRequirements.All()
            .Where(pair => !CompactAbsent.Contains(pair, StringComparer.Ordinal))
            .Select(pair => pair.Split('.', 2))
            .Select(parts => (parts[0], parts[1]))
            .ToList();

        var missing = ProjectSchemaRequirements.FindMissing(ProjectSchemaProfile.Create(156, columns));

        Assert.Equal(CompactAbsent.Length, missing.Count);
        Assert.Contains("Pages.ColorMarkingText", missing);
    }

    [Fact]
    public void FindMissing_LegacySchemaWithVersion28_IsCompleteWhileWithoutVersionItIsNot()
    {
        var schema = LegacySchema();

        Assert.Empty(ProjectSchemaRequirements.FindMissing(schema, 28));
        var withoutVersion = ProjectSchemaRequirements.FindMissing(schema);
        Assert.Contains("DownloadDLUs", withoutVersion);
        Assert.Contains("LdrFunctions.Guid", withoutVersion);
        Assert.Equal(withoutVersion, ProjectSchemaRequirements.FindMissing(schema, databaseVersion: null));
    }
}
