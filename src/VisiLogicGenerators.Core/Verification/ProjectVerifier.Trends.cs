using System.Data.OleDb;
using System.Globalization;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Inspection.Xref;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Resources;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Core.Verification;

/// <summary>Trend checks of the project verifier and the reads they need.</summary>
public static partial class ProjectVerifier
{
    /// <summary><c>LdrOperands.OprndPowerUp</c> value of a power-up SET (1 is RESET).</summary>
    private const decimal PowerUpSet = 2m;

    // [ARCHITECTURE AND ADR]
    // HMI element columns through which the panel itself writes an MB bit. Each one is read only when the schema has it.
    private static readonly (string Column, string Sql)[] HmiWrittenBitColumns =
    [
        ("KeypadSuccessOpAddr", "SELECT KeypadSuccessOpAddr FROM HMI_Elements"),
        ("KeypadActiveOpAddr", "SELECT KeypadActiveOpAddr FROM HMI_Elements"),
        ("TouchOprndAddr", "SELECT TouchOprndAddr FROM HMI_Elements"),
    ];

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

    /// <summary>
    /// A trend records only while its Run bit is 1, so a bit that nothing in the project can set gives an empty trend.
    /// Trends without a known Run bit are skipped.
    /// </summary>
    private static void CheckTrendRunBits(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        var idle = snapshot.Trends
            .Where(t => t.RunBit is { } bit && !snapshot.SettableBits.Contains(bit))
            .OrderBy(t => t.TrendId)
            .Select(t => string.Create(CultureInfo.InvariantCulture, $"{t.TrendId} (MB {t.RunBit})"))
            .ToList();
        if (idle.Count == 0)
        {
            return;
        }

        var sample = string.Join(", ", idle.Take(MaxListedIds));
        var suffix = idle.Count > MaxListedIds ? Msg.Format(CoreText.Verification_MoreSuffix, idle.Count - MaxListedIds) : string.Empty;
        report.Warning(
            ProjectIssueCodes.VerifyTrendNeverRuns,
            Msg.Format(CoreText.Verification_TrendNeverRuns, sample, suffix));
    }

    private static List<VerifyTrendRow> ReadTrends(
        OleDbConnection connection, ProjectSchemaProfile profile, Dictionary<int, int> curveCounts)
    {
        if (!profile.HasTrends)
        {
            return [];
        }

        // [ERROR HANDLING AND EDGE CASES]
        // Despite its name, the column EraseHistoryOpAddress holds the Run bit of the trend. Without the column the bit is unknown.
        var hasRunBit = profile.HasColumn("Trends", "EraseHistoryOpAddress");
        var sql = hasRunBit
            ? "SELECT TrendID, HistoryPoints, EraseHistoryOpAddress FROM Trends"
            : "SELECT TrendID, HistoryPoints FROM Trends";
        return ProjectDb.Query(
            connection,
            sql,
            r => new VerifyTrendRow(
                ProjectDb.ToInt(r[0]),
                ProjectDb.ToInt(r[1]),
                curveCounts.GetValueOrDefault(ProjectDb.ToInt(r[0])),
                hasRunBit ? OptionalAddress(r[2]) : null));
    }

    /// <summary>
    /// Addresses of the MB bits that something in the project can set to 1: a power-up SET, a ladder write or an HMI write.
    /// </summary>
    private static HashSet<int> ReadSettableBits(
        OleDbConnection connection,
        ProjectSchemaProfile profile,
        List<VerifyLdrElementRow> elements,
        List<VerifyHmiPurposeRow> hmiPurposes)
    {
        // [WARNINGS AND CONSEQUENCES]
        // A doubtful case counts as settable: a missed warning is better than a false one.
        var bits = new HashSet<int>();
        AddPowerUpBits(connection, profile, bits);
        AddLadderBits(connection, elements, bits);
        AddHmiBits(connection, profile, hmiPurposes, bits);
        return bits;
    }

    private static void AddPowerUpBits(OleDbConnection connection, ProjectSchemaProfile profile, HashSet<int> bits)
    {
        if (!profile.HasColumn("LdrOperands", "OprndPowerUp") || !profile.HasColumn("LdrOperands", "OprndEnablePowerUp"))
        {
            return;
        }

        var rows = ProjectDb.Query(
            connection,
            "SELECT OprndType, OprndAddress, OprndEnablePowerUp, OprndPowerUp FROM LdrOperands",
            r => (Type: ProjectDb.ToInt(r[0]), Address: ProjectDb.ToInt(r[1]), Set: ProjectDb.ToInt(r[2]) != 0 && IsPowerUpSet(r[3])));
        bits.UnionWith(rows.Where(o => o.Type == HmiCodes.OperandMb && o.Set).Select(o => o.Address));
    }

