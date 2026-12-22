using System.ComponentModel;
using System.Globalization;
using System.Text.Json.Serialization;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.DataTables;
using VisiLogicGenerators.Core.Hardware;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Operands;
using VisiLogicGenerators.Core.Resources;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>Operand added to the project or completed with a description and initial value.</summary>
[Description("Project operand: address, description and optional initial (power-up) value.")]
public sealed class ProjectOperandDefinition
{
    [Description("Operand address: type MB, MI, ML, MF, MDW, SB, SI, SL, SDW, I, O, T or C and a number 0..8191, e.g. 'MB 100'.")]
    public string? Address { get; set; }

    [Description("Operand description, max. 50 characters. An existing operand gets the new description.")]
    public string? Description { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Initial (power-up) value: a number; for a bit 0, 1 or 2 (MB SET). Without the field the power-up value is not changed.")]
    public string? PowerUp { get; set; }
}

/// <summary>New subroutine: a JSON file or an inline definition (exactly one of the fields).</summary>
[Description("New subroutine: exactly one of the fields file (path relative to the manifest directory) or definition (like the input file of the subroutine command).")]
public sealed class ProjectSubroutineEntry
{
    [Description("Path of the JSON file with the subroutine definition, relative to the manifest directory (..\\ allowed) or a local absolute path with a drive letter; network paths (\\\\host\\share, //host) and device paths (\\\\?\\, \\\\.\\, CON, NUL, COM1...) are rejected.")]
    public string? File { get; set; }

    [Description("Subroutine definition embedded in the manifest.")]
    public SubroutineDefinition? Definition { get; set; }
}

/// <summary>Rungs appended at the end of an existing or new subroutine (before the Return Strip).</summary>
[Description("Rungs appended before the Return Strip of an existing subroutine or of a subroutine from the subroutines section.")]
public sealed class ProjectAppendEntry
{
    [Description("Name of the target subroutine (existing in the project or new from the subroutines section).")]
    public string? Subroutine { get; set; }

    [Description("Descriptions of the operands used in the appended rungs (optional).")]
    public List<SubroutineOperandDefinition>? Operands { get; set; }

    [Description("Non-empty list of rungs to append.")]
    public List<RungDefinition>? Rungs { get; set; }
}

/// <summary>HMI screens added to the project: a JSON file or an inline definition.</summary>
[Description("HMI screens: new screens (at most one of the fields file, a path relative to the manifest directory, or definition, like the input file of the display command) and/or operations (edit of existing screens). At least one of the fields file, definition, operations is required.")]
public sealed class ProjectDisplaysEntry
{
    [Description("Operations on existing HMI screens: relabel, rebind, move, resize, style, remove, clone, rename-display. They run in one transaction with the rest of the manifest; elements and screens are addressed by the ID from inspect --section displays --display and confirmed with the expect field.")]
    public List<HmiOperationDefinition>? Operations { get; set; }

    [Description("Path of the JSON file with the screens, relative to the manifest directory (..\\ allowed) or a local absolute path with a drive letter; network paths (\\\\host\\share, //host) and device paths (\\\\?\\, \\\\.\\, CON, NUL, COM1...) are rejected.")]
    public string? File { get; set; }

    [Description("Screen definition embedded in the manifest.")]
    public HmiDisplayDefinition? Definition { get; set; }
}

/// <summary>Data Tables added to the project: a JSON file or an inline definition.</summary>
[Description("Data Tables: exactly one of the fields file (path relative to the manifest directory) or definition (like the input file of the datatable command). The tables are written into the .vlp project; existing tables are kept.")]
public sealed class ProjectDataTablesEntry
{
    [Description("Path of the JSON file with the tables, relative to the manifest directory (..\\ allowed) or a local absolute path with a drive letter; network paths (\\\\host\\share, //host) and device paths (\\\\?\\, \\\\.\\, CON, NUL, COM1...) are rejected.")]
    public string? File { get; set; }

    [Description("Table definition embedded in the manifest.")]
    public DataTableDefinition? Definition { get; set; }
}

/// <summary>Trend curve.</summary>
[Description("Trend curve: name, MI operand, value range and color.")]
public sealed class ProjectCurveDefinition
{
    [Description("Curve name, max. 50 characters.")]
    public string? Name { get; set; }

    [Description("MI operand plotted by the curve, e.g. 'MI 10'.")]
    public string? Operand { get; set; }

    [Description("Lower limit of the value axis (integer, default 0).")]
    public int? Min { get; set; }

    [Description("Upper limit of the value axis (integer, default 1000); must be greater than min.")]
    public int? Max { get; set; }

