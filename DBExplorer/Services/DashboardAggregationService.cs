using System.Data;
using DBExplorer.Models;

namespace DBExplorer.Services;

public sealed class DashboardAggregationService(AccessDatabaseService dbService)
{
    public async Task<DashboardSnapshot> GenerateDashboardAsync(
        AppConfig config,
        IReadOnlyList<string> discoveredDatabasePaths,
        DateTime targetDate,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var templates = config.QueryTemplates.Count >= 3
            ? config.QueryTemplates
            : AppConfig.CreateDefaultTemplates();

        var profileLookup = config.DatabaseProfiles
            .Where(p => !string.IsNullOrWhiteSpace(p.DatabasePath))
            .ToDictionary(p => p.DatabasePath, StringComparer.OrdinalIgnoreCase);

        // Combine discovered files with any explicitly saved profiles that still exist
        var allPaths = new List<string>(discoveredDatabasePaths);
        foreach (var prof in config.DatabaseProfiles)
        {
            if (!string.IsNullOrWhiteSpace(prof.DatabasePath) &&
                System.IO.File.Exists(prof.DatabasePath) &&
                !allPaths.Contains(prof.DatabasePath, StringComparer.OrdinalIgnoreCase))
            {
                allPaths.Add(prof.DatabasePath);
            }
        }

        var processes = new List<ConsolidatedProcessRow>();
        var allMachines = new List<MachineExecutionRow>();
        var warnings = new List<string>();

        var rawDs1 = new DataTable("DS1_Received");
        var rawDs2 = new DataTable("DS2_Pending");
        var rawDs3 = new DataTable("DS3_ProcessedPivot");
        var rawDs4 = CreateEmptySnowTable();

        int index = 0;
        foreach (var dbPath in allPaths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            index++;

            profileLookup.TryGetValue(dbPath, out var profile);
            if (profile is not null && !profile.IncludeInDashboard)
                continue;

            var processName = !string.IsNullOrWhiteSpace(profile?.ProcessName)
                ? profile.ProcessName
                : DatabaseProfile.DeriveProcessName(dbPath);

            progress?.Report($"Processing ({index}/{allPaths.Count}): {processName}...");

            try
            {
                var dbInfo = await dbService.LoadDatabaseInfoAsync(dbPath, config.PreferredProvider, cancellationToken);
                if (dbInfo.Tables.Count == 0)
                {
                    warnings.Add($"{processName}: No user tables found.");
                    continue;
                }

                var mainTable = SelectMainTable(dbInfo, profile);
                var colNames = mainTable.Columns.Select(c => c.Name).ToList();

                // Build SQL for Q1 (Received), Q2 (Pending), Q3 (Processed Pivot)
                var q1Sql = BuildMappedSql(templates[0], mainTable.Name, colNames, profile, targetDate);
                var q2Sql = BuildMappedSql(templates[1], mainTable.Name, colNames, profile, targetDate);
                var q3Sql = BuildMappedSql(templates[2], mainTable.Name, colNames, profile, targetDate);

                var r1 = await dbService.ExecuteQueryAsync(dbPath, config.PreferredProvider, q1Sql, cancellationToken);
                var r2 = await dbService.ExecuteQueryAsync(dbPath, config.PreferredProvider, q2Sql, cancellationToken);
                var r3 = await dbService.ExecuteQueryAsync(dbPath, config.PreferredProvider, q3Sql, cancellationToken);

                if (!r1.Success) warnings.Add($"{processName} (DS1 Received): {r1.ErrorMessage}");
                if (!r2.Success) warnings.Add($"{processName} (DS2 Pending): {r2.ErrorMessage}");
                if (!r3.Success) warnings.Add($"{processName} (DS3 Processed Pivot): {r3.ErrorMessage}");

                if (r1.Success && r1.Data is not null) AppendToRawTable(rawDs1, processName, r1.Data);
                if (r2.Success && r2.Data is not null) AppendToRawTable(rawDs2, processName, r2.Data);
                if (r3.Success && r3.Data is not null) AppendToRawTable(rawDs3, processName, r3.Data);

                var machineRows = ParsePivotMachines(processName, r3.Success ? r3.Data : null);
                ApplyMachineRatios(machineRows);
                allMachines.AddRange(machineRows);

                var completed = machineRows.Sum(m => m.Completed);
                var busEx = machineRows.Sum(m => m.BusinessExceptions);
                var appEx = machineRows.Sum(m => m.ApplicationExceptions);
                var snowTickets = machineRows.Sum(m => m.SnowTickets);

                processes.Add(new ConsolidatedProcessRow
                {
                    DatabasePath = dbPath,
                    ProcessName = processName,
                    MainTableName = mainTable.Name,
                    VolumeReceived = r1.Success ? r1.RowCount : 0,
                    VolumePending = r2.Success ? r2.RowCount : 0,
                    Completed = completed,
                    BusinessExceptions = busEx,
                    ApplicationExceptions = appEx,
                    SnowTickets = snowTickets,
                    MachineBreakdown = machineRows
                });
            }
            catch (Exception ex)
            {
                warnings.Add($"{processName}: {ex.Message}");
            }
        }

        processes.Sort((a, b) => string.Compare(a.ProcessName, b.ProcessName, StringComparison.OrdinalIgnoreCase));
        ApplyProcessRatios(processes);
        ApplyMachineRatios(allMachines);

        return new DashboardSnapshot
        {
            TargetDate = targetDate.Date,
            GeneratedAt = DateTime.Now,
            Processes = processes,
            AllMachines = allMachines,
            RawDataset1Received = rawDs1,
            RawDataset2Pending = rawDs2,
            RawDataset3ProcessedPivot = rawDs3,
            RawDataset4SnowTickets = rawDs4,
            Warnings = warnings
        };
    }

