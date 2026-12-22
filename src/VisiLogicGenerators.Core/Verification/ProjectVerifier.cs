using System.Data.OleDb;
using System.Globalization;
using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.DataTables;
using VisiLogicGenerators.Core.Hardware;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Resources;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Core.Verification;

/// <summary>
/// Project verifier settings; the trend history limit comes from the V350 model by default, and the (optional) hardware catalog
/// enables the PRJ127 and PRJ130 checks and the module compatibility check in PRJ131; without it the verifier reports PRJ132.
/// </summary>
public sealed record ProjectVerifyOptions(int TrendHistoryLimit = ProjectManifest.DefaultTrendHistoryLimit, HardwareCatalog? Hardware = null);

/// <summary>
/// A project function; <see cref="FunctionType"/> per <c>LdrFunctions</c>: 1 = module start (<c>_Start</c>, without a Return Strip),
/// 2 = main routine, 3 = user subroutine.
/// </summary>
public sealed record VerifyFunctionRow(int FuncId, int Guid, int DataGuid, int FunctionType = VerifyFunctionRow.SubroutineType)
{
    public const int ModuleStartType = 1;

    public const int SubroutineType = 3;
}

public sealed record VerifyStripRow(int StripId, int FuncId, int SeqNum, bool IsReturn);

/// <summary>A ladder element; negative <see cref="Xs"/> and <see cref="Ys"/> mean no coordinates (they do not take part in the overlap check); <see cref="Dx"/> and <see cref="Dy"/> are the lengths of lines 100 and 101.</summary>
public sealed record VerifyLdrElementRow(int ElementId, int StripId, int ElementType, int Xs = -1, int Ys = -1, int Dx = 0, int Dy = 0);

public sealed record VerifyBindingRow(int ElementId, int Type, int Address);

public sealed record VerifyPageRow(int Id, int Guid);

public sealed record VerifyHmiElementRow(int Id, int DisplayId, int Guid);

public sealed record VerifyHmiOperandRow(int ElementId, int Type, int Address);

public sealed record VerifyTrendRow(int TrendId, int HistoryPoints, int CurveCount);

/// <summary>
/// The check scope determined by the database schema: the <c>DownloadDLUs</c> register and the GUIDs of functions, screens and HMI elements.
/// Full by default; the legacy family (DatabaseVersion 28) lacks these tables and columns, so the checks that depend on them are skipped.
/// </summary>
public sealed record ProjectVerifyScope(
    bool DluRegistry = true,
    bool FunctionGuids = true,
    bool PageGuids = true,
    bool HmiElementGuids = true,
    string? SchemaDescription = null,
    bool HmiLayout = true,
    bool HmiText = true,
    bool HmiMirror = true,
    int FlatTextMargin = ProjectVerifyScope.ColorTextMargin)
{
    /// <summary>Horizontal margin of flat static text on color panels; monochrome panels need none.</summary>
    public const int ColorTextMargin = 2;

    public static ProjectVerifyScope Full { get; } = new();

    public bool IsLimited => !(DluRegistry && FunctionGuids && PageGuids && HmiElementGuids);

    /// <summary>True when the schema lacks the HMI layout columns (PRJ133-PRJ137); does not affect <see cref="IsLimited"/> but is reported in PRJ126.</summary>
    public bool HasHmiLayoutGap => !(HmiLayout && HmiText && HmiMirror);

    /// <summary>Scope for the schema of a specific project.</summary>
    public static ProjectVerifyScope FromProfile(ProjectSchemaProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return new ProjectVerifyScope(
            profile.HasDluRegistry,
            profile.HasFunctionGuids,
            profile.HasPageGuids,
            profile.HasHmiElementGuids,
            profile.Describe(),
            HmiLayout: LayoutColumns.All(c => profile.HasColumn("HMI_Elements", c)),
            HmiText: TextColumns.All(c => profile.HasColumn("HMI_Elements", c))
                && ((profile.HasColumn("tblFonts", "FontCRC") && profile.HasColumn("tblFonts", "FontHeader"))
                    || (profile.HasColumn("Fonts", "Id") && profile.HasColumn("Fonts", "FontBitmaps"))),
            HmiMirror: profile.HasColumn("HMI_Elements", "TouchOprndAddr")
                && profile.HasColumn("HMI_Elements", "VisibleOpAddr")
                && profile.HasColumn("HMI_Operands", "ElementID")
                && profile.HasColumn("HMI_Operands", "OprndPurpose"),
            FlatTextMargin: profile.Family is ProjectSchemaFamily.Compact or ProjectSchemaFamily.Legacy ? 0 : ColorTextMargin);
    }

    private static readonly string[] LayoutColumns = ["ID", "DisplayID", "Type", "Xs", "Ys", "Dx", "Dy"];

    // [ERROR HANDLING AND EDGE CASES] Flat3D is optional: legacy projects do not have it (read as 0).
    private static readonly string[] TextColumns = ["VarType", "FontNumber", "Binary", "Text"];
}

