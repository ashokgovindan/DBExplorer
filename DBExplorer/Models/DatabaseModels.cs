using System.Data;

namespace DBExplorer.Models;

public sealed class DatabaseFileInfo
{
    public string FileName { get; init; } = string.Empty;
    public string FullPath { get; init; } = string.Empty;
    public string DirectoryPath { get; init; } = string.Empty;
    public long FileSizeBytes { get; init; }
    public DateTime LastModified { get; init; }
    public string ProviderUsed { get; init; } = string.Empty;
    public List<TableInfo> Tables { get; init; } = [];

    public int TableCount => Tables.Count;
    public long TotalRowCount => Tables.Sum(t => Math.Max(0, t.RowCount));
    public string FileSizeFormatted => FormatBytes(FileSizeBytes);

    public static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB"];
        double size = bytes;
        int unit = 0;
        while (size >= 1024 && unit < units.Length - 1)
        {
            size /= 1024;
            unit++;
        }
        return $"{size:0.##} {units[unit]}";
    }
}

public sealed class TableInfo
{
    public string Name { get; init; } = string.Empty;
    public long RowCount { get; set; }
    public List<ColumnInfo> Columns { get; init; } = [];

    public int ColumnCount => Columns.Count;
    public string DisplaySummary => $"{RowCount:N0} rows • {ColumnCount} cols";
}

public sealed class ColumnInfo
{
    public string Name { get; init; } = string.Empty;
    public string DataTypeName { get; init; } = string.Empty;
    public bool IsNullable { get; init; }
    public int? MaxLength { get; init; }
    public bool IsPrimaryKey { get; set; }

    public string TypeDisplay => MaxLength is > 0
        ? $"{DataTypeName}({MaxLength})"
        : DataTypeName;
}

public sealed class QueryExecutionResult
{
    public bool Success { get; init; }
    public DataTable? Data { get; init; }
    public int RowCount => Data?.Rows.Count ?? 0;
    public long ElapsedMs { get; init; }
    public string ExecutedSql { get; init; } = string.Empty;
    public string? ErrorMessage { get; init; }
}
