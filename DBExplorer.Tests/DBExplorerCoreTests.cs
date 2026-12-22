using System.IO;
using DBExplorer.Models;
using DBExplorer.Services;
using Xunit;

namespace DBExplorer.Tests;

public sealed class DBExplorerCoreTests
{
    [Fact]
    public void ExtractColumnPlaceholders_ExcludesTableAndDeduplicates()
    {
        var sql = "SELECT [{{GroupCol}}], COUNT(*) FROM [{{Table}}] GROUP BY [{{GroupCol}}], {{SecondCol}}";
        var placeholders = QueryTemplateEngine.ExtractColumnPlaceholders(sql);

        Assert.Equal(["GroupCol", "SecondCol"], placeholders);
    }

    [Fact]
    public void BuildSql_MapsTableAndColumnsWithoutDoubleBrackets()
    {
        var sql = "SELECT [{{Col1}}], {{Col2}} FROM [{{Table}}] ORDER BY {{Col1}} DESC";
        var mappings = new Dictionary<string, string>
        {
            ["Col1"] = "Order Date",
            ["Col2"] = "Total [USD]"
        };

        var built = QueryTemplateEngine.BuildSql(sql, "Sales Data", mappings);

        Assert.Equal(
            "SELECT [Order Date], [Total [USD]]] FROM [Sales Data] ORDER BY [Order Date] DESC",
            built);
    }

