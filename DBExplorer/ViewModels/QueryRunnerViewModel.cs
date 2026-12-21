using System.Collections.ObjectModel;
using System.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DBExplorer.Models;
using DBExplorer.Services;
using Microsoft.Win32;

namespace DBExplorer.ViewModels;

public partial class ColumnMappingViewModel : ObservableObject
{
    public string PlaceholderName { get; }
    public ObservableCollection<string> AvailableColumns { get; }

    [ObservableProperty]
    private string? _selectedColumn;

    private readonly Action _onMappingChanged;

    public ColumnMappingViewModel(
        string placeholderName,
        IEnumerable<string> availableColumns,
        string? initialSelection,
        Action onMappingChanged)
    {
        PlaceholderName = placeholderName;
        AvailableColumns = new ObservableCollection<string>(availableColumns);
        _onMappingChanged = onMappingChanged;
        _selectedColumn = initialSelection;
    }

    partial void OnSelectedColumnChanged(string? value) => _onMappingChanged();
}

public partial class QueryRunnerViewModel : ObservableObject
{
    private readonly AccessDatabaseService _dbService;
    private readonly Func<string?> _getCurrentDbPath;
    private readonly Func<string> _getPreferredProvider;
    private readonly Func<DateTime> _getTargetDate;
    private readonly Action<QueryRunnerViewModel>? _onRunStarted;

    [ObservableProperty]
    private QueryTemplate _template;

    [ObservableProperty]
    private string? _currentTableName;

    [ObservableProperty]
    private string _resolvedSql = string.Empty;

    [ObservableProperty]
    private bool _isRunning;

    [ObservableProperty]
    private DataView? _resultView;

    [ObservableProperty]
    private int _rowCount;

    [ObservableProperty]
    private long _elapsedMs;

    [ObservableProperty]
    private bool _hasExecuted;

    [ObservableProperty]
    private bool _hasError;

    [ObservableProperty]
    private string? _errorMessage;

    private DataTable? _lastDataTable;

    public ObservableCollection<ColumnMappingViewModel> ColumnMappings { get; } = [];

    public int Index { get; }
    public string ShortTabTitle => $"Query {Index}";
    public string TabBadge => HasError
        ? "Error"
        : HasExecuted
            ? $"{RowCount:N0} rows"
            : "Ready";

    public bool HasMappings => ColumnMappings.Count > 0;
    public bool CanExport => _lastDataTable is not null && _lastDataTable.Rows.Count > 0;

    public QueryRunnerViewModel(
        int index,
        QueryTemplate template,
        AccessDatabaseService dbService,
        Func<string?> getCurrentDbPath,
        Func<string> getPreferredProvider,
        Func<DateTime> getTargetDate,
        Action<QueryRunnerViewModel>? onRunStarted = null)
    {
        Index = index;
        _template = template;
        _dbService = dbService;
        _getCurrentDbPath = getCurrentDbPath;
        _getPreferredProvider = getPreferredProvider;
        _getTargetDate = getTargetDate;
        _onRunStarted = onRunStarted;
    }

    public void UpdateTemplate(QueryTemplate newTemplate, IReadOnlyList<string> columns, string? tableName)
    {
        Template = newTemplate;
        BindToTable(tableName, columns);
    }

    public void BindToTable(string? tableName, IReadOnlyList<string> columns)
    {
        CurrentTableName = tableName;
        var previousSelections = ColumnMappings.ToDictionary(
            m => m.PlaceholderName,
            m => m.SelectedColumn,
            StringComparer.OrdinalIgnoreCase);

        ColumnMappings.Clear();
        ClearResults();

        var placeholders = QueryTemplateEngine.ExtractColumnPlaceholders(Template.SqlTemplate);
        for (int i = 0; i < placeholders.Count; i++)
        {
            var placeholder = placeholders[i];
            string? initial = null;

            if (previousSelections.TryGetValue(placeholder, out var prev) &&
                prev is not null &&
                columns.Contains(prev, StringComparer.OrdinalIgnoreCase))
            {
                initial = columns.First(c => c.Equals(prev, StringComparison.OrdinalIgnoreCase));
            }
            else if (columns.Count > 0)
            {
                initial = QueryTemplateEngine.FindBestColumnMatch(placeholder, columns, i);
            }

            ColumnMappings.Add(new ColumnMappingViewModel(placeholder, columns, initial, RebuildSql));
        }

        OnPropertyChanged(nameof(HasMappings));
        RebuildSql();
        RunQueryCommand.NotifyCanExecuteChanged();
    }

