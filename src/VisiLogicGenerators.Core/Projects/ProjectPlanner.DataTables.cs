using VisiLogicGenerators.Core.DataTables;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Projects;

public static partial class ProjectPlanner
{
    private sealed partial class Builder
    {
        private const string DataTablesLocation = "dataTables";

        private PlcDbImage? _dataTablesImage;
        private bool _dataTablesProjectCellsChanged;

        // [ARCHITECTURE AND ADR]
        // The new block is built in the plan (pure code), so --dry-run reports the same problems as a real run.
        private void PlanDataTables()
        {
            var tables = _manifest.DataTables;
            if (tables.Count == 0)
            {
                return;
            }

            if (_snapshot.DataTables is not { } image)
            {
                Error(
                    ProjectIssueCodes.DataTablesNotWritable,
                    Msg.Format(ProjectText.Planner_DataTablesUnreadable, _snapshot.DataTablesProblem),
                    DataTablesLocation);
                return;
            }

            PlcDbDesign design;
            try
            {
                design = PlcDbBlock.Read(image.Design);
            }
            catch (InvalidDataException ex)
            {
                Error(ProjectIssueCodes.DataTablesNotWritable, Msg.Format(ProjectText.Planner_DataTablesUnreadable, ex.Message), DataTablesLocation);
                return;
            }

            if (!CheckDataTables(design, tables))
            {
                return;
            }

            try
            {
                var updated = PlcDbBlock.Append(image, tables);
                var added = PlcDbBlock.Read(updated.Design).Tables.Skip(design.Tables.Count).Select(t => $"{t.Name} (id {t.TableId})");
                _dataTablesImage = updated;
                _dataTablesProjectCellsChanged = tables.Any(t => t.PartOfProject);
                Info(
                    ProjectIssueCodes.DataTablesWritten,
                    Msg.Format(ProjectText.Planner_DataTablesWritten, tables.Count, string.Join(", ", added)),
                    DataTablesLocation);
            }
            catch (InvalidDataException ex)
            {
                Error(ProjectIssueCodes.DataTablesNotWritable, ex.Message, DataTablesLocation);
            }
        }

        private bool CheckDataTables(PlcDbDesign design, IReadOnlyList<DataTableSpec> tables)
        {
            var names = new HashSet<string>(design.Tables.Select(t => t.Name), StringComparer.OrdinalIgnoreCase);
            var writable = true;
            foreach (var table in tables)
            {
                var location = $"{DataTablesLocation}.{table.Name}";
                if (!names.Add(table.Name))
                {
                    Error(ProjectIssueCodes.DataTableNameExists, Msg.Format(ProjectText.Planner_DataTableNameExists, table.Name), location);
                    writable = false;
                }

                foreach (var column in table.Columns.Where(c => DataTableTypes.FieldType(c.Type) is null))
                {
                    Error(ProjectIssueCodes.DataTablesNotWritable, Msg.Format(ProjectText.Planner_DataTableUInt16, column.Description), location);
                    writable = false;
                }

                if (table.ReadOnly != table.PartOfProject)
                {
                    Warning(ProjectIssueCodes.DataTableSettingAdjusted, ProjectText.Planner_DataTableReadOnly, location);
                }

                if (HasTimerValue(table))
                {
                    Warning(ProjectIssueCodes.DataTableSettingAdjusted, ProjectText.Planner_DataTableTimerValues, location);
                }
            }

            return writable;
        }

        private static bool HasTimerValue(DataTableSpec table)
        {
            for (var c = 0; c < table.Columns.Count; c++)
            {
                var column = table.Columns[c];
                if (column.Type != DataTableType.Timer)
                {
                    continue;
                }

                foreach (var row in table.Rows)
                {
                    if (c < row.Count && DataTableEncoder.Encode(column, row[c]).Any(b => b != 0))
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }
}