    [Description("Color index from the VisiLogic palette 0..255 (default: curve number minus 1).")]
    public int? Color { get; set; }
}

/// <summary>Trend (value recorder) with 1..8 curves.</summary>
[Description("Trend: name, sampling interval, number of history points, MB bit that erases the history, and curves.")]
public sealed class ProjectTrendDefinition
{
    [Description("Trend name (unique, max. 50 characters); the 'trend' field of a screen element refers to it.")]
    public string? Name { get; set; }

    [Description("Sampling interval in units of 0.1 s, 1..36000.")]
    public int? SamplingInterval { get; set; }

    [Description("Number of history points per curve, minimum 50.")]
    public int? HistoryPoints { get; set; }

    [Description("MB bit that erases the trend history (VisiLogic column Trends.EraseHistoryOpAddress), e.g. 'MB 120'. Replaces the deprecated field 'run'.")]
    public string? EraseHistory { get; set; }

    [Description("Deprecated alias of the field eraseHistory (MB bit that erases the history); use eraseHistory.")]
    public string? Run { get; set; }

    [Description("Optional MI operand of the trend description (Trends.DescriptionOperandType/Address), e.g. 'MI 112'; omitted = 0/0 as before.")]
    public string? DescriptionOperand { get; set; }

    [Description("From 1 to 8 curves.")]
    public List<ProjectCurveDefinition>? Curves { get; set; }
}

/// <summary>Expansion module on the EX-A2X rail: add or replace (<c>model</c>) or remove (<c>remove</c>).</summary>
[Description("Expansion module in rail position 1..8: exactly one of the fields model (adds or replaces a module) or remove (removes the module).")]
public sealed class ProjectHardwareModuleDefinition
{
    [Description("Position of the module on the expansion rail, 1..8; unique in the manifest.")]
    public int? Position { get; set; }

    [Description("Module model from the hardware catalog (vlgen hardware list --type module), e.g. 'IO-DI8-TO8'; compatible with the project unit.")]
    public string? Model { get; set; }

    [Description("true removes the module from the position (together with its Memory Linked assignments); excludes the field model.")]
    public bool? Remove { get; set; }
}

/// <summary>Assignment of operands to a Memory Linked IO channel (e.g. analog input, HSC counter).</summary>
[Description("Memory Linked IO assignment: channel (position and IOGeneralIndex from the element ini), mode, operands, filter and units; or remove that deletes the channel assignment.")]
public sealed class ProjectHardwareMemoryLinkedDefinition
{
    [Description("Element: 0 = I/O configuration (HW_Elements type 2), 1..8 = expansion module in the rail position (state after the changes from the modules section).")]
    public int? Position { get; set; }