/// <summary>Content of the project database needed for verification (plain data, no OleDb types).</summary>
public sealed class ProjectVerifySnapshot
{
    public IReadOnlyList<VerifyFunctionRow> Functions { get; init; } = [];

    public IReadOnlyList<VerifyStripRow> Strips { get; init; } = [];

    public IReadOnlyList<VerifyLdrElementRow> Elements { get; init; } = [];

    public IReadOnlyList<VerifyBindingRow> Bindings { get; init; } = [];

    /// <summary>Rung identifiers referenced by the <c>RiseFallTbl</c> rows.</summary>
    public IReadOnlyList<int> RiseFallStripIds { get; init; } = [];

    public IReadOnlySet<(int Type, int Address)> Operands { get; init; } = new HashSet<(int Type, int Address)>();

    public IReadOnlyList<VerifyPageRow> Pages { get; init; } = [];

    public IReadOnlyList<VerifyHmiElementRow> HmiElements { get; init; } = [];

    public IReadOnlyList<VerifyHmiOperandRow> HmiOperands { get; init; } = [];

    /// <summary>DLU rows: Guid and TopicType.</summary>
    public IReadOnlyList<(int Guid, int TopicType)> Dlus { get; init; } = [];

    public IReadOnlyList<VerifyTrendRow> Trends { get; init; } = [];

    /// <summary>True when the database has the hardware tables (<c>HW_Elements</c>, <c>HW_Elements_Operands</c>); without them the PRJ127-PRJ132 checks are skipped.</summary>
    public bool HasHardware { get; init; }

    public IReadOnlyList<VerifyHwElementRow> HwElements { get; init; } = [];

    public IReadOnlyList<VerifyHwOperandRow> HwOperands { get; init; } = [];

    /// <summary>HMI element variables (<c>HMI_Elements.VarOprndType/VarOprndAddr</c>); <c>ElementId</c> is the HMI element identifier.</summary>
    public IReadOnlyList<VerifyHmiOperandRow> HmiElementVariables { get; init; } = [];

    /// <summary>Geometry, text and mirror columns of HMI elements for the PRJ133-PRJ137 checks.</summary>
    public IReadOnlyList<VerifyHmiLayoutRow> HmiLayout { get; init; } = [];

    /// <summary><c>HMI_Operands</c> rows with the operand purpose (touch, visibility) for PRJ136.</summary>
    public IReadOnlyList<VerifyHmiPurposeRow> HmiPurposes { get; init; } = [];

    /// <summary>Project fonts (<c>tblFonts</c>, or <c>Fonts</c> in legacy projects) for PRJ133 and PRJ134.</summary>
    public IReadOnlyList<VerifyFontRow> Fonts { get; init; } = [];

    /// <summary>Data Tables rows of <c>PLC_DB_Blocks</c> for PRJ138; null when the schema has no such table.</summary>
    public PlcDbImage? DataTables { get; init; }

    /// <summary>Why the Data Tables rows could not be read (PRJ138).</summary>
    public string? DataTablesProblem { get; init; }

    /// <summary>State of the ProjectTable 58 signature against the pattern; the signature values themselves are not kept.</summary>
    public ProjectSignatureState Signature { get; init; }

    /// <summary>Checks possible for the database schema; full scope by default.</summary>
    public ProjectVerifyScope Scope { get; init; } = ProjectVerifyScope.Full;
}

/// <summary>Verification of a .vlp project: consistency of functions, rungs, operands, HMI, DLUs, trends and the signature (PRJ1xx codes).</summary>
public static partial class ProjectVerifier
{
    private const int TopicTypePage = 3;
    private const int CallOpcode = (int)VlxOpcode.CallSub;
    private const int MaxListedIds = 5;

    /// <summary>GUID in a schema without a GUID column; the GUID checks are then disabled by <see cref="ProjectVerifyScope"/>.</summary>
    private const int NoGuid = -1;

    private static ReadOnlySpan<byte> ZipSignature => new byte[] { 0x50, 0x4B, 0x03, 0x04 };