    [Fact]
    public void ConfigService_CreatesAndPersistsConfig()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"dbexplorer-test-{Guid.NewGuid():N}", "config.json");
        try
        {
            var svc = new ConfigService(tempFile);
            var loaded = svc.Load();
            Assert.Equal(3, loaded.QueryTemplates.Count);

            loaded.ScanRootFolder = @"C:\Databases";
            loaded.IncludeSubfolders = false;
            svc.Save(loaded);

            var reloaded = svc.Load();
            Assert.Equal(@"C:\Databases", reloaded.ScanRootFolder);
            Assert.False(reloaded.IncludeSubfolders);
            Assert.Equal(3, reloaded.QueryTemplates.Count);
        }
        finally
        {
            var dir = Path.GetDirectoryName(tempFile);
            if (dir is not null && Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task FileScannerService_FindsNestedAccdbAndSkipsLockFiles()
    {
        var root = Path.Combine(Path.GetTempPath(), $"dbexplorer-scan-{Guid.NewGuid():N}");
        var sub = Path.Combine(root, "SubFolder");
        var emptySub = Path.Combine(root, "EmptyFolder");
        Directory.CreateDirectory(sub);
        Directory.CreateDirectory(emptySub);

        try
        {
            await File.WriteAllBytesAsync(Path.Combine(root, "Main.accdb"), [1, 2, 3]);
            await File.WriteAllBytesAsync(Path.Combine(root, "~$Main.accdb"), [1]);
            await File.WriteAllBytesAsync(Path.Combine(sub, "Archive.accdb"), [1, 2, 3, 4]);
            await File.WriteAllTextAsync(Path.Combine(emptySub, "readme.txt"), "ignore");

            var scanner = new FileScannerService();
            var result = await scanner.ScanAsync(root, includeSubfolders: true);

            Assert.Equal(2, result.TotalDatabases);
            Assert.Single(result.RootNodes);
            // EmptyFolder should be pruned; only Main.accdb and SubFolder remain
            Assert.Equal(2, result.RootNodes[0].Children.Count);

            var filtered = FileScannerService.FilterTree(result.RootNodes, "Archive");
            Assert.Single(filtered);
            Assert.Equal(1, filtered[0].DatabaseCount);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task AccessDatabaseService_LoadsSampleRpaDatabaseAndRunsAll3Templates()
    {
        var sampleDb = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..",
            "SampleDatabases", "Finance", "InvoiceProcessing_RPA.accdb"));

        Assert.True(File.Exists(sampleDb), $"Sample DB missing at {sampleDb}");

        var service = new AccessDatabaseService();
        var info = await service.LoadDatabaseInfoAsync(sampleDb);

        Assert.Equal(3, info.TableCount);
        var mainTable = Assert.Single(info.Tables, t => t.Name == "RPA_Invoice_Queue");
        Assert.Equal(35, mainTable.RowCount);

        var colNames = mainTable.Columns.Select(c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var expected in new[]
        {
            "RPA_ID", "RPA_Received_Date", "RPA_Processed_Date",
            "RPA_Start_Time", "RPA_End_Time", "RPA_Processed_User",
            "RPA_Processed_Machine", "RPA_Status", "RPA_Exception_Reason"
        })
        {
            Assert.Contains(expected, colNames);
        }

<<<<<<< HEAD
        // Pick the latest received date in the sample DB so the test is deterministic on any calendar day
        var maxDateResult = await service.ExecuteQueryAsync(sampleDb, "Auto", "SELECT MAX([RPA_Received_Date]) FROM [RPA_Invoice_Queue]");
        Assert.True(maxDateResult.Success);
        var testDate = Convert.ToDateTime(maxDateResult.Data!.Rows[0][0]).Date;

        // Run all 3 default RPA query templates using smart auto-mapping for that date
=======
        // Run all 3 default RPA query templates using smart auto-mapping for Today
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee
        var templates = AppConfig.CreateDefaultTemplates();
        var colList = mainTable.Columns.Select(c => c.Name).ToList();

        var results = new List<QueryExecutionResult>();
        foreach (var template in templates)
        {
            var placeholders = QueryTemplateEngine.ExtractColumnPlaceholders(template.SqlTemplate);
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < placeholders.Count; i++)
            {
                var matched = QueryTemplateEngine.FindBestColumnMatch(placeholders[i], colList, i);
                Assert.NotNull(matched);
                map[placeholders[i]] = matched!;
            }

<<<<<<< HEAD
            var sql = QueryTemplateEngine.BuildSql(template.SqlTemplate, mainTable.Name, map, testDate);
=======
            var sql = QueryTemplateEngine.BuildSql(template.SqlTemplate, mainTable.Name, map, DateTime.Today);
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee
            var res = await service.ExecuteQueryAsync(sampleDb, "Auto", sql);
            Assert.True(res.Success, $"{template.Name} failed: {res.ErrorMessage}\nSQL:\n{sql}");
            results.Add(res);
        }

        // Q1: Received Today -> should return today's rows
        Assert.True(results[0].RowCount > 0, "Expected Received Today rows > 0");

        // Q2: Pending Till Today -> should return pending rows
        Assert.True(results[1].RowCount > 0, "Expected Pending Till Today rows > 0");

        // Q3: Processed Today Pivot -> should have RPA_Processed_Machine, Total, and pivoted Status columns
        Assert.True(results[2].RowCount > 0, "Expected Processed Today Pivot rows > 0");
        var pivotCols = results[2].Data!.Columns.Cast<System.Data.DataColumn>().Select(c => c.ColumnName).ToList();
        Assert.Contains("RPA_Processed_Machine", pivotCols);
        Assert.Contains("Total", pivotCols);
        Assert.True(pivotCols.Count >= 3, $"Expected pivoted status columns, got: {string.Join(", ", pivotCols)}");
    }

    [Fact]
    public async Task DashboardAggregationService_AggregatesAll5SampleDatabases()
    {
        var sampleRoot = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "SampleDatabases"));

        var scanner = new FileScannerService();
        var scan = await scanner.ScanAsync(sampleRoot, includeSubfolders: true);
        Assert.Equal(5, scan.TotalDatabases);

        var dbPaths = Directory.GetFiles(sampleRoot, "*.accdb", SearchOption.AllDirectories);
        var config = AppConfig.CreateDefault();
<<<<<<< HEAD
        var dbService = new AccessDatabaseService();
        var agg = new DashboardAggregationService(dbService);

        var maxDateRes = await dbService.ExecuteQueryAsync(
            Path.Combine(sampleRoot, "Finance", "InvoiceProcessing_RPA.accdb"),
            "Auto",
            "SELECT MAX([RPA_Received_Date]) FROM [RPA_Invoice_Queue]");
        var targetDate = Convert.ToDateTime(maxDateRes.Data!.Rows[0][0]).Date;

        var snapshot = await agg.GenerateDashboardAsync(config, dbPaths, targetDate);