    [Description("Channel number IOGeneralIndex from the element ini file (vlgen hardware show <model>).")]
    public int? IoGeneralIndex { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Channel mode: numeric code (IOType) or a name known to vlgen, e.g. '4-20mA'; must be one of the channel options. Required without remove.")]
    public string? Mode { get; set; }

    [Description("Operand addresses, e.g. ['MI 10']; the count equals the number of operands of the channel, the type matches the slot. Required without remove.")]
    public List<string>? Operands { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Analog input filter: 0..3 or 'medium'; only for analog channels that require a filter.")]
    public string? Filter { get; set; }

    [Description("Units (integer >= 0); only for channels that require units.")]
    public int? Units { get; set; }

    [Description("true removes the channel assignment; excludes the fields mode, operands, filter and units.")]
    public bool? Remove { get; set; }
}

/// <summary>Hardware section of the manifest: I/O configuration, expansion modules and Memory Linked IO assignments.</summary>
[Description("Project hardware: I/O configuration of the unit (ioConfiguration), expansion modules (modules) and Memory Linked IO assignments (memoryLinked). Order of changes: I/O configuration, modules, assignments.")]
public sealed class ProjectHardwareDefinition
{
    [Description("I/O configuration model from the hardware catalog (vlgen hardware list --type io), e.g. 'V350-35-RA22'; compatible with the project unit. A project without a snap-in (e.g. V-570 with '--new V-570 --io V200-18-E3B') gets the configuration added; error PRJ069 applies only to a missing unit.")]
    public string? IoConfiguration { get; set; }

    [Description("Expansion modules: adding, replacing and removing in positions 1..8.")]
    public List<ProjectHardwareModuleDefinition>? Modules { get; set; }

    [Description("Operand assignments to the Memory Linked IO channels of the I/O configuration (position 0) and the modules (position 1..8).")]
    public List<ProjectHardwareMemoryLinkedDefinition>? MemoryLinked { get; set; }
}

/// <summary>Validated module: a null <see cref="Model"/> means removal.</summary>
public sealed record ResolvedHardwareModule(int Position, string? Model);

/// <summary>Validated operand of a Memory Linked IO assignment.</summary>
public sealed record ResolvedHardwareOperand(int TypeCode, string TypeName, int Address);

/// <summary>
/// Validated Memory Linked IO assignment; <see cref="Remove"/> true means removal of the assignment (the other fields are empty).
/// <see cref="Mode"/> is the text from the manifest (numeric code or name) resolved by the planner against the channel.
/// </summary>
public sealed record ResolvedHardwareMemoryLinked(
    int Position,
    int IoGeneralIndex,
    bool Remove,
    string? Mode,
    IReadOnlyList<ResolvedHardwareOperand> Operands,
    int? Filter,
    int? Units);

/// <summary>Validated hardware section; the planner checks positions and compatibility with the catalog.</summary>
public sealed record ResolvedHardware(
    string? IoConfiguration,
    IReadOnlyList<ResolvedHardwareModule> Modules,
    IReadOnlyList<ResolvedHardwareMemoryLinked> MemoryLinked);

/// <summary>Validated trend curve.</summary>
public sealed record ResolvedCurve(string Name, int OperandAddress, int Min, int Max, int Color);

/// <summary>Validated trend.</summary>
/// <remarks><see cref="UsesLegacyRunKey"/> is true when the erase bit was given with the deprecated field 'run'; <see cref="DescriptionAddress"/> is the optional description MI.</remarks>
public sealed record ResolvedTrend(
    string Name,
    int SamplingInterval,
    int HistoryPoints,
    int EraseHistoryAddress,
    IReadOnlyList<ResolvedCurve> Curves,
    int? DescriptionAddress = null,
    bool UsesLegacyRunKey = false);

/// <summary>Validated manifest operand (a null <see cref="PowerUp"/> = power-up unchanged).</summary>
public sealed record ResolvedOperand(int TypeCode, int Address, string TypeName, string Description, decimal? PowerUp);

/// <summary>Rungs appended to the subroutine <see cref="Subroutine"/> (existing or new name).</summary>
public sealed record ResolvedAppend(string Subroutine, VlxSubroutineSpec Spec);

/// <summary>Screens from the manifest; <see cref="TrendNames"/> has as many lists as there are screens, each with as many entries as the screen has elements.</summary>
/// <remarks>
/// A manifest with edit operations only has empty <see cref="Specs"/> and <see cref="TrendNames"/>.
/// <see cref="Definition"/> is kept so that <see cref="ProjectDisplayTargeting"/> can resolve it again for a monochrome
/// panel; <see cref="Deferred"/> holds the color-panel errors until the schema family of the project is known.
/// </remarks>
public sealed record ResolvedDisplays(
    IReadOnlyList<HmiDisplaySpec> Specs,
    IReadOnlyList<IReadOnlyList<string?>> TrendNames,
    HmiScreen Screen,
    bool ScreenDeclared,
    IReadOnlyList<ResolvedHmiOperation>? Operations = null,
    HmiDisplayDefinition? Definition = null,
    DefinitionException? Deferred = null,
    HmiFlavor Flavor = HmiFlavor.Color);

/// <summary>Validated manifest, ready for <see cref="ProjectPlanner"/>.</summary>
public sealed record ResolvedProjectManifest(
    IReadOnlyList<ResolvedOperand> Operands,
    IReadOnlyList<VlxSubroutineSpec> Subroutines,
    IReadOnlyList<ResolvedAppend> Append,
    ResolvedDisplays? Displays,
    IReadOnlyList<ResolvedTrend> Trends,
    IReadOnlyList<DataTableSpec> DataTables,
    int TrendHistoryLimit,
    IReadOnlyList<ResolvedLadderEntry> Ladder,
    ResolvedHardware? Hardware = null)
{
    /// <summary>Manifest without any changes; starting point for a manifest built from command line options (e.g. <c>--io</c>).</summary>
    public static ResolvedProjectManifest Empty { get; } = new([], [], [], null, [], [], ProjectManifest.DefaultTrendHistoryLimit, []);

    // [INTENT AND RATIONALE]
    // The --io option adds the I/O configuration to the manifest as if it stood in the hardware.ioConfiguration section: without the section
    // a section with the configuration only is created, a section without ioConfiguration is completed, and the same value (case-insensitive)
    // changes nothing.
    // [ERROR HANDLING AND EDGE CASES]
    // A value different from the manifest is a contradiction that must not be resolved silently: it throws InvalidOperationException,
    // and the command turns it into a usage error.
    /// <summary>Returns the manifest with the I/O configuration <paramref name="ioConfiguration"/> in the hardware section.</summary>
    public ResolvedProjectManifest WithIoConfiguration(string ioConfiguration)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ioConfiguration);
        var model = ioConfiguration.Trim();
        if (Hardware is null)
        {
            return this with { Hardware = new ResolvedHardware(model, [], []) };
        }

        if (Hardware.IoConfiguration is null)
        {
            return this with { Hardware = Hardware with { IoConfiguration = model } };
        }

        if (string.Equals(Hardware.IoConfiguration, model, StringComparison.OrdinalIgnoreCase))
        {
            return this;
        }

        throw new InvalidOperationException(
            Msg.Format(ManifestText.IoOptionConflict, model, Hardware.IoConfiguration));
    }
}

/// <summary>Input file of the <c>vlgen project</c> command: changes added to a .vlp project.</summary>
[Description("Manifest of the vlgen project command: operands, new subroutines, appended rungs, ladder edit of existing subroutines, HMI screens, trends, Data Tables and hardware (hardware: I/O configuration, expansion modules, Memory Linked IO). All sections are optional, but the manifest must not be empty. 'file' paths are relative to the manifest directory.")]
public sealed class ProjectManifest
{
    public const int DefaultTrendHistoryLimit = 11520;
    public const int MaxNameLength = 50;
    public const int MaxCurves = 8;
    public const int MaxSamplingInterval = 36000;
    internal const string DisplaysLocation = "displays";
    public const int MinHistoryPoints = 50;