    /// <summary>
    /// Opens a .vlp file (working copy of the database, read-only) and verifies its content; with <paramref name="crc"/> (COM, x86)
    /// the signature is checked completely, without it only its conformance to the pattern.
    /// </summary>
    public static VerificationReport VerifyFile(VisiLogicDatabaseOptions database, string vlpPath, ProjectVerifyOptions? options = null, IFunctionTableCrc? crc = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(vlpPath);

        var report = new VerificationReport(vlpPath);
        if (!File.Exists(vlpPath))
        {
            report.Error(ProjectIssueCodes.VerifyNotZip, CoreText.Common_FileNotFound);
            return report;
        }

        var work = HmiVldArchive.CreateWorkDirectory("vlp_verify");
        try
        {
            var header = new byte[4];
            int read;
            using (var stream = new FileStream(vlpPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                read = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
            }

            if (!header.AsSpan(0, read).StartsWith(ZipSignature))
            {
                report.Error(ProjectIssueCodes.VerifyNotZip, CoreText.Verification_NotVlpZip);
                return report;
            }

            ExtractedDatabase extracted;
            try
            {
                extracted = VisiLogicContainer.Extract(vlpPath, work);
            }
            catch (InvalidDataException ex)
            {
                report.Error(ProjectIssueCodes.VerifyNoDatabase, Msg.Format(CoreText.Verification_NoDatabaseInArchive, VisiLogicContainer.ProjectEntryName, ex.Message));
                return report;
            }

            try
            {
                var fields = SignatureFields.Read(database, extracted.DatabasePath);
                long? actualCrc = null;
                string? crcProblem = null;
                if (crc is not null)
                {
                    try
                    {
                        actualCrc = crc.Compute(extracted.DatabasePath, database.EffectivePassword);
                    }
                    catch (Exception ex) when (ex is InvalidDataException or PlatformNotSupportedException)
                    {
                        // [ERROR HANDLING AND EDGE CASES]
                        // A COM failure does not block verification: the signature is then checked only against the pattern, with a warning.
                        crcProblem = ex.Message;
                    }
                }

                var signature = ProjectSignature.Check(fields.Pt121, fields.Pt58, actualCrc);
                var result = Verify(ReadSnapshot(database, extracted.DatabasePath, signature), vlpPath, options);
                if (crcProblem is not null)
                {
                    result.Warning(ProjectIssueCodes.VerifySignatureUnchecked, Msg.Format(CoreText.Verification_CrcNotComputed, crcProblem));
                }

                return result;
            }
            catch (OleDbException ex)
            {
                // [ERROR HANDLING AND EDGE CASES]
                // Failing to read the database after a write means the result cannot be confirmed: that is an error, not a warning.
                report.Error(ProjectIssueCodes.VerifyNoDatabase, Msg.Format(CoreText.Verification_DatabaseReadFailed, ex.Message));
                return report;
            }
        }
        finally
        {
            OleDbConnection.ReleaseObjectPool();
            HmiVldArchive.TryDeleteDirectory(work);
        }
    }

    /// <summary>Pure verification of a snapshot (tested without the Jet provider).</summary>
    public static VerificationReport Verify(ProjectVerifySnapshot snapshot, string target = "vlp", ProjectVerifyOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var settings = options ?? new ProjectVerifyOptions();
        var report = new VerificationReport(target);

        CheckOrphans(snapshot, report);
        CheckSequences(snapshot, report);
        CheckOperands(snapshot, report);
        CheckHmi(snapshot, report);
        CheckDlus(snapshot, report);
        CheckCalls(snapshot, report);
        CheckElementOverlap(snapshot, report);
        CheckJunctions(snapshot, report);
        CheckTrends(snapshot, settings, report);
        CheckHardware(snapshot, settings, report);
        CheckHmiText(snapshot, report);
        CheckHmiOverlap(snapshot, report);
        CheckHmiMirrors(snapshot, report);
        CheckHmiDuplicateTouch(snapshot, report);
        CheckDataTables(snapshot, report);

        CheckSignature(snapshot.Signature, report);
        ReportScope(snapshot.Scope, report);

        if (report.IsValid)
        {
            report.Info(
                ProjectIssueCodes.VerifySummary,
                Msg.Format(CoreText.Verification_ProjectSummary, snapshot.Functions.Count, snapshot.Strips.Count, snapshot.Pages.Count, snapshot.HmiElements.Count, snapshot.Trends.Count));
        }

        return report;
    }

    // [WARNINGS AND CONSEQUENCES]
    // A signature that does not match the pattern or the function table CRC means VisiLogic will refuse to open the project (Error 20101025).
    // Without the VisiLogic COM, an error in the middle part of the signature alone cannot be detected, hence the PRJ123 information.
    private static void CheckSignature(ProjectSignatureState state, VerificationReport report)
    {
        var rejected = CoreText.Verification_VisiLogicRejects;
        switch (state)
        {
            case ProjectSignatureState.Verified:
                break;
            case ProjectSignatureState.Consistent:
                report.Info(ProjectIssueCodes.VerifySignatureUnchecked, CoreText.Verification_SignaturePatternOnly);
                break;
            case ProjectSignatureState.Missing:
                report.Error(ProjectIssueCodes.VerifySignature, Msg.Format(CoreText.Verification_SignatureMissing, rejected));
                break;
            case ProjectSignatureState.BadTimestamp:
                report.Error(ProjectIssueCodes.VerifySignature, Msg.Format(CoreText.Verification_SignatureBadTimestamp, rejected));
                break;
            case ProjectSignatureState.Malformed:
                report.Error(ProjectIssueCodes.VerifySignature, Msg.Format(CoreText.Verification_SignatureMalformed, rejected));
                break;
            case ProjectSignatureState.CrcMismatch:
                report.Error(ProjectIssueCodes.VerifySignature, Msg.Format(CoreText.Verification_SignatureCrcMismatch, rejected));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(state), state, CoreText.Verification_UnknownSignatureState);
        }
    }

