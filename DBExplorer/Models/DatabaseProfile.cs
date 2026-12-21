namespace DBExplorer.Models;

/// <summary>
/// Persisted per-database configuration mapping a .accdb file to its RPA Process Name,
/// selected main table, and column mappings for each of the 3 query templates.
/// </summary>
public sealed class DatabaseProfile
{
    public string DatabasePath { get; set; } = string.Empty;
    public string ProcessName { get; set; } = string.Empty;
    public string MainTableName { get; set; } = string.Empty;
    public bool IncludeInDashboard { get; set; } = true;

    /// <summary>
    /// Maps TemplateId -> (PlaceholderName -> SelectedColumnName).
    /// </summary>
    public Dictionary<string, Dictionary<string, string>> QueryColumnMappings { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public static string DeriveProcessName(string filePath)
    {
        var name = System.IO.Path.GetFileNameWithoutExtension(filePath);
        name = name.Replace("_", " ").Replace("-", " ");
        // Insert spaces before capitals in PascalCase (e.g., InvoiceProcessing -> Invoice Processing)
        var spaced = System.Text.RegularExpressions.Regex.Replace(name, @"(?<=[a-z])(?=[A-Z])", " ");
        return System.Text.RegularExpressions.Regex.Replace(spaced, @"\s+", " ").Trim();
    }
}