    private static TableInfo SelectMainTable(DatabaseFileInfo dbInfo, DatabaseProfile? profile)
    {
        if (!string.IsNullOrWhiteSpace(profile?.MainTableName))
        {
            var saved = dbInfo.Tables.FirstOrDefault(t =>
                t.Name.Equals(profile.MainTableName, StringComparison.OrdinalIgnoreCase));
            if (saved is not null) return saved;
        }

        // Heuristic: prefer a table with RPA_ID or RPA_Status or RPA_ prefix
        var rpaTable = dbInfo.Tables.FirstOrDefault(t =>
            t.Columns.Any(c => c.Name.Equals("RPA_ID", StringComparison.OrdinalIgnoreCase) ||
                               c.Name.Equals("RPA_Status", StringComparison.OrdinalIgnoreCase)));
        if (rpaTable is not null) return rpaTable;

        return dbInfo.Tables.FirstOrDefault(t =>
                   t.Name.StartsWith("RPA_", StringComparison.OrdinalIgnoreCase))
               ?? dbInfo.Tables[0];
    }

    private static string BuildMappedSql(
        QueryTemplate template,
        string tableName,
        IReadOnlyList<string> columns,
        DatabaseProfile? profile,
        DateTime targetDate)
    {
        var placeholders = QueryTemplateEngine.ExtractColumnPlaceholders(template.SqlTemplate);
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        Dictionary<string, string>? savedMap = null;
        profile?.QueryColumnMappings.TryGetValue(template.Id, out savedMap);

        for (int i = 0; i < placeholders.Count; i++)
        {
            var ph = placeholders[i];
            if (savedMap is not null &&
                savedMap.TryGetValue(ph, out var savedCol) &&
                columns.Contains(savedCol, StringComparer.OrdinalIgnoreCase))
            {
                map[ph] = columns.First(c => c.Equals(savedCol, StringComparison.OrdinalIgnoreCase));
            }
            else
            {
                var best = QueryTemplateEngine.FindBestColumnMatch(ph, columns, i);
                if (best is not null) map[ph] = best;
            }
        }

        return QueryTemplateEngine.BuildSql(template.SqlTemplate, tableName, map, targetDate);
    }