    // [INTENT AND RATIONALE]
    // A skipped check must be visible in the report: a "no errors" result on a legacy schema does not mean that DLUs or GUIDs were checked.
    private static void ReportScope(ProjectVerifyScope scope, VerificationReport report)
    {
        if (!scope.IsLimited && !scope.HasHmiLayoutGap)
        {
            return;
        }

        var skipped = new SortedSet<string>(StringComparer.Ordinal);
        if (!scope.DluRegistry)
        {
            skipped.Add(ProjectIssueCodes.VerifyDluCount);
        }

        if (!(scope.DluRegistry && scope.PageGuids))
        {
            skipped.Add(ProjectIssueCodes.VerifyPageDlu);
        }

        if (!(scope.DluRegistry && scope.HmiElementGuids))
        {
            skipped.Add(ProjectIssueCodes.VerifyElementDlu);
        }

        if (!(scope.DluRegistry && scope.FunctionGuids))
        {
            skipped.Add(ProjectIssueCodes.VerifyFunctionDlu);
        }

        if (!(scope.PageGuids && scope.HmiElementGuids))
        {
            skipped.Add(ProjectIssueCodes.VerifyGuidDuplicate);
        }

        if (!scope.HmiLayout)
        {
            skipped.Add(ProjectIssueCodes.VerifyHmiTextOverflow);
            skipped.Add(ProjectIssueCodes.VerifyHmiFontUnknown);
            skipped.Add(ProjectIssueCodes.VerifyHmiOverlap);
            skipped.Add(ProjectIssueCodes.VerifyHmiMirrorMismatch);
            skipped.Add(ProjectIssueCodes.VerifyHmiDuplicateTouch);
        }

        if (!scope.HmiText)
        {
            skipped.Add(ProjectIssueCodes.VerifyHmiTextOverflow);
            skipped.Add(ProjectIssueCodes.VerifyHmiFontUnknown);
        }

        if (!scope.HmiMirror)
        {
            skipped.Add(ProjectIssueCodes.VerifyHmiMirrorMismatch);
            skipped.Add(ProjectIssueCodes.VerifyHmiDuplicateTouch);
        }

        var codes = string.Join(", ", skipped);
        var schema = scope.SchemaDescription ?? CoreText.Verification_SchemaIncomplete;
        report.Info(
            ProjectIssueCodes.VerifySchemaLimited,
            Msg.Format(CoreText.Verification_SchemaLimited, schema, codes));
    }

    private static void CheckOrphans(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        var functionIds = snapshot.Functions.Select(f => f.FuncId).ToHashSet();
        var stripIds = snapshot.Strips.Select(s => s.StripId).ToHashSet();
        var elementIds = snapshot.Elements.Select(e => e.ElementId).ToHashSet();

        var orphanStrips = snapshot.Strips.Where(s => !functionIds.Contains(s.FuncId)).Select(s => s.StripId).ToList();
        var orphanElements = snapshot.Elements.Where(e => !stripIds.Contains(e.StripId)).Select(e => e.ElementId).ToList();
        var orphanBindings = snapshot.Bindings.Where(b => !elementIds.Contains(b.ElementId)).Select(b => b.ElementId).Distinct().ToList();
        var orphanRiseFalls = snapshot.RiseFallStripIds.Where(id => !stripIds.Contains(id)).Distinct().ToList();

        Report(report, ProjectIssueCodes.VerifyOrphans, CoreText.Verification_OrphanStrips, orphanStrips);
        Report(report, ProjectIssueCodes.VerifyOrphans, CoreText.Verification_OrphanElements, orphanElements);
        Report(report, ProjectIssueCodes.VerifyOrphans, CoreText.Verification_OrphanBindings, orphanBindings);
        Report(report, ProjectIssueCodes.VerifyOrphans, CoreText.Verification_OrphanRiseFalls, orphanRiseFalls);
    }

