using System.Text.RegularExpressions;

namespace DBExplorer.Services;

public static partial class QueryTemplateEngine
{
    private const string TablePlaceholder = "Table";
    private const string TargetDatePlaceholder = "TargetDate";

    [GeneratedRegex(@"\{\{\s*([A-Za-z0-9_ ]+?)\s*\}\}", RegexOptions.Compiled)]
    private static partial Regex PlaceholderRegex();

    [GeneratedRegex(@"\[?\{\{\s*([A-Za-z0-9_ ]+?)\s*\}\}\]?", RegexOptions.Compiled)]
    private static partial Regex BracketedPlaceholderRegex();

    /// <summary>
    /// Extracts distinct column placeholder names from a SQL template, excluding {{Table}} and {{TargetDate}}.
    /// </summary>
    public static IReadOnlyList<string> ExtractColumnPlaceholders(string sqlTemplate)
    {
        if (string.IsNullOrWhiteSpace(sqlTemplate))
            return [];

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();

        foreach (Match match in PlaceholderRegex().Matches(sqlTemplate))
        {
            var name = match.Groups[1].Value.Trim();
            if (name.Equals(TablePlaceholder, StringComparison.OrdinalIgnoreCase) ||
                name.Equals(TargetDatePlaceholder, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (seen.Add(name))
                result.Add(name);
        }

        return result;
    }

    /// <summary>
    /// Resolves {{Table}}, {{TargetDate}}, and all column placeholders into Access SQL.
    /// Handles both {{Col}} and [{{Col}}] without double-bracketing.
    /// </summary>
    public static string BuildSql(
        string sqlTemplate,
        string tableName,
        IReadOnlyDictionary<string, string> columnMappings,
        DateTime? targetDate = null)
    {
        if (string.IsNullOrWhiteSpace(sqlTemplate))
            return string.Empty;

        var effectiveDate = (targetDate ?? DateTime.Today).Date;

        return BracketedPlaceholderRegex().Replace(sqlTemplate, match =>
        {
            var key = match.Groups[1].Value.Trim();

            if (key.Equals(TablePlaceholder, StringComparison.OrdinalIgnoreCase))
            {
                return EscapeIdentifier(tableName);
            }

            if (key.Equals(TargetDatePlaceholder, StringComparison.OrdinalIgnoreCase))
            {
                return $"#{effectiveDate:yyyy-MM-dd}#";
            }

            if (columnMappings.TryGetValue(key, out var mappedColumn) && !string.IsNullOrWhiteSpace(mappedColumn))
            {
                return EscapeIdentifier(mappedColumn);
            }

            // Leave unmapped placeholder visible so the user sees what is missing
            return match.Value;
        });
    }

    public static string EscapeIdentifier(string identifier)
    {
        var escaped = identifier.Replace("]", "]]");
        return $"[{escaped}]";
    }

    /// <summary>
    /// Picks the best matching column name for a placeholder (e.g., ReceivedDateColumn -> RPA_Received_Date).
    /// </summary>
    public static string? FindBestColumnMatch(string placeholder, IReadOnlyList<string> columns, int fallbackIndex)
    {
        if (columns.Count == 0) return null;

        // 1. Exact match
        var exact = columns.FirstOrDefault(c => c.Equals(placeholder, StringComparison.OrdinalIgnoreCase));
        if (exact is not null) return exact;

        // 2. Normalized containment match (strip "Column", "Col", "_", spaces)
        var normPlaceholder = NormalizeName(placeholder);
        if (!string.IsNullOrEmpty(normPlaceholder))
        {
            var exactNorm = columns.FirstOrDefault(c => NormalizeName(c).Equals(normPlaceholder, StringComparison.OrdinalIgnoreCase));
            if (exactNorm is not null) return exactNorm;

            var endsWithMatch = columns.FirstOrDefault(c => NormalizeName(c).EndsWith(normPlaceholder, StringComparison.OrdinalIgnoreCase));
            if (endsWithMatch is not null) return endsWithMatch;

            var containsMatch = columns.FirstOrDefault(c => NormalizeName(c).Contains(normPlaceholder, StringComparison.OrdinalIgnoreCase));
            if (containsMatch is not null) return containsMatch;
        }

        // 3. Fallback by index
        return columns[fallbackIndex % columns.Count];
    }

    private static string NormalizeName(string name)
    {
        var cleaned = name.Replace("_", string.Empty).Replace(" ", string.Empty).Trim();
        if (cleaned.EndsWith("Column", StringComparison.OrdinalIgnoreCase) && cleaned.Length > 6)
            cleaned = cleaned[..^6];
        else if (cleaned.EndsWith("Col", StringComparison.OrdinalIgnoreCase) && cleaned.Length > 3)
            cleaned = cleaned[..^3];
        if (cleaned.StartsWith("RPA", StringComparison.OrdinalIgnoreCase) && cleaned.Length > 3)
            cleaned = cleaned[3..];
        return cleaned;
    }
}