    public void ClearResults()
    {
        _lastDataTable = null;
        ResultView = null;
        RowCount = 0;
        ElapsedMs = 0;
        HasExecuted = false;
        HasError = false;
        ErrorMessage = null;
        OnPropertyChanged(nameof(TabBadge));
        OnPropertyChanged(nameof(CanExport));
        ExportCsvCommand.NotifyCanExecuteChanged();
    }

    public void RefreshResolvedSql() => RebuildSql();

    public Dictionary<string, string> GetCurrentColumnMappings()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in ColumnMappings)
        {
            if (!string.IsNullOrWhiteSpace(m.SelectedColumn))
            {
                map[m.PlaceholderName] = m.SelectedColumn;
            }
        }
        return map;
    }

    public void ApplySavedColumnMappings(IReadOnlyDictionary<string, string> savedMap)
    {
        foreach (var m in ColumnMappings)
        {
            if (savedMap.TryGetValue(m.PlaceholderName, out var savedCol) &&
                m.AvailableColumns.Contains(savedCol, StringComparer.OrdinalIgnoreCase))
            {
                m.SelectedColumn = m.AvailableColumns.First(c => c.Equals(savedCol, StringComparison.OrdinalIgnoreCase));
            }
        }
        RebuildSql();
    }

    private void RebuildSql()
    {
        if (string.IsNullOrWhiteSpace(CurrentTableName))
        {
            ResolvedSql = Template.SqlTemplate;
            return;
        }

        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in ColumnMappings)
        {
            if (!string.IsNullOrWhiteSpace(m.SelectedColumn))
            {
                map[m.PlaceholderName] = m.SelectedColumn;
            }
        }

        ResolvedSql = QueryTemplateEngine.BuildSql(Template.SqlTemplate, CurrentTableName, map, _getTargetDate());
        RunQueryCommand.NotifyCanExecuteChanged();
    }

    private bool CanRunQuery() =>
        !IsRunning &&
        !string.IsNullOrWhiteSpace(_getCurrentDbPath()) &&
        !string.IsNullOrWhiteSpace(CurrentTableName) &&
        ColumnMappings.All(m => !string.IsNullOrWhiteSpace(m.SelectedColumn));

    [RelayCommand(CanExecute = nameof(CanRunQuery))]
    public async Task RunQueryAsync(CancellationToken cancellationToken = default)
    {
        var dbPath = _getCurrentDbPath();
        if (string.IsNullOrWhiteSpace(dbPath) || string.IsNullOrWhiteSpace(CurrentTableName))
            return;

        RebuildSql();
        IsRunning = true;
        HasError = false;
        ErrorMessage = null;
        _onRunStarted?.Invoke(this);

        try
        {
            var result = await _dbService.ExecuteQueryAsync(
                dbPath,
                _getPreferredProvider(),
                ResolvedSql,
                cancellationToken);

            HasExecuted = true;
            ElapsedMs = result.ElapsedMs;

            if (result.Success && result.Data is not null)
            {
                _lastDataTable = result.Data;
                ResultView = result.Data.DefaultView;
                RowCount = result.RowCount;
                HasError = false;
                ErrorMessage = null;
            }
            else
            {
                _lastDataTable = null;
                ResultView = null;
                RowCount = 0;
                HasError = true;
                ErrorMessage = result.ErrorMessage ?? "Query execution failed.";
            }
        }
        catch (OperationCanceledException)
        {
            HasError = true;
            ErrorMessage = "Query cancelled.";
        }
        finally
        {
            IsRunning = false;
            OnPropertyChanged(nameof(TabBadge));
            OnPropertyChanged(nameof(CanExport));
            RunQueryCommand.NotifyCanExecuteChanged();
            ExportCsvCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportCsvAsync()
    {
        if (_lastDataTable is null) return;

        var safeTable = string.Join("_", (CurrentTableName ?? "Query").Split(System.IO.Path.GetInvalidFileNameChars()));
        var dialog = new SaveFileDialog
        {
            Title = $"Export {Template.Name} Results",
            Filter = "CSV Files (*.csv)|*.csv|All Files (*.*)|*.*",
            FileName = $"{safeTable}_Query{Index}.csv"
        };

        if (dialog.ShowDialog() == true)
        {
            await AccessDatabaseService.ExportDataTableToCsvAsync(_lastDataTable, dialog.FileName);
        }
    }
}