    // [ALGORITHM AND MATH]
    // In every function that has rungs, SeqNum must form the sequence 1..n after sorting, and the only Return Strip has the largest SeqNum.
    // Exception: the module start (FunctionType 1, _Start) has no Return Strip in VisiLogic, so it must have zero of them.
    private static void CheckSequences(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        var moduleStarts = snapshot.Functions
            .Where(f => f.FunctionType == VerifyFunctionRow.ModuleStartType)
            .Select(f => f.FuncId)
            .ToHashSet();

        foreach (var group in snapshot.Strips.GroupBy(s => s.FuncId).OrderBy(g => g.Key))
        {
            var ordered = group.OrderBy(s => s.SeqNum).ToList();
            var contiguous = true;
            for (var i = 0; i < ordered.Count; i++)
            {
                if (ordered[i].SeqNum != i + 1)
                {
                    contiguous = false;
                    break;
                }
            }

            if (!contiguous)
            {
                report.Error(ProjectIssueCodes.VerifySequence, CoreText.Verification_SeqNumNotContiguous, $"FuncID {group.Key}");
            }

            var returns = ordered.Where(s => s.IsReturn).ToList();
            if (moduleStarts.Contains(group.Key))
            {
                if (returns.Count != 0)
                {
                    report.Error(ProjectIssueCodes.VerifyReturnStrip, CoreText.Verification_ModuleStartReturn, $"FuncID {group.Key}");
                }
            }
            else if (returns.Count != 1 || !ReferenceEquals(returns[0], ordered[^1]))
            {
                report.Error(ProjectIssueCodes.VerifyReturnStrip, CoreText.Verification_SingleReturnStrip, $"FuncID {group.Key}");
            }
        }
    }

    private static void CheckOperands(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        var missing = new HashSet<(int Type, int Address)>();
        foreach (var binding in snapshot.Bindings)
        {
            if (!snapshot.Operands.Contains((binding.Type, binding.Address)))
            {
                missing.Add((binding.Type, binding.Address));
            }
        }

        foreach (var operand in snapshot.HmiOperands)
        {
            if (!snapshot.Operands.Contains((operand.Type, operand.Address)))
            {
                missing.Add((operand.Type, operand.Address));
            }
        }

        if (missing.Count > 0)
        {
            var sample = string.Join(", ", missing.OrderBy(m => m.Type).ThenBy(m => m.Address).Take(MaxListedIds).Select(m => $"{m.Type}:{m.Address}"));
            report.Error(
                ProjectIssueCodes.VerifyOperandMissing,
                Msg.Format(CoreText.Verification_OperandsMissing, missing.Count, sample));
        }
    }

    private static void CheckHmi(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        var scope = snapshot.Scope;
        if (scope.DluRegistry && scope.PageGuids)
        {
            CheckPageDlus(snapshot, report);
        }

        var pageIds = snapshot.Pages.Select(p => p.Id).ToHashSet();
        Report(report, ProjectIssueCodes.VerifyElementPage, CoreText.Verification_ElementsOnMissingScreens, snapshot.HmiElements.Where(e => !pageIds.Contains(e.DisplayId)).Select(e => e.Id).ToList());

        if (scope.DluRegistry && scope.HmiElementGuids)
        {
            var dluGuids = snapshot.Dlus.Select(d => d.Guid).ToHashSet();
            Report(report, ProjectIssueCodes.VerifyElementDlu, CoreText.Verification_ElementsWithoutDlu, snapshot.HmiElements.Where(e => !dluGuids.Contains(e.Guid)).Select(e => e.Id).ToList());
        }

        if (scope.PageGuids && scope.HmiElementGuids)
        {
            var duplicates = snapshot.Pages.Select(p => p.Guid)
                .Concat(snapshot.HmiElements.Select(e => e.Guid))
                .GroupBy(g => g)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToList();
            Report(report, ProjectIssueCodes.VerifyGuidDuplicate, CoreText.Verification_DuplicateGuids, duplicates);
        }
    }

