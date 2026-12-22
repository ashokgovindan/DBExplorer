namespace DBExplorer.Models;

public sealed class AppConfig
{
    public string ScanRootFolder { get; set; } = string.Empty;
    public bool IncludeSubfolders { get; set; } = true;
    public string PreferredProvider { get; set; } = "Auto";
    public List<QueryTemplate> QueryTemplates { get; set; } = CreateDefaultTemplates();
    public List<DatabaseProfile> DatabaseProfiles { get; set; } = [];

<<<<<<< HEAD
    // Cached scan & selection persistence so the app does not rescan on startup
    public string LastScannedFolder { get; set; } = string.Empty;
    public DateTime? LastScannedAt { get; set; }
    public string LastSelectedDatabasePath { get; set; } = string.Empty;
    public List<CachedDatabaseEntry> CachedDatabases { get; set; } = [];

=======
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee
    public static AppConfig CreateDefault() => new()
    {
        ScanRootFolder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        IncludeSubfolders = true,
        PreferredProvider = "Auto",
        QueryTemplates = CreateDefaultTemplates()
    };

    public static List<QueryTemplate> CreateDefaultTemplates() =>
    [
        new QueryTemplate
        {
            Id = "query-1-received",
            Name = "Query 1: Received (By Date)",
            Description = "Lists all items received on the selected target date.",
            SqlTemplate =
                "SELECT [{{IdColumn}}], [{{ReceivedDateColumn}}], [{{StatusColumn}}], [{{MachineColumn}}]\r\n" +
                "FROM [{{Table}}]\r\n" +
                "WHERE [{{ReceivedDateColumn}}] >= {{TargetDate}}\r\n" +
                "  AND [{{ReceivedDateColumn}}] < DateAdd('d', 1, {{TargetDate}})\r\n" +
                "ORDER BY [{{ReceivedDateColumn}}] DESC"
        },
        new QueryTemplate
        {
            Id = "query-2-pending",
            Name = "Query 2: Pending (Till Date)",
            Description = "Lists all pending items received up through the selected target date (including today).",
            SqlTemplate =
                "SELECT [{{IdColumn}}], [{{ReceivedDateColumn}}], [{{StatusColumn}}], [{{ExceptionColumn}}]\r\n" +
                "FROM [{{Table}}]\r\n" +
                "WHERE [{{ReceivedDateColumn}}] < DateAdd('d', 1, {{TargetDate}})\r\n" +
                "  AND ([{{StatusColumn}}] = 'Pending' OR [{{ProcessedDateColumn}}] IS NULL)\r\n" +
                "ORDER BY [{{ReceivedDateColumn}}] ASC"
        },
        new QueryTemplate
        {
            Id = "query-3-processed-pivot",
            Name = "Query 3: Processed Today (Pivot)",
            Description = "Crosstab pivot of items processed on the selected date grouped by Machine and Status.",
            SqlTemplate =
                "TRANSFORM COUNT([{{IdColumn}}])\r\n" +
                "SELECT [{{MachineColumn}}], COUNT([{{IdColumn}}]) AS [Total]\r\n" +
                "FROM [{{Table}}]\r\n" +
                "WHERE [{{ProcessedDateColumn}}] >= {{TargetDate}}\r\n" +
                "  AND [{{ProcessedDateColumn}}] < DateAdd('d', 1, {{TargetDate}})\r\n" +
                "GROUP BY [{{MachineColumn}}]\r\n" +
                "PIVOT [{{StatusColumn}}]"
        }
    ];
}

public sealed class QueryTemplate
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string SqlTemplate { get; set; } = string.Empty;

    public QueryTemplate Clone() => new()
    {
        Id = Id,
        Name = Name,
        Description = Description,
        SqlTemplate = SqlTemplate
    };
}
<<<<<<< HEAD

public sealed class CachedDatabaseEntry
{
    public string FullPath { get; set; } = string.Empty;
    public long FileSizeBytes { get; set; }
    public bool IsSelected { get; set; } = true;
}
=======
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee
