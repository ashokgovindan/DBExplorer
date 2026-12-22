using System.Data;
using System.Data.OleDb;
using System.Diagnostics;
using System.IO;
using System.Text;
using DBExplorer.Models;

namespace DBExplorer.Services;

public sealed class AccessDatabaseService
{
    private static readonly string[] AutoProviders =
    [
        "Microsoft.ACE.OLEDB.16.0",
        "Microsoft.ACE.OLEDB.12.0"
    ];

    public Task<DatabaseFileInfo> LoadDatabaseInfoAsync(
        string filePath,
        string preferredProvider = "Auto",
        CancellationToken cancellationToken = default)
    {
        return StaTaskRunner.Default.RunAsync(() =>
        {
            if (!File.Exists(filePath))
                throw new FileNotFoundException("Database file not found.", filePath);

            var fileInfo = new FileInfo(filePath);
            using var connection = OpenConnection(filePath, preferredProvider, out var providerUsed);

            var tablesSchema = connection.GetSchema("Tables");
            var columnsSchema = connection.GetSchema("Columns");

            var pkLookup = LoadPrimaryKeys(connection);

            var columnsByTable = new Dictionary<string, List<ColumnInfo>>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in columnsSchema.Rows)
            {
                var tableName = row["TABLE_NAME"]?.ToString();
                var columnName = row["COLUMN_NAME"]?.ToString();
                if (string.IsNullOrWhiteSpace(tableName) || string.IsNullOrWhiteSpace(columnName))
                    continue;

                if (!columnsByTable.TryGetValue(tableName, out var list))
                {
                    list = [];
                    columnsByTable[tableName] = list;
                }

                var ordinal = row["ORDINAL_POSITION"] is DBNull ? int.MaxValue : Convert.ToInt32(row["ORDINAL_POSITION"]);
                var dataTypeCode = row["DATA_TYPE"] is DBNull ? 0 : Convert.ToInt32(row["DATA_TYPE"]);
                var isNullable = row["IS_NULLABLE"] is not DBNull && Convert.ToBoolean(row["IS_NULLABLE"]);
                int? maxLen = row["CHARACTER_MAXIMUM_LENGTH"] is DBNull
                    ? null
                    : Convert.ToInt32(row["CHARACTER_MAXIMUM_LENGTH"]);

                var isPk = pkLookup.TryGetValue(tableName, out var pkCols) && pkCols.Contains(columnName);

                list.Add(new ColumnInfo
                {
                    Name = columnName,
                    DataTypeName = MapOleDbTypeName(dataTypeCode),
                    IsNullable = isNullable,
                    MaxLength = maxLen,
                    IsPrimaryKey = isPk
                });

                // Keep ordinal metadata via sorting later if needed
                _ = ordinal;
            }

            // Sort columns by ORDINAL_POSITION accurately
            var ordinalMap = new Dictionary<(string Table, string Col), int>(StringComparer.OrdinalIgnoreCase.ToTupleComparer());
            foreach (DataRow row in columnsSchema.Rows)
            {
                var t = row["TABLE_NAME"]?.ToString();
                var c = row["COLUMN_NAME"]?.ToString();
                if (t is not null && c is not null && row["ORDINAL_POSITION"] is not DBNull)
                {
                    ordinalMap[(t, c)] = Convert.ToInt32(row["ORDINAL_POSITION"]);
                }
            }

            var tables = new List<TableInfo>();
            foreach (DataRow row in tablesSchema.Rows)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var tableType = row["TABLE_TYPE"]?.ToString();
                var tableName = row["TABLE_NAME"]?.ToString();

                if (!string.Equals(tableType, "TABLE", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (string.IsNullOrWhiteSpace(tableName) ||
                    tableName.StartsWith("MSys", StringComparison.OrdinalIgnoreCase) ||
                    tableName.StartsWith("~", StringComparison.Ordinal))
                    continue;

                var cols = columnsByTable.TryGetValue(tableName, out var foundCols)
                    ? foundCols.OrderBy(c => ordinalMap.TryGetValue((tableName, c.Name), out var ord) ? ord : int.MaxValue).ToList()
                    : [];

                long rowCount = TryGetTableRowCount(connection, tableName);

                tables.Add(new TableInfo
                {
                    Name = tableName,
                    RowCount = rowCount,
                    Columns = cols
                });
            }

            tables.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));

            return new DatabaseFileInfo
            {
                FileName = fileInfo.Name,
                FullPath = fileInfo.FullName,
                DirectoryPath = fileInfo.DirectoryName ?? string.Empty,
                FileSizeBytes = fileInfo.Length,
                LastModified = fileInfo.LastWriteTime,
                ProviderUsed = providerUsed,
                Tables = tables
            };
        }, cancellationToken);
    }

    public Task<QueryExecutionResult> ExecuteQueryAsync(
        string filePath,
        string preferredProvider,
        string sql,
        CancellationToken cancellationToken = default)
    {
        return StaTaskRunner.Default.RunAsync(() =>
        {
            var sw = Stopwatch.StartNew();
            try
            {
                using var connection = OpenConnection(filePath, preferredProvider, out _);
                using var command = new OleDbCommand(sql, connection)
                {
                    CommandTimeout = 60
                };

                using var registration = cancellationToken.Register(() =>
                {
                    try { command.Cancel(); } catch { /* ignore */ }
                });

                using var adapter = new OleDbDataAdapter(command);
                var dataTable = new DataTable();
                adapter.Fill(dataTable);
                sw.Stop();

                return new QueryExecutionResult
                {
                    Success = true,
                    Data = dataTable,
                    ElapsedMs = sw.ElapsedMilliseconds,
                    ExecutedSql = sql
                };
            }
            catch (Exception ex)
            {
                sw.Stop();
                return new QueryExecutionResult
                {
                    Success = false,
                    ElapsedMs = sw.ElapsedMilliseconds,
                    ExecutedSql = sql,
                    ErrorMessage = ex.Message
                };
            }
        }, cancellationToken);
    }

    public static async Task ExportDataTableToCsvAsync(DataTable table, string outputPath)
    {
        var sb = new StringBuilder();

        // Header
        for (int i = 0; i < table.Columns.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(EscapeCsv(table.Columns[i].ColumnName));
        }
        sb.AppendLine();

        // Rows
        foreach (DataRow row in table.Rows)
        {
            for (int i = 0; i < table.Columns.Count; i++)
            {
                if (i > 0) sb.Append(',');
                var val = row[i] is DBNull ? string.Empty : Convert.ToString(row[i]) ?? string.Empty;
                sb.Append(EscapeCsv(val));
            }
            sb.AppendLine();
        }

        await File.WriteAllTextAsync(outputPath, sb.ToString(), Encoding.UTF8);
    }

    private static string EscapeCsv(string value)
    {
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }
        return value;
    }

    private static OleDbConnection OpenConnection(string filePath, string preferredProvider, out string providerUsed)
    {
        var providersToTry = string.Equals(preferredProvider, "Auto", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(preferredProvider)
            ? AutoProviders
            : [preferredProvider, .. AutoProviders.Where(p => !p.Equals(preferredProvider, StringComparison.OrdinalIgnoreCase))];

        Exception? lastException = null;

        foreach (var provider in providersToTry)
        {
            var builder = new OleDbConnectionStringBuilder
            {
                Provider = provider,
                DataSource = filePath
            };
            builder["Persist Security Info"] = false;
            builder["Mode"] = "Share Deny None";
            builder["OLE DB Services"] = -4; // Disable ACE OLEDB pooling to prevent ACECORE.DLL crashes

            var connection = new OleDbConnection(builder.ConnectionString);
            try
            {
                connection.Open();
                providerUsed = provider;
                return connection;
            }
            catch (Exception ex)
            {
                connection.Dispose();
                lastException = ex;
            }
        }

        throw new InvalidOperationException(
            $"Could not open '{Path.GetFileName(filePath)}' with Microsoft ACE OLEDB ({string.Join(", ", providersToTry)}). " +
            $"Ensure the 64-bit Microsoft Access Database Engine is installed. Details: {lastException?.Message}",
            lastException);
    }

    private static Dictionary<string, HashSet<string>> LoadPrimaryKeys(OleDbConnection connection)
    {
        var result = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var indexes = connection.GetSchema("Indexes");
            foreach (DataRow row in indexes.Rows)
            {
                var isPrimary = row["PRIMARY_KEY"] is not DBNull && Convert.ToBoolean(row["PRIMARY_KEY"]);
                if (!isPrimary) continue;

                var tableName = row["TABLE_NAME"]?.ToString();
                var columnName = row["COLUMN_NAME"]?.ToString();
                if (string.IsNullOrWhiteSpace(tableName) || string.IsNullOrWhiteSpace(columnName))
                    continue;

                if (!result.TryGetValue(tableName, out var cols))
                {
                    cols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    result[tableName] = cols;
                }
                cols.Add(columnName);
            }
        }
        catch
        {
            // Some Access databases may not expose index metadata
        }
        return result;
    }

    private static long TryGetTableRowCount(OleDbConnection connection, string tableName)
    {
        try
        {
            using var cmd = new OleDbCommand($"SELECT COUNT(*) FROM {QueryTemplateEngine.EscapeIdentifier(tableName)}", connection);
            var scalar = cmd.ExecuteScalar();
            return scalar is null or DBNull ? 0 : Convert.ToInt64(scalar);
        }
        catch
        {
            return -1;
        }
    }

    private static string MapOleDbTypeName(int oleDbTypeCode) => oleDbTypeCode switch
    {
        2 => "SmallInt",
        3 => "Integer",
        4 => "Single",
        5 => "Double",
        6 => "Currency",
        7 => "DateTime",
        11 => "Yes/No",
        17 => "Byte",
        20 => "BigInt",
        72 => "GUID",
        128 => "Binary",
        129 or 130 or 200 or 202 => "Short Text",
        131 => "Decimal",
        201 or 203 => "Long Text",
        204 or 205 => "OLE Object",
        _ => ((OleDbType)oleDbTypeCode).ToString()
    };
}

file static class StringComparerExtensions
{
    public static IEqualityComparer<(string, string)> ToTupleComparer(this StringComparer comparer)
        => new TupleStringComparer(comparer);

    private sealed class TupleStringComparer(StringComparer comparer) : IEqualityComparer<(string, string)>
    {
        public bool Equals((string, string) x, (string, string) y)
            => comparer.Equals(x.Item1, y.Item1) && comparer.Equals(x.Item2, y.Item2);

        public int GetHashCode((string, string) obj)
            => HashCode.Combine(comparer.GetHashCode(obj.Item1), comparer.GetHashCode(obj.Item2));
    }
}