    private static void CheckPageDlus(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        var elementsPerPage = snapshot.HmiElements.GroupBy(e => e.DisplayId).ToDictionary(g => g.Key, g => g.Count());
        var topicsByGuid = snapshot.Dlus.ToLookup(d => d.Guid, d => d.TopicType);

        // [INTENT AND RATIONALE]
        // A page without a DLU row is always an error. A page whose DLU has a topic other than 3 is the native state of an uncompiled empty
        // VisiLogic page (TopicType -1 until the page is compiled), so it becomes an error only when it has HMI elements.
        var withoutDlu = new List<int>();
        var wrongTopic = new List<(int Id, int Topic)>();
        foreach (var page in snapshot.Pages)
        {
            var topics = topicsByGuid[page.Guid].ToList();
            if (topics.Count == 0)
            {
                withoutDlu.Add(page.Id);
            }
            else if (!topics.Contains(TopicTypePage) && elementsPerPage.GetValueOrDefault(page.Id) > 0)
            {
                wrongTopic.Add((page.Id, topics[0]));
            }
        }

        Report(report, ProjectIssueCodes.VerifyPageDlu, CoreText.Verification_ScreensWithoutDlu, withoutDlu);
        if (wrongTopic.Count > 0)
        {
            var sample = string.Join(", ", wrongTopic.Take(MaxListedIds).Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Id} (TopicType {p.Topic})")));
            var suffix = wrongTopic.Count > MaxListedIds ? Msg.Format(CoreText.Verification_MoreSuffix, wrongTopic.Count - MaxListedIds) : string.Empty;
            report.Error(
                ProjectIssueCodes.VerifyPageDlu,
                Msg.Format(CoreText.Verification_ScreensWrongTopic, wrongTopic.Count, sample, suffix));
        }
    }

    private static void CheckDlus(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        if (!snapshot.Scope.DluRegistry)
        {
            return;
        }

        if (snapshot.Dlus.Count > 0)
        {
            var maxGuid = snapshot.Dlus.Max(d => d.Guid);
            if (snapshot.Dlus.Count != maxGuid + 1)
            {
                report.Warning(
                    ProjectIssueCodes.VerifyDluCount,
                    Msg.Format(CoreText.Verification_DluCountMismatch, snapshot.Dlus.Count, maxGuid + 1));
            }
        }

        if (!snapshot.Scope.FunctionGuids)
        {
            return;
        }

        var dluGuids = snapshot.Dlus.Select(d => d.Guid).ToHashSet();
        var broken = snapshot.Functions
            .Where(f => !dluGuids.Contains(f.Guid) || !dluGuids.Contains(f.DataGuid))
            .Select(f => f.FuncId)
            .ToList();
        Report(report, ProjectIssueCodes.VerifyFunctionDlu, CoreText.Verification_FunctionsWithoutDlu, broken);
    }

    private static void CheckCalls(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        var functionIds = snapshot.Functions.Select(f => f.FuncId).ToHashSet();
        var callElements = snapshot.Elements.Where(e => e.ElementType == CallOpcode).Select(e => e.ElementId).ToHashSet();
        var broken = snapshot.Bindings
            .Where(b => callElements.Contains(b.ElementId) && b.Type == VlxOperandTypes.SubroutineCall && !functionIds.Contains(b.Address))
            .Select(b => b.ElementId)
            .Distinct()
            .ToList();
        Report(report, ProjectIssueCodes.VerifyCallTarget, CoreText.Verification_CallMissingFunction, broken);
    }

    // [INTENT AND RATIONALE]
    // Editing the ladder inserts and moves elements; two elements (other than lines 100/101) in the same grid cell of a rung
    // indicate a geometry error that VisiLogic will not repair (PRJ124).
    private static void CheckElementOverlap(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        var overlapped = snapshot.Elements
            .Where(e => e.Xs >= 0 && e.Ys >= 0 && e.ElementType is not ((int)VlxOpcode.WireHorizontal or (int)VlxOpcode.WireVertical))
            .GroupBy(e => (e.StripId, e.Xs, e.Ys))
            .Where(g => g.Count() > 1)
            .Select(g => g.Key.StripId)
            .Distinct()
            .OrderBy(id => id)
            .ToList();
        Report(report, ProjectIssueCodes.VerifyElementOverlap, CoreText.Verification_ElementOverlap, overlapped);
    }