    private static List<MachineExecutionRow> ParsePivotMachines(string processName, DataTable? pivotTable)
    {
        var list = new List<MachineExecutionRow>();
        if (pivotTable is null || pivotTable.Rows.Count == 0 || pivotTable.Columns.Count == 0)
            return list;

        var machineColName = pivotTable.Columns[0].ColumnName;

        foreach (DataRow row in pivotTable.Rows)
        {
            var machine = row[0] is DBNull ? "(Unassigned)" : Convert.ToString(row[0])?.Trim();
            if (string.IsNullOrWhiteSpace(machine))
                machine = "(Unassigned)";

            int completed = 0;
            int busEx = 0;
            int appEx = 0;
            int snow = 0;

            for (int c = 1; c < pivotTable.Columns.Count; c++)
            {
                var colName = pivotTable.Columns[c].ColumnName.Trim();
                if (colName.Equals("Total", StringComparison.OrdinalIgnoreCase) ||
                    colName.Equals(machineColName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var val = row[c] is DBNull ? 0 : Convert.ToInt32(row[c]);
                if (val == 0) continue;

                if (colName.Contains("Complete", StringComparison.OrdinalIgnoreCase) ||
                    colName.Contains("Success", StringComparison.OrdinalIgnoreCase))
                {
                    completed += val;
                }
                else if (colName.Contains("Business", StringComparison.OrdinalIgnoreCase) ||
                         colName.Contains("BRE", StringComparison.OrdinalIgnoreCase))
                {
                    busEx += val;
                }
                else if (colName.Contains("SNOW", StringComparison.OrdinalIgnoreCase) ||
                         colName.Contains("Ticket", StringComparison.OrdinalIgnoreCase))
                {
                    snow += val;
                }
                else if (!colName.Equals("Pending", StringComparison.OrdinalIgnoreCase))
                {
                    // System Exception, App Exception, Retried, Failed, etc.
                    appEx += val;
                }
            }

            list.Add(new MachineExecutionRow
            {
                ProcessName = processName,
                MachineHost = machine,
                Completed = completed,
                BusinessExceptions = busEx,
                ApplicationExceptions = appEx,
                SnowTickets = snow
            });
        }

        list.Sort((a, b) => string.Compare(a.MachineHost, b.MachineHost, StringComparison.OrdinalIgnoreCase));
        return list;
    }

    private static void ApplyProcessRatios(List<ConsolidatedProcessRow> rows)
    {
        if (rows.Count == 0) return;

        double maxRec = Math.Max(1, rows.Max(r => r.VolumeReceived));
        double maxPen = Math.Max(1, rows.Max(r => r.VolumePending));
        double maxCom = Math.Max(1, rows.Max(r => r.Completed));
        double maxBus = Math.Max(1, rows.Max(r => r.BusinessExceptions));
        double maxApp = Math.Max(1, rows.Max(r => r.ApplicationExceptions));
        double maxSnw = Math.Max(1, rows.Max(r => r.SnowTickets));

        foreach (var r in rows)
        {
            r.ReceivedRatio = r.VolumeReceived / maxRec;
            r.PendingRatio = r.VolumePending / maxPen;
            r.CompletedRatio = r.Completed / maxCom;
            r.BusinessExceptionRatio = r.BusinessExceptions / maxBus;
            r.AppExceptionRatio = r.ApplicationExceptions / maxApp;
            r.SnowTicketsRatio = r.SnowTickets / maxSnw;
        }
    }

    private static void ApplyMachineRatios(List<MachineExecutionRow> rows)
    {
        if (rows.Count == 0) return;

        double maxCom = Math.Max(1, rows.Max(r => r.Completed));
        double maxBus = Math.Max(1, rows.Max(r => r.BusinessExceptions));
        double maxApp = Math.Max(1, rows.Max(r => r.ApplicationExceptions));
        double maxSnw = Math.Max(1, rows.Max(r => r.SnowTickets));

        foreach (var r in rows)
        {
            r.CompletedRatio = r.Completed / maxCom;
            r.BusinessExceptionRatio = r.BusinessExceptions / maxBus;
            r.AppExceptionRatio = r.ApplicationExceptions / maxApp;
            r.SnowTicketsRatio = r.SnowTickets / maxSnw;
        }
    }

    private static void AppendToRawTable(DataTable target, string processName, DataTable source)
    {
        if (!target.Columns.Contains("RPA_Process"))
        {
            target.Columns.Add("RPA_Process", typeof(string));
        }

        foreach (DataColumn col in source.Columns)
        {
            if (!target.Columns.Contains(col.ColumnName))
            {
                target.Columns.Add(col.ColumnName, typeof(string));
            }
        }

        foreach (DataRow srcRow in source.Rows)
        {
            var dstRow = target.NewRow();
            dstRow["RPA_Process"] = processName;
            foreach (DataColumn col in source.Columns)
            {
                var v = srcRow[col];
                dstRow[col.ColumnName] = v is DBNull ? string.Empty : Convert.ToString(v) ?? string.Empty;
            }
            target.Rows.Add(dstRow);
        }
    }

    private static DataTable CreateEmptySnowTable()
    {
        var dt = new DataTable("DS4_SnowTickets");
        dt.Columns.Add("RPA_Process", typeof(string));
        dt.Columns.Add("Ticket_Number", typeof(string));
        dt.Columns.Add("Machine_Host", typeof(string));
        dt.Columns.Add("Summary", typeof(string));
        dt.Columns.Add("State", typeof(string));
        return dt;
    }
}