    [Description("Operands to add or complete (description, power-up).")]
    public List<ProjectOperandDefinition>? Operands { get; set; }

    [Description("New LAD subroutines.")]
    public List<ProjectSubroutineEntry>? Subroutines { get; set; }

    [Description("Rungs appended to existing or new subroutines.")]
    public List<ProjectAppendEntry>? Append { get; set; }

    [Description("Ladder edit of existing subroutines: deleting, moving, inserting and replacing rungs, comments, operand replacement and editing of single elements. Rungs are addressed by number and guard comment.")]
    public List<ProjectLadderEntry>? Ladder { get; set; }

    [Description("HMI screens added to the project.")]
    public ProjectDisplaysEntry? Displays { get; set; }

    [Description("Trends added to the project.")]
    public List<ProjectTrendDefinition>? Trends { get; set; }

    [Description("Data Tables written into the .vlp project.")]
    public ProjectDataTablesEntry? DataTables { get; set; }

    [Description("Hardware: change of the I/O configuration, EX-A2X expansion modules and Memory Linked IO assignments (tables HW_Elements, HW_Elements_Operands). Requires the hardware catalog (templates\\hwcfg).")]
    public ProjectHardwareDefinition? Hardware { get; set; }

    [Description("Limit of the sum 'history points x number of curves' of all project trends; default 11520 (V350).")]
    public int? TrendHistoryLimit { get; set; }

    public static ProjectManifest Load(string path) => DefinitionJson.Load<ProjectManifest>(path);

    public static ProjectManifest Parse(string json) => DefinitionJson.Parse<ProjectManifest>(json, "manifest");

    /// <summary>Validates the manifest (errors collected with their location) and loads the referenced files relative to <paramref name="baseDirectory"/>.</summary>
    /// <remarks>
    /// With <paramref name="deferDisplayErrors"/> the screen definition errors are not thrown but stored in
    /// <see cref="ResolvedDisplays.Deferred"/>; the caller must then pass the result to <see cref="ProjectDisplayTargeting.Apply"/>.
    /// </remarks>
    public ResolvedProjectManifest Resolve(string baseDirectory, string source = "manifest", bool deferDisplayErrors = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);
        var errors = new DefinitionErrors();

        var operands = ResolveOperands(errors);
        var subroutines = ResolveSubroutines(baseDirectory, errors);
        var append = ResolveAppend(errors);
        var ladder = LadderManifestResolver.Resolve(Ladder, errors);
        var displays = ResolveDisplays(baseDirectory, errors, deferDisplayErrors);
        var trends = ResolveTrends(errors);
        var dataTables = ResolveDataTables(baseDirectory, errors);
        var hardware = ResolveHardware(errors);

        var limit = TrendHistoryLimit ?? DefaultTrendHistoryLimit;
        if (limit < 1)
        {
            errors.Add("trendHistoryLimit", ManifestText.HistoryLimitNotPositive);
        }

        if (operands.Count == 0 && subroutines.Count == 0 && append.Count == 0 && ladder.Count == 0 && displays is null && trends.Count == 0 && dataTables.Count == 0 && hardware is null)
        {
            errors.Add("manifest", ManifestText.ManifestEmpty);
        }

        // [ERROR HANDLING AND EDGE CASES]
        // Deferred screen errors are thrown here only together with other errors, so that all remarks arrive at once.
        if (errors.Count > 0 && displays?.Deferred is { } deferred)
        {
            Merge(errors, DisplaysLocation, deferred);
        }

        errors.ThrowIfAny(source);
        return new ResolvedProjectManifest(operands, subroutines, append, displays, trends, dataTables, limit, ladder, hardware);
    }

    // [WARNINGS AND CONSEQUENCES]
    // Network and device paths are rejected before the file is opened (also with --dry-run); the caller catches the DefinitionException
    // with the location "file" and moves it through Merge to the common list with the section prefix.
    private static string FullPath(string baseDirectory, string file) =>
        InputFilePaths.ResolveRelative(baseDirectory, file, "file");