    // [INTENT AND RATIONALE]
    // PRJ125 (warning): a segment 101 not connected to a line 100 or an element edge, or a line 100 passing through a junction
    // point without being split; VisiLogic may draw such a branch as disconnected. The rule is shared with VLX037 (LadderJunctionChecker).
    private static void CheckJunctions(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        var stripsWithVerticals = snapshot.Elements
            .Where(e => e.ElementType == (int)VlxOpcode.WireVertical && e.Xs >= 0 && e.Ys >= 0)
            .Select(e => e.StripId)
            .ToHashSet();

        var flagged = new List<int>();
        foreach (var strip in snapshot.Elements
            .Where(e => stripsWithVerticals.Contains(e.StripId) && e.Xs >= 0 && e.Ys >= 0)
            .GroupBy(e => e.StripId)
            .OrderBy(g => g.Key))
        {
            var geometry = strip
                .Select(e => new LadderGeometryElement(e.ElementId, e.ElementType, e.Xs, e.Ys, e.Dx, e.Dy))
                .ToList();
            if (LadderJunctionChecker.Check(geometry).Count > 0)
            {
                flagged.Add(strip.Key);
            }
        }

        if (flagged.Count == 0)
        {
            return;
        }

        var sample = string.Join(", ", flagged.Take(MaxListedIds).Select(i => i.ToString(CultureInfo.InvariantCulture)));
        var suffix = flagged.Count > MaxListedIds ? Msg.Format(CoreText.Verification_MoreSuffix, flagged.Count - MaxListedIds) : string.Empty;
        report.Warning(
            ProjectIssueCodes.VerifyJunctionGap,
            Msg.Format(CoreText.Verification_JunctionGaps, flagged.Count, sample, suffix));
    }

    private static void CheckTrends(ProjectVerifySnapshot snapshot, ProjectVerifyOptions options, VerificationReport report)
    {
        // [ALGORITHM AND MATH]
        // The compiler computes SUM(HistoryPoints) after joining Trends with Curves, i.e. points times the number of curves of a trend.
        long used = snapshot.Trends.Sum(t => (long)t.HistoryPoints * t.CurveCount);
        if (used > options.TrendHistoryLimit)
        {
            report.Warning(
                ProjectIssueCodes.VerifyTrendHistory,
                Msg.Format(CoreText.Verification_TrendHistory, used, options.TrendHistoryLimit));
        }
    }

    private static void Report(VerificationReport report, string code, string message, List<int> ids)
    {
        if (ids.Count == 0)
        {
            return;
        }

        var sample = string.Join(", ", ids.Take(MaxListedIds).Select(i => i.ToString(CultureInfo.InvariantCulture)));
        var suffix = ids.Count > MaxListedIds ? Msg.Format(CoreText.Verification_MoreSuffix, ids.Count - MaxListedIds) : string.Empty;
        report.Error(code, $"{message}: {ids.Count} (ID: {sample}{suffix}).");
    }