=======
        var agg = new DashboardAggregationService(new AccessDatabaseService());

        var snapshot = await agg.GenerateDashboardAsync(config, dbPaths, DateTime.Today);
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee

        Assert.Empty(snapshot.Warnings);
        Assert.Equal(5, snapshot.DistinctBotCount);
        Assert.True(snapshot.DistinctVmCount >= 10, $"Expected >=10 VMs, got {snapshot.DistinctVmCount}");
        Assert.True(snapshot.TotalReceived > 0);
        Assert.True(snapshot.TotalPending > 0);
        Assert.True(snapshot.TotalCompleted > 0);
        Assert.True(snapshot.TotalBusinessExceptions > 0);
        Assert.True(snapshot.TotalAppExceptions > 0);
        Assert.All(snapshot.Processes, p =>
        {
            Assert.NotEmpty(p.MachineBreakdown);
            Assert.InRange(p.ReceivedRatio, 0.0, 1.0);
            Assert.InRange(p.CompletedRatio, 0.0, 1.0);
        });
    }
<<<<<<< HEAD

    [Fact]
    public void BuildTreeFromEntries_PreservesSelectionAndFiltersIgnored()
    {
        var entries = new List<CachedDatabaseEntry>
        {
            new() { FullPath = @"\\server\share\Finance\Active.accdb", FileSizeBytes = 1024, IsSelected = true },
            new() { FullPath = @"\\server\share\Finance\OldBackup.accdb", FileSizeBytes = 2048, IsSelected = false },
            new() { FullPath = @"\\server\share\Ops\Orders.accdb", FileSizeBytes = 4096, IsSelected = true }
        };

        var roots = FileScannerService.BuildTreeFromEntries(@"\\server\share", entries);
        Assert.Single(roots);
        Assert.Equal(3, roots[0].DatabaseCount);

        var selectedOnly = FileScannerService.FilterTree(roots, null, selectedOnly: true);
        Assert.Single(selectedOnly);
        Assert.Equal(2, selectedOnly[0].DatabaseCount);
    }

    [Fact]
    public async Task MainViewModel_RestoresCacheAndLastSelectedDbWithoutRescanning()
    {
        var sampleRoot = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "SampleDatabases"));
        var targetDb = Path.Combine(sampleRoot, "Finance", "InvoiceProcessing_RPA.accdb");
        var ignoredDb = Path.Combine(sampleRoot, "Finance", "PayrollReconciliation_RPA.accdb");

        var tempConfigPath = Path.Combine(Path.GetTempPath(), $"dbexplorer-cache-{Guid.NewGuid():N}", "config.json");
        try
        {
            var configSvc = new ConfigService(tempConfigPath);
            var cfg = AppConfig.CreateDefault();
            cfg.ScanRootFolder = sampleRoot;
            cfg.LastScannedFolder = sampleRoot;
            cfg.LastScannedAt = DateTime.Now;
            cfg.LastSelectedDatabasePath = targetDb;
            cfg.CachedDatabases =
            [
                new CachedDatabaseEntry { FullPath = targetDb, FileSizeBytes = new FileInfo(targetDb).Length, IsSelected = true },
                new CachedDatabaseEntry { FullPath = ignoredDb, FileSizeBytes = new FileInfo(ignoredDb).Length, IsSelected = false }
            ];
            configSvc.Save(cfg);

            var vm = new DBExplorer.ViewModels.MainViewModel(
                configSvc,
                new FileScannerService(),
                new AccessDatabaseService());

            await vm.InitializeAsync();

            // Loaded from cache (2 entries, 1 selected) without rescanning all 5 files on disk
            Assert.Equal(2, vm.DiscoveredDatabaseCount);
            Assert.Equal(1, vm.SelectedDatabaseCount);
            Assert.NotNull(vm.SelectedDatabase);
            Assert.Equal(targetDb, vm.SelectedDatabase!.FullPath);
        }
        finally
        {
            var dir = Path.GetDirectoryName(tempConfigPath);
            if (dir is not null && Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
    }
=======
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee
}