    // [ERROR HANDLING AND EDGE CASES]
    // Errors of nested definitions (subroutine, screens, tables) are moved to the common list with the section prefix,
    // so that the agent gets all remarks at once.
    private static void Merge(DefinitionErrors errors, string prefix, DefinitionException exception)
    {
        foreach (var issue in exception.Issues)
        {
            errors.Add(string.IsNullOrEmpty(issue.Location) ? prefix : $"{prefix}, {issue.Location}", issue.Message);
        }
    }

    private static bool ExactlyOne(string? file, object? definition, string location, DefinitionErrors errors)
    {
        var hasFile = !string.IsNullOrWhiteSpace(file);
        if (hasFile == (definition is not null))
        {
            errors.Add(location, ManifestText.ExactlyOneFileOrDefinition);
            return false;
        }

        return true;
    }

    private List<ResolvedOperand> ResolveOperands(DefinitionErrors errors)
    {
        var result = new List<ResolvedOperand>();
        for (var i = 0; i < (Operands?.Count ?? 0); i++)
        {
            var location = Msg.Format(ManifestText.EntryLocation, "operands", i + 1);
            var entry = Operands![i];
            if (entry is null)
            {
                errors.Add(location, CoreText.Operands_EntryEmpty);
                continue;
            }

            if (!OperandAddress.TryParse(entry.Address, out var address, out var error))
            {
                errors.Add(location, error);
                continue;
            }

            if (!VlxOperandTypes.TryGetCode(address.Type, out var code))
            {
                errors.Add(location, Msg.Format(ManifestText.UnknownOperandType, address.Type, string.Join(", ", VlxOperandTypes.KnownTypes)));
                continue;
            }

            var description = entry.Description?.Trim() ?? string.Empty;
            if (description.Length > OperandsCsvFormat.MaxDescriptionLength)
            {
                errors.Add(location, Msg.Format(ManifestText.DescriptionTooLong, OperandsCsvFormat.MaxDescriptionLength));
            }

            decimal? powerUp = null;
            if (!string.IsNullOrWhiteSpace(entry.PowerUp))
            {
                if (!decimal.TryParse(entry.PowerUp.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                {
                    errors.Add(location, Msg.Format(ManifestText.PowerUpInvalid, entry.PowerUp));
                }
                else if (VlxOperandTypes.IsBit(address.Type) && value is not (0m or 1m or 2m))
                {
                    errors.Add(location, ManifestText.PowerUpBitValue);
                }
                else
                {
                    powerUp = value;
                }
            }

            result.Add(new ResolvedOperand(code, address.Index, address.Type, description, powerUp));
        }

        return result;
    }

    private List<VlxSubroutineSpec> ResolveSubroutines(string baseDirectory, DefinitionErrors errors)
    {
        var result = new List<VlxSubroutineSpec>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < (Subroutines?.Count ?? 0); i++)
        {
            var location = Msg.Format(ManifestText.EntryLocation, "subroutines", i + 1);
            var entry = Subroutines![i];
            if (entry is null)
            {
                errors.Add(location, CoreText.Operands_EntryEmpty);
                continue;
            }

            if (!ExactlyOne(entry.File, entry.Definition, location, errors))
            {
                continue;
            }

            try
            {
                var definition = entry.Definition ?? SubroutineDefinition.Load(FullPath(baseDirectory, entry.File!));
                var spec = definition.Resolve(location);
                if (!names.Add(spec.Name))
                {
                    errors.Add(location, Msg.Format(ManifestText.SubroutineNameRepeated, spec.Name));
                    continue;
                }

                result.Add(spec);
            }
            catch (DefinitionException ex)
            {
                Merge(errors, location, ex);
            }
        }

        return result;
    }

    private List<ResolvedAppend> ResolveAppend(DefinitionErrors errors)
    {
        var result = new List<ResolvedAppend>();
        for (var i = 0; i < (Append?.Count ?? 0); i++)
        {
            var location = Msg.Format(ManifestText.EntryLocation, "append", i + 1);
            var entry = Append![i];
            if (entry is null)
            {
                errors.Add(location, CoreText.Operands_EntryEmpty);
                continue;
            }

            if (string.IsNullOrWhiteSpace(entry.Subroutine))
            {
                errors.Add(location, ManifestText.AppendTargetMissing);
                continue;
            }

            try
            {
                var definition = new SubroutineDefinition { Name = entry.Subroutine, Operands = entry.Operands, Rungs = entry.Rungs };
                var spec = definition.Resolve(location);
                result.Add(new ResolvedAppend(spec.Name, spec));
            }
            catch (DefinitionException ex)
            {
                Merge(errors, location, ex);
            }
        }

        return result;
    }

    private ResolvedDisplays? ResolveDisplays(string baseDirectory, DefinitionErrors errors, bool deferDisplayErrors)
    {
        if (Displays is null)
        {
            return null;
        }

        const string location = DisplaysLocation;
        var operations = HmiEditManifestResolver.Resolve(Displays.Operations, errors);
        var hasSource = !string.IsNullOrWhiteSpace(Displays.File) || Displays.Definition is not null;
        if (!hasSource)
        {
            // [INTENT AND RATIONALE]
            // A section with edit operations only adds no screens: Specs empty, default resolution (the planner takes it from the panel model).
            if (Displays.Operations is null)
            {
                errors.Add(location, ManifestText.DisplaysSourceRequired);
                return null;
            }

            return new ResolvedDisplays([], [], HmiScreen.Default, false, operations);
        }

        if (!ExactlyOne(Displays.File, Displays.Definition, location, errors))
        {
            return null;
        }

        HmiDisplayDefinition definition;
        try
        {
            definition = Displays.Definition ?? HmiDisplayDefinition.Load(FullPath(baseDirectory, Displays.File!));
        }
        catch (DefinitionException ex)
        {
            Merge(errors, location, ex);
            return null;
        }

        try
        {
            var specs = definition.Resolve(location);

            // [INTENT AND RATIONALE]
            // After a successful Resolve the number and order of elements in the specification match the definition 1:1,
            // so the trend name can be read from the parallel list of definitions.
            var trendNames = definition.Displays!
                .Select(d => (IReadOnlyList<string?>)(d?.Elements ?? []).Select(e => string.IsNullOrWhiteSpace(e?.Trend) ? null : e!.Trend!.Trim()).ToList())
                .ToList();
            return new ResolvedDisplays(specs, trendNames, definition.EffectiveScreen, definition.HasScreen, operations, definition);
        }
        catch (DefinitionException ex) when (deferDisplayErrors)
        {
            // [ARCHITECTURE AND ADR]
            // A definition for a monochrome panel does not pass the color rules; the decision waits for the project.
            return new ResolvedDisplays([], [], definition.EffectiveScreen, definition.HasScreen, operations, definition, ex);
        }
        catch (DefinitionException ex)
        {
            Merge(errors, location, ex);
            return null;
        }
    }

    private List<ResolvedTrend> ResolveTrends(DefinitionErrors errors)
    {
        var result = new List<ResolvedTrend>();
        for (var i = 0; i < (Trends?.Count ?? 0); i++)
        {
            var location = Msg.Format(ManifestText.EntryLocation, "trends", i + 1);
            var entry = Trends![i];
            if (entry is null)
            {
                errors.Add(location, CoreText.Operands_EntryEmpty);
                continue;
            }

            var trend = ResolveTrend(entry, location, errors);
            if (trend is not null)
            {
                result.Add(trend);
            }
        }

        return result;
    }

    private static ResolvedTrend? ResolveTrend(ProjectTrendDefinition entry, string location, DefinitionErrors errors)
    {
        var before = errors.Count;
        var name = entry.Name?.Trim() ?? string.Empty;
        if (name.Length is 0 or > MaxNameLength || name.Any(char.IsControl))
        {
            errors.Add(location, Msg.Format(ManifestText.TrendNameInvalid, MaxNameLength));
        }

        if (entry.SamplingInterval is not (>= 1 and <= MaxSamplingInterval))
        {
            errors.Add(location, Msg.Format(ManifestText.SamplingIntervalRange, MaxSamplingInterval));
        }

        if (entry.HistoryPoints is not >= MinHistoryPoints)
        {
            errors.Add(location, Msg.Format(ManifestText.HistoryPointsMinimum, MinHistoryPoints));
        }

        // [INTENT AND RATIONALE] Exactly one of the fields: 'eraseHistory' or its deprecated alias 'run'.
        var erase = 0;
        var hasErase = entry.EraseHistory is not null;
        var hasRun = entry.Run is not null;
        var usesLegacy = !hasErase && hasRun;
        if (hasErase && hasRun)
        {
            errors.Add(location, ManifestText.EraseHistoryAndRun);
        }
        else if (!hasErase && !hasRun)
        {
            errors.Add(location, ManifestText.EraseHistoryRequired);
        }
        else
        {
            var fieldName = hasErase ? "eraseHistory" : "run";
            if (!OperandAddress.TryParse(hasErase ? entry.EraseHistory : entry.Run, out var eraseAddress, out var eraseError))
            {
                errors.Add(location, Msg.Format(ManifestText.FieldError, fieldName, eraseError));
            }
            else if (eraseAddress.Type != "MB" || eraseAddress.Index > HmiCodes.MaxOperandAddress)
            {
                errors.Add(location, Msg.Format(ManifestText.MustBeMbBit, fieldName));
            }
            else
            {
                erase = eraseAddress.Index;
            }
        }

        int? descriptionAddress = null;
        if (entry.DescriptionOperand is not null)
        {
            if (!OperandAddress.TryParse(entry.DescriptionOperand, out var descAddress, out var descError))
            {
                errors.Add(location, Msg.Format(ManifestText.FieldError, "descriptionOperand", descError));
            }
            else if (descAddress.Type != "MI" || descAddress.Index > HmiCodes.MaxOperandAddress)
            {
                errors.Add(location, Msg.Format(ManifestText.DescriptionOperandNotMi, HmiCodes.MaxOperandAddress));
            }
            else
            {
                descriptionAddress = descAddress.Index;
            }
        }

        var curves = new List<ResolvedCurve>();
        if (entry.Curves is null || entry.Curves.Count is 0 or > MaxCurves)
        {
            errors.Add(location, Msg.Format(ManifestText.TrendCurveCount, MaxCurves));
        }
        else
        {
            for (var c = 0; c < entry.Curves.Count; c++)
            {
                var curve = ResolveCurve(entry.Curves[c], c, Msg.Format(ManifestText.CurveLocation, location, c + 1), errors);
                if (curve is not null)
                {
                    curves.Add(curve);
                }
            }
        }

        return errors.Count > before
            ? null
            : new ResolvedTrend(name, entry.SamplingInterval!.Value, entry.HistoryPoints!.Value, erase, curves, descriptionAddress, usesLegacy);
    }

    private static ResolvedCurve? ResolveCurve(ProjectCurveDefinition? curve, int index, string location, DefinitionErrors errors)
    {
        if (curve is null)
        {
            errors.Add(location, ManifestText.CurveEmpty);
            return null;
        }

        var before = errors.Count;
        var name = curve.Name?.Trim() ?? string.Empty;
        if (name.Length is 0 or > MaxNameLength || name.Any(char.IsControl))
        {
            errors.Add(location, Msg.Format(ManifestText.CurveNameInvalid, MaxNameLength));
        }

        var operand = 0;
        if (!OperandAddress.TryParse(curve.Operand, out var address, out var error))
        {
            errors.Add(location, Msg.Format(ManifestText.FieldError, "operand", error));
        }
        else if (address.Type != "MI" || address.Index > HmiCodes.MaxOperandAddress)
        {
            errors.Add(location, ManifestText.CurveOperandNotMi);
        }
        else
        {
            operand = address.Index;
        }

        var min = curve.Min ?? 0;
        var max = curve.Max ?? 1000;
        if (max <= min)
        {
            errors.Add(location, ManifestText.CurveMaxNotAboveMin);
        }

        var color = curve.Color ?? index;
        if (color is < 0 or > 255)
        {
            errors.Add(location, ManifestText.CurveColorRange);
        }

        return errors.Count > before ? null : new ResolvedCurve(name, operand, min, max, color);
    }

    private List<DataTableSpec> ResolveDataTables(string baseDirectory, DefinitionErrors errors)
    {
        if (DataTables is null)
        {
            return [];
        }

        const string location = "dataTables";
        if (!ExactlyOne(DataTables.File, DataTables.Definition, location, errors))
        {
            return [];
        }

        try
        {
            var definition = DataTables.Definition ?? DataTableDefinition.Load(FullPath(baseDirectory, DataTables.File!));
            return definition.Resolve(location).ToList();
        }
        catch (DefinitionException ex)
        {
            Merge(errors, location, ex);
            return [];
        }
    }

    // [INTENT AND RATIONALE]
    // Resolve checks only the syntax of the hardware section (required fields, addresses, filter codes, model/remove exclusion).
    // The planner evaluates the position range, duplicate module positions and compatibility with the hardware catalog and project state (PRJ060-PRJ065, PRJ070),
    // because they require the catalog and the snapshot.
    // [ERROR HANDLING AND EDGE CASES]
    // A section without any field (null in all three) is treated as absent, so a manifest containing only it is empty.
    private ResolvedHardware? ResolveHardware(DefinitionErrors errors)
    {
        var section = Hardware;
        if (section is null || (section.IoConfiguration is null && section.Modules is null && section.MemoryLinked is null))
        {
            return null;
        }

        string? ioConfiguration = null;
        if (section.IoConfiguration is not null)
        {
            ioConfiguration = section.IoConfiguration.Trim();
            if (ioConfiguration.Length == 0)
            {
                errors.Add("hardware", ManifestText.IoConfigurationEmpty);
                ioConfiguration = null;
            }
        }

        var modules = new List<ResolvedHardwareModule>();
        for (var i = 0; i < (section.Modules?.Count ?? 0); i++)
        {
            var location = Msg.Format(ManifestText.EntryLocation, "hardware.modules", i + 1);
            var entry = section.Modules![i];
            if (entry is null)
            {
                errors.Add(location, CoreText.Operands_EntryEmpty);
                continue;
            }

            var before = errors.Count;
            if (entry.Position is null)
            {
                errors.Add(location, Msg.Format(ManifestText.FieldMissing, "position"));
            }

            var hasModel = !string.IsNullOrWhiteSpace(entry.Model);
            var remove = entry.Remove == true;
            if (hasModel == remove)
            {
                errors.Add(location, ManifestText.ExactlyOneModelOrRemove);
            }

            if (errors.Count == before)
            {
                modules.Add(new ResolvedHardwareModule(entry.Position!.Value, hasModel ? entry.Model!.Trim() : null));
            }
        }

        var linked = new List<ResolvedHardwareMemoryLinked>();
        var channels = new HashSet<(int, int)>();
        for (var i = 0; i < (section.MemoryLinked?.Count ?? 0); i++)
        {
            var location = Msg.Format(ManifestText.EntryLocation, "hardware.memoryLinked", i + 1);
            var entry = section.MemoryLinked![i];
            if (entry is null)
            {
                errors.Add(location, CoreText.Operands_EntryEmpty);
                continue;
            }

            var resolved = ResolveMemoryLinked(entry, location, errors);
            if (resolved is not null && !channels.Add((resolved.Position, resolved.IoGeneralIndex)))
            {
                errors.Add(location, Msg.Format(ManifestText.ChannelRepeated, resolved.Position, resolved.IoGeneralIndex));
            }
            else if (resolved is not null)
            {
                linked.Add(resolved);
            }
        }

        return new ResolvedHardware(ioConfiguration, modules, linked);
    }

    private static ResolvedHardwareMemoryLinked? ResolveMemoryLinked(ProjectHardwareMemoryLinkedDefinition entry, string location, DefinitionErrors errors)
    {
        var before = errors.Count;
        if (entry.Position is null)
        {
            errors.Add(location, Msg.Format(ManifestText.FieldMissing, "position"));
        }

        if (entry.IoGeneralIndex is null)
        {
            errors.Add(location, Msg.Format(ManifestText.FieldMissing, "ioGeneralIndex"));
        }

        if (entry.Remove == true)
        {
            if (!string.IsNullOrWhiteSpace(entry.Mode) || entry.Operands is not null || !string.IsNullOrWhiteSpace(entry.Filter) || entry.Units is not null)
            {
                errors.Add(location, ManifestText.RemoveExcludesFields);
            }

            return errors.Count > before
                ? null
                : new ResolvedHardwareMemoryLinked(entry.Position!.Value, entry.IoGeneralIndex!.Value, true, null, [], null, null);
        }

        if (string.IsNullOrWhiteSpace(entry.Mode))
        {
            errors.Add(location, ManifestText.ModeMissing);
        }

        var operands = new List<ResolvedHardwareOperand>();
        if (entry.Operands is null || entry.Operands.Count == 0)
        {
            errors.Add(location, ManifestText.OperandsListMissing);
        }
        else
        {
            for (var n = 0; n < entry.Operands.Count; n++)
            {
                if (!OperandAddress.TryParse(entry.Operands[n], out var address, out var error))
                {
                    errors.Add(location, $"operands[{n + 1}]: {error}");
                }
                else if (!VlxOperandTypes.TryGetCode(address.Type, out var code))
                {
                    errors.Add(location, $"operands[{n + 1}]: {Msg.Format(ManifestText.UnknownOperandType, address.Type, string.Join(", ", VlxOperandTypes.KnownTypes))}");
                }
                else if (address.Index > HmiCodes.MaxOperandAddress)
                {
                    errors.Add(location, $"operands[{n + 1}]: {Msg.Format(ManifestText.OperandNumberRange, HmiCodes.MaxOperandAddress)}");
                }
                else
                {
                    operands.Add(new ResolvedHardwareOperand(code, address.Type, address.Index));
                }
            }
        }

        int? filter = null;
        if (!string.IsNullOrWhiteSpace(entry.Filter))
        {
            var text = entry.Filter.Trim();
            if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number is >= 0 and <= 3)
            {
                filter = number;
            }
            else if (HardwareOptionCodes.TryParseFilter(text, out var named))
            {
                filter = named;
            }
            else
            {
                errors.Add(location, Msg.Format(ManifestText.FilterInvalid, entry.Filter));
            }
        }

        if (entry.Units is < 0)
        {
            errors.Add(location, ManifestText.UnitsNegative);
        }

        return errors.Count > before
            ? null
            : new ResolvedHardwareMemoryLinked(entry.Position!.Value, entry.IoGeneralIndex!.Value, false, entry.Mode!.Trim(), operands, filter, entry.Units);
    }
}