    private static ProjectVerifySnapshot ReadSnapshot(VisiLogicDatabaseOptions database, string udbPath, ProjectSignatureState signature)
    {
        using var connection = ProjectDb.OpenReadOnly(database, udbPath);

        // [INTENT AND RATIONALE]
        // The queries follow the database schema: a table or column absent in a given family (e.g. legacy without DownloadDLUs and GUIDs)
        // is not read, and a present one is read without the optional mode, so a real read error ends with PRJ102, not an empty list.
        var profile = ProjectSchemaProfile.Read(connection);

        var curveCounts = (profile.HasTrends ? ProjectDb.Query(connection, "SELECT CurveID FROM Curves", r => ProjectDb.ToInt(r[0])) : [])
            .GroupBy(id => ((id - 1) / 8) + 1)
            .ToDictionary(g => g.Key, g => g.Count());

        PlcDbImage? dataTables = null;
        string? dataTablesProblem = null;
        if (profile.HasDataTables
            && !ProjectDataTableRows.TryParse(ProjectDataTableRows.Read(connection), out dataTables, out _, out var problem))
        {
            dataTablesProblem = problem;
        }

        // [WARNINGS AND CONSEQUENCES]
        // The ProjectTable 58 and 121 values are neither stored nor printed: only the signature state goes into the snapshot.
        return new ProjectVerifySnapshot
        {
            DataTables = dataTables,
            DataTablesProblem = dataTablesProblem,
            Functions = profile.HasFunctionGuids
                ? ProjectDb.Query(
                    connection,
                    "SELECT FuncID, [Guid], DataGuid, FunctionType FROM LdrFunctions",
                    r => new VerifyFunctionRow(ProjectDb.ToInt(r[0]), ProjectDb.ToInt(r[1]), ProjectDb.ToInt(r[2]), ProjectDb.ToInt(r[3])))
                : ProjectDb.Query(
                    connection,
                    "SELECT FuncID, FunctionType FROM LdrFunctions",
                    r => new VerifyFunctionRow(ProjectDb.ToInt(r[0]), NoGuid, NoGuid, ProjectDb.ToInt(r[1]))),
            Strips = ProjectDb.Query(
                connection,
                "SELECT StripID, FuncID, SeqNum, IsReturnStrip FROM LdrStrips",
                r => new VerifyStripRow(ProjectDb.ToInt(r[0]), ProjectDb.ToInt(r[1]), ProjectDb.ToInt(r[2]), ProjectDb.ToInt(r[3]) != 0)),
            Elements = ProjectDb.Query(
                connection,
                "SELECT ElmntID, StripID, ElmntType, Xs, Ys, Dx, Dy FROM LdrElements",
                r => new VerifyLdrElementRow(
                    ProjectDb.ToInt(r[0]),
                    ProjectDb.ToInt(r[1]),
                    ProjectDb.ToInt(r[2]),
                    ProjectDb.ToInt(r[3]),
                    ProjectDb.ToInt(r[4]),
                    ProjectDb.ToInt(r[5]),
                    ProjectDb.ToInt(r[6]))),
            Bindings = ProjectDb.Query(
                connection,
                "SELECT ElmntID, Elmnt_Oprnd_Type, Elmnt_Oprnd_Adrs FROM LdrElmsOprs",
                r => new VerifyBindingRow(ProjectDb.ToInt(r[0]), ProjectDb.ToInt(r[1]), ProjectDb.ToInt(r[2]))),
            RiseFallStripIds = profile.HasRiseFall
                ? ProjectDb.Query(connection, "SELECT StripID FROM RiseFallTbl", r => ProjectDb.ToInt(r[0]))
                : [],
            Operands = new HashSet<(int Type, int Address)>(
                ProjectDb.Query(connection, "SELECT OprndType, OprndAddress FROM LdrOperands", r => (Type: ProjectDb.ToInt(r[0]), Address: ProjectDb.ToInt(r[1])))),
            Pages = ReadPages(connection, profile),
            HmiElements = ReadHmiElements(connection, profile),
            HmiOperands = profile.HasColumn("HMI_Operands", "ElementID")
                ? ProjectDb.Query(
                    connection,
                    "SELECT ElementID, OprndType, OprndAddr FROM HMI_Operands",
                    r => new VerifyHmiOperandRow(ProjectDb.ToInt(r[0]), ProjectDb.ToInt(r[1]), ProjectDb.ToInt(r[2])))
                : [],
            Dlus = profile.HasDluRegistry
                ? ProjectDb.Query(
                    connection,
                    "SELECT [Guid], TopicType FROM DownloadDLUs",
                    r => (Guid: ProjectDb.ToInt(r[0]), TopicType: ProjectDb.ToInt(r[1])))
                : [],
            Trends = profile.HasTrends
                ? ProjectDb.Query(
                    connection,
                    "SELECT TrendID, HistoryPoints FROM Trends",
                    r => new VerifyTrendRow(ProjectDb.ToInt(r[0]), ProjectDb.ToInt(r[1]), curveCounts.GetValueOrDefault(ProjectDb.ToInt(r[0]))))
                : [],
            HasHardware = profile.HasHardware,
            HwElements = profile.HasHardware ? ReadHwElements(connection) : [],
            HwOperands = profile.HasHardware ? ReadHwOperands(connection) : [],
            HmiElementVariables = ReadHmiElementVariables(connection, profile),
            HmiLayout = ReadHmiLayout(connection, profile),
            HmiPurposes = ReadHmiPurposes(connection, profile),
            Fonts = ReadFonts(connection, profile),
            Signature = signature,
            Scope = ProjectVerifyScope.FromProfile(profile),
        };
    }

    private static List<VerifyPageRow> ReadPages(OleDbConnection connection, ProjectSchemaProfile profile)
    {
        if (!profile.HasColumn("Pages", "Id"))
        {
            return [];
        }

        return profile.HasPageGuids
            ? ProjectDb.Query(connection, "SELECT Id, [GUID] FROM Pages", r => new VerifyPageRow(ProjectDb.ToInt(r[0]), ProjectDb.ToInt(r[1])))
            : ProjectDb.Query(connection, "SELECT Id FROM Pages", r => new VerifyPageRow(ProjectDb.ToInt(r[0]), NoGuid));
    }

    private static List<VerifyHmiElementRow> ReadHmiElements(OleDbConnection connection, ProjectSchemaProfile profile)
    {
        if (!profile.HasColumn("HMI_Elements", "DisplayID"))
        {
            return [];
        }

        return profile.HasHmiElementGuids
            ? ProjectDb.Query(connection, "SELECT ID, DisplayID, [GUID] FROM HMI_Elements", r => new VerifyHmiElementRow(ProjectDb.ToInt(r[0]), ProjectDb.ToInt(r[1]), ProjectDb.ToInt(r[2])))
            : ProjectDb.Query(connection, "SELECT ID, DisplayID FROM HMI_Elements", r => new VerifyHmiElementRow(ProjectDb.ToInt(r[0]), ProjectDb.ToInt(r[1]), NoGuid));
    }
}
