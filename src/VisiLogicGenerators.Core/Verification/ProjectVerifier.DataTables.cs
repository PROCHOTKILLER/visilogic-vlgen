using VisiLogicGenerators.Core.DataTables;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Verification;

public static partial class ProjectVerifier
{
    // [INTENT AND RATIONALE]
    // A schema without PLC_DB_Blocks gives neither an image nor a problem, so the check is skipped.
    private static void CheckDataTables(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        if (snapshot.DataTablesProblem is { } problem)
        {
            report.Error(ProjectIssueCodes.VerifyDataTables, Msg.Format(CoreText.Verification_PlcDbUnreadable, problem));
            return;
        }

        if (snapshot.DataTables is not { } image)
        {
            return;
        }

        PlcDbDesign design;
        try
        {
            design = PlcDbBlock.Read(image.Design);
        }
        catch (InvalidDataException ex)
        {
            report.Error(ProjectIssueCodes.VerifyDataTables, Msg.Format(CoreText.Verification_PlcDbUnreadable, ex.Message));
            return;
        }

        if (design.StoredCrc != design.ComputedCrc)
        {
            report.Error(ProjectIssueCodes.VerifyDataTables, CoreText.Verification_PlcDbCrcField);
        }

        if (unchecked((uint)image.DesignCrc) != design.ComputedCrc)
        {
            report.Error(ProjectIssueCodes.VerifyDataTables, CoreText.Verification_PlcDbCrcColumn);
        }

        CheckDataTableCells(2, image.Cells.Length, design.Tables.Sum(t => t.RowCount * t.RowByteSize), report);
        CheckDataTableCells(3, image.ProjectCells.Length, design.Tables.Sum(t => t.RowCount * t.ProjectRowByteSize), report);
    }

    private static void CheckDataTableCells(int key, long actual, long expected, VerificationReport report)
    {
        if (actual != expected)
        {
            report.Error(ProjectIssueCodes.VerifyDataTables, Msg.Format(CoreText.Verification_PlcDbCells, key, actual, expected));
        }
    }
}