    private static bool IsPowerUpSet(object value) =>
        decimal.TryParse(ProjectDb.ToText(value), NumberStyles.Number, CultureInfo.InvariantCulture, out var number)
        && number == PowerUpSet;

    private static void AddLadderBits(OleDbConnection connection, List<VerifyLdrElementRow> elements, HashSet<int> bits)
    {
        var elementTypes = new Dictionary<int, int>();
        foreach (var element in elements)
        {
            elementTypes.TryAdd(element.ElementId, element.ElementType);
        }

        var bindings = ProjectDb.Query(
            connection,
            "SELECT ElmntID, Elmnt_Oprnd_Type, Elmnt_Oprnd_Adrs, OprndInIdx, OprndOutIdx FROM LdrElmsOprs",
            r => (Element: ProjectDb.ToInt(r[0]), Type: ProjectDb.ToInt(r[1]), Address: ProjectDb.ToInt(r[2]), In: ProjectDb.ToInt(r[3]), Out: ProjectDb.ToInt(r[4])));
        foreach (var binding in bindings)
        {
            if (binding.Type != HmiCodes.OperandMb
                || !elementTypes.TryGetValue(binding.Element, out var elementType)
                || elementType == (int)VlxOpcode.CoilReset)
            {
                continue;
            }

            if (XrefAccess.Classify(elementType, binding.In, binding.Out) is { Access: XrefAccess.Write or XrefAccess.ReadWrite })
            {
                bits.Add(binding.Address);
            }
        }
    }

    private static void AddHmiBits(
        OleDbConnection connection, ProjectSchemaProfile profile, List<VerifyHmiPurposeRow> hmiPurposes, HashSet<int> bits)
    {
        // [ALGORITHM AND MATH]
        // HMI_Operands.OprndPurpose: 2 = touch (written by the panel); 1 = element variable, written only with keypad entry.
        var keypadElements = new HashSet<int>();
        if (profile.HasColumn("HMI_Elements", "VarKeyPadEntry"))
        {
            var rows = ProjectDb.Query(
                connection,
                "SELECT ID, VarKeyPadEntry FROM HMI_Elements",
                r => (Id: ProjectDb.ToInt(r[0]), Keypad: ProjectDb.ToInt(r[1]) != 0));
            keypadElements.UnionWith(rows.Where(e => e.Keypad).Select(e => e.Id));
        }

        bits.UnionWith(hmiPurposes
            .Where(p => p.Type == HmiCodes.OperandMb && (p.Purpose == 2 || (p.Purpose == 1 && keypadElements.Contains(p.ElementId))))
            .Select(p => p.Address));

        // [ERROR HANDLING AND EDGE CASES]
        // "No operand" in these columns is a negative value (-1; TouchOprndAddr uses -2 for a keypad entry field).
        // A project that stores 0 for "no operand" (Compact KeypadActiveOpAddr) only makes MB 0 count as settable,
        // which can hide a warning but never raises a false one.
        foreach (var (column, sql) in HmiWrittenBitColumns)
        {
            if (profile.HasColumn("HMI_Elements", column))
            {
                bits.UnionWith(ProjectDb.Query(connection, sql, r => OptionalAddress(r[0])).OfType<int>());
            }
        }

        // The page "is displayed" bit is used only when its operand type is MB (type 0 means none).
        if (profile.HasColumn("Pages", "IsDisplayedOpType") && profile.HasColumn("Pages", "IsDisplayedOpAddress"))
        {
            var pages = ProjectDb.Query(
                connection,
                "SELECT IsDisplayedOpType, IsDisplayedOpAddress FROM Pages",
                r => (Type: ProjectDb.ToInt(r[0]), Address: OptionalAddress(r[1])));
            bits.UnionWith(pages.Where(p => p.Type == HmiCodes.OperandMb).Select(p => p.Address).OfType<int>());
        }
    }

    /// <summary>Operand address from a column value; NULL or a negative value means no operand.</summary>
    private static int? OptionalAddress(object value)
    {
        if (value is DBNull)
        {
            return null;
        }

        var address = ProjectDb.ToInt(value);
        return address >= 0 ? address : null;
    }
}
