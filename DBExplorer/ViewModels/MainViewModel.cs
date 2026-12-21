using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DBExplorer.Models;
using DBExplorer.Services;

namespace DBExplorer.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly ConfigService _configService;
    private readonly FileScannerService _scannerService;
    private readonly AccessDatabaseService _databaseService;
    private readonly DashboardAggregationService _dashboardService;

    private List<FileTreeNode> _allRootNodes = [];
    private CancellationTokenSource? _scanCts;
    private CancellationTokenSource? _loadDbCts;
    private CancellationTokenSource? _dashboardCts;

    [ObservableProperty]
    private AppConfig _config;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private bool _isScanning;

    [ObservableProperty]
    private bool _isLoadingDatabase;

    [ObservableProperty]
    private bool _isRunningAllQueries;

    [ObservableProperty]
    private int _discoveredDatabaseCount;

    [ObservableProperty]
    private string _statusMessage = "Ready";

    [ObservableProperty]
    private string? _errorBanner;

    [ObservableProperty]
    private DatabaseFileInfo? _selectedDatabase;

    [ObservableProperty]
    private TableInfo? _selectedTable;

    [ObservableProperty]
    private string _tableSearchText = string.Empty;

    [ObservableProperty]
    private QueryRunnerViewModel? _activeQueryRunner;

    [ObservableProperty]
    private DateTime _targetDate = DateTime.Today;

    [ObservableProperty]
    private bool _isDashboardMode;

    [ObservableProperty]
    private string _currentProcessName = string.Empty;

    [ObservableProperty]
    private bool _currentIncludeInDashboard = true;

    public DashboardViewModel Dashboard { get; } = new();
    public ObservableCollection<FileTreeNode> TreeNodes { get; } = [];
    public ObservableCollection<TableInfo> FilteredTables { get; } = [];
    public ObservableCollection<QueryRunnerViewModel> QueryRunners { get; } = [];
    public ObservableCollection<DatabaseProfile> SavedProfiles { get; } = [];

    public bool HasSelectedDatabase => SelectedDatabase is not null;
    public bool HasSelectedTable => SelectedTable is not null;
    public bool HasScanFolderConfigured => !string.IsNullOrWhiteSpace(Config.ScanRootFolder) && Directory.Exists(Config.ScanRootFolder);
    public string ScanFolderDisplay => string.IsNullOrWhiteSpace(Config.ScanRootFolder)
        ? "No folder configured"
        : Config.ScanRootFolder;

    public event Action? OpenConfigRequested;

    public MainViewModel()
        : this(new ConfigService(), new FileScannerService(), new AccessDatabaseService())
    {
    }

    public MainViewModel(
        ConfigService configService,
        FileScannerService scannerService,
        AccessDatabaseService databaseService)
    {
        _configService = configService;
        _scannerService = scannerService;
        _databaseService = databaseService;
        _dashboardService = new DashboardAggregationService(databaseService);
        _config = _configService.Load();

        RefreshSavedProfilesCollection();
        InitializeQueryRunners();
    }

    public async Task InitializeAsync()
    {
        if (HasScanFolderConfigured)
        {
            await ScanFolderAsync();
        }
        else
        {
            StatusMessage = "Configure a main scan folder in Settings to discover .accdb files.";
        }
    }

    private void InitializeQueryRunners()
    {
        QueryRunners.Clear();
        var templates = Config.QueryTemplates.Count > 0
            ? Config.QueryTemplates
            : AppConfig.CreateDefaultTemplates();

        for (int i = 0; i < templates.Count; i++)
        {
            var runner = new QueryRunnerViewModel(
                i + 1,
                templates[i],
                _databaseService,
                () => SelectedDatabase?.FullPath,
                () => Config.PreferredProvider,
                () => TargetDate,
                started => ActiveQueryRunner = started);

            QueryRunners.Add(runner);
        }

        ActiveQueryRunner = QueryRunners.FirstOrDefault();
    }

    public async Task ApplyConfigAsync(AppConfig updatedConfig)
    {
        var folderChanged = !string.Equals(Config.ScanRootFolder, updatedConfig.ScanRootFolder, StringComparison.OrdinalIgnoreCase)
                            || Config.IncludeSubfolders != updatedConfig.IncludeSubfolders;

        // Preserve saved per-database profiles when saving from ConfigWindow
        updatedConfig.DatabaseProfiles = Config.DatabaseProfiles;

        Config = updatedConfig;
        _configService.Save(updatedConfig);
        RefreshSavedProfilesCollection();

        OnPropertyChanged(nameof(HasScanFolderConfigured));
        OnPropertyChanged(nameof(ScanFolderDisplay));

        // Update templates on existing runners while preserving table bindings
        var cols = SelectedTable?.Columns.Select(c => c.Name).ToList() ?? [];
        if (QueryRunners.Count == updatedConfig.QueryTemplates.Count)
        {
            for (int i = 0; i < updatedConfig.QueryTemplates.Count; i++)
            {
                QueryRunners[i].UpdateTemplate(updatedConfig.QueryTemplates[i], cols, SelectedTable?.Name);
            }
        }
        else
        {
            InitializeQueryRunners();
            foreach (var runner in QueryRunners)
            {
                runner.BindToTable(SelectedTable?.Name, cols);
            }
        }

        if (folderChanged && HasScanFolderConfigured)
        {
            await ScanFolderAsync();
        }
        else
        {
            StatusMessage = "Configuration saved.";
        }
    }

    partial void OnSearchTextChanged(string value) => ApplyTreeFilter();

    partial void OnTableSearchTextChanged(string value) => ApplyTableFilter();

    partial void OnTargetDateChanged(DateTime value)
    {
        foreach (var runner in QueryRunners)
        {
            runner.RefreshResolvedSql();
        }
    }

    [RelayCommand]
    private void SetTargetDateToday() => TargetDate = DateTime.Today;

    [RelayCommand]
    private void SwitchToExplorerMode() => IsDashboardMode = false;

    [RelayCommand]
    private async Task SwitchToDashboardModeAsync()
    {
        IsDashboardMode = true;
        if (!Dashboard.HasSnapshot)
        {
            await GenerateDashboardAsync();
        }
    }

    private bool CanSaveCurrentProfile() => SelectedDatabase is not null && SelectedTable is not null;

    [RelayCommand(CanExecute = nameof(CanSaveCurrentProfile))]
    private void SaveCurrentDatabaseProfile()
    {
        if (SelectedDatabase is null || SelectedTable is null)
            return;

        var existing = Config.DatabaseProfiles.FirstOrDefault(p =>
            p.DatabasePath.Equals(SelectedDatabase.FullPath, StringComparison.OrdinalIgnoreCase));

        var mappings = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var runner in QueryRunners)
        {
            mappings[runner.Template.Id] = runner.GetCurrentColumnMappings();
        }

        if (existing is null)
        {
            Config.DatabaseProfiles.Add(new DatabaseProfile
            {
                DatabasePath = SelectedDatabase.FullPath,
                ProcessName = string.IsNullOrWhiteSpace(CurrentProcessName)
                    ? DatabaseProfile.DeriveProcessName(SelectedDatabase.FullPath)
                    : CurrentProcessName.Trim(),
                MainTableName = SelectedTable.Name,
                IncludeInDashboard = CurrentIncludeInDashboard,
                QueryColumnMappings = mappings
            });
        }
        else
        {
            existing.ProcessName = string.IsNullOrWhiteSpace(CurrentProcessName)
                ? DatabaseProfile.DeriveProcessName(SelectedDatabase.FullPath)
                : CurrentProcessName.Trim();
            existing.MainTableName = SelectedTable.Name;
            existing.IncludeInDashboard = CurrentIncludeInDashboard;
            existing.QueryColumnMappings = mappings;
        }

        _configService.Save(Config);
        RefreshSavedProfilesCollection();
        StatusMessage = $"Saved dashboard profile for '{CurrentProcessName}' (table [{SelectedTable.Name}]).";
    }

    [RelayCommand]
    public async Task GenerateDashboardAsync()
    {
        _dashboardCts?.Cancel();
        _dashboardCts = new CancellationTokenSource();
        var ct = _dashboardCts.Token;

        IsDashboardMode = true;
        ErrorBanner = null;

        var dbPaths = CollectAllDatabasePaths(_allRootNodes);
        if (dbPaths.Count == 0 && Config.DatabaseProfiles.Count == 0)
        {
            StatusMessage = "No .accdb databases discovered yet. Configure a scan folder first.";
            return;
        }

        Dashboard.IsGenerating = true;
        Dashboard.ProgressText = $"Scanning and executing 3 template queries across {dbPaths.Count} database(s)...";
        StatusMessage = Dashboard.ProgressText;

        try
        {
            var progress = new Progress<string>(msg =>
            {
                Dashboard.ProgressText = msg;
                StatusMessage = msg;
            });

            var snapshot = await _dashboardService.GenerateDashboardAsync(
                Config, dbPaths, TargetDate, progress, ct);

            Dashboard.LoadSnapshot(snapshot);
            StatusMessage =
                $"Dashboard generated for {TargetDate:yyyy-MM-dd} — {snapshot.DistinctBotCount} Bots | {snapshot.DistinctVmCount} VMs | Success Rate {snapshot.OverallSuccessRate:0.0}%.";
        }
        catch (OperationCanceledException)
        {
            // Superseded
        }
        catch (Exception ex)
        {
            ErrorBanner = $"Dashboard generation failed: {ex.Message}";
            StatusMessage = "Dashboard generation error.";
        }
        finally
        {
            Dashboard.IsGenerating = false;
        }
    }

    private void RefreshSavedProfilesCollection()
    {
        SavedProfiles.Clear();
        foreach (var p in Config.DatabaseProfiles.OrderBy(p => p.ProcessName, StringComparer.OrdinalIgnoreCase))
        {
            SavedProfiles.Add(p);
        }
    }

    private static List<string> CollectAllDatabasePaths(IEnumerable<FileTreeNode> nodes)
    {
        var list = new List<string>();
        void Walk(FileTreeNode n)
        {
            if (!n.IsFolder && !string.IsNullOrWhiteSpace(n.FullPath))
                list.Add(n.FullPath);
            foreach (var c in n.Children) Walk(c);
        }
        foreach (var root in nodes) Walk(root);
        return list;
    }

    partial void OnSelectedDatabaseChanged(DatabaseFileInfo? value)
    {
        OnPropertyChanged(nameof(HasSelectedDatabase));
        TableSearchText = string.Empty;
        ApplyTableFilter();

        if (value is null)
        {
            CurrentProcessName = string.Empty;
            CurrentIncludeInDashboard = true;
            SelectedTable = null;
            return;
        }

        var profile = Config.DatabaseProfiles.FirstOrDefault(p =>
            p.DatabasePath.Equals(value.FullPath, StringComparison.OrdinalIgnoreCase));

        CurrentProcessName = !string.IsNullOrWhiteSpace(profile?.ProcessName)
            ? profile.ProcessName
            : DatabaseProfile.DeriveProcessName(value.FullPath);
        CurrentIncludeInDashboard = profile?.IncludeInDashboard ?? true;

        TableInfo? preferredTable = null;
        if (!string.IsNullOrWhiteSpace(profile?.MainTableName))
        {
            preferredTable = FilteredTables.FirstOrDefault(t =>
                t.Name.Equals(profile.MainTableName, StringComparison.OrdinalIgnoreCase));
        }
        preferredTable ??= FilteredTables.FirstOrDefault(t =>
            t.Columns.Any(c => c.Name.Equals("RPA_ID", StringComparison.OrdinalIgnoreCase)))
            ?? FilteredTables.FirstOrDefault();

        SelectedTable = preferredTable;

        // Apply saved column mappings if a profile exists
        if (profile is not null)
        {
            foreach (var runner in QueryRunners)
            {
                if (profile.QueryColumnMappings.TryGetValue(runner.Template.Id, out var savedMap))
                {
                    runner.ApplySavedColumnMappings(savedMap);
                }
            }
        }

        SaveCurrentDatabaseProfileCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedTableChanged(TableInfo? value)
    {
        OnPropertyChanged(nameof(HasSelectedTable));
        var colNames = value?.Columns.Select(c => c.Name).ToList() ?? [];
        foreach (var runner in QueryRunners)
        {
            runner.BindToTable(value?.Name, colNames);
        }
        RunAllQueriesCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void OpenConfig() => OpenConfigRequested?.Invoke();

    [RelayCommand]
    public async Task ScanFolderAsync()
    {
        _scanCts?.Cancel();
        _scanCts = new CancellationTokenSource();
        var ct = _scanCts.Token;

        ErrorBanner = null;

        if (!HasScanFolderConfigured)
        {
            TreeNodes.Clear();
            _allRootNodes = [];
            DiscoveredDatabaseCount = 0;
            StatusMessage = "Please select a valid scan folder in Configuration.";
            return;
        }

        IsScanning = true;
        StatusMessage = $"Scanning '{Config.ScanRootFolder}' for .accdb files...";

        try
        {
            var result = await _scannerService.ScanAsync(Config.ScanRootFolder, Config.IncludeSubfolders, ct);
            _allRootNodes = result.RootNodes;
            DiscoveredDatabaseCount = result.TotalDatabases;
            ApplyTreeFilter();

            StatusMessage = result.TotalDatabases == 0
                ? $"No .accdb files found in '{Config.ScanRootFolder}'."
                : $"Found {result.TotalDatabases} database{(result.TotalDatabases == 1 ? "" : "s")}" +
                  (result.Warnings.Count > 0 ? $" ({result.Warnings.Count} folder warning(s))" : ".");
        }
        catch (OperationCanceledException)
        {
            // Superseded by newer scan
        }
        catch (Exception ex)
        {
            ErrorBanner = $"Scan failed: {ex.Message}";
            StatusMessage = "Scan error.";
        }
        finally
        {
            IsScanning = false;
        }
    }

    public async Task SelectTreeNodeAsync(FileTreeNode? node)
    {
        if (node is null || node.IsFolder)
            return;

        _loadDbCts?.Cancel();
        _loadDbCts = new CancellationTokenSource();
        var ct = _loadDbCts.Token;

        ErrorBanner = null;
        IsLoadingDatabase = true;
        StatusMessage = $"Loading '{node.Name}'...";

        try
        {
            var dbInfo = await _databaseService.LoadDatabaseInfoAsync(node.FullPath, Config.PreferredProvider, ct);
            SelectedDatabase = dbInfo;
            StatusMessage = $"Loaded '{dbInfo.FileName}' — {dbInfo.TableCount} table{(dbInfo.TableCount == 1 ? "" : "s")} ({dbInfo.ProviderUsed}).";
        }
        catch (OperationCanceledException)
        {
            // Superseded
        }
        catch (Exception ex)
        {
            SelectedDatabase = null;
            ErrorBanner = ex.Message;
            StatusMessage = $"Failed to open '{node.Name}'.";
        }
        finally
        {
            IsLoadingDatabase = false;
        }
    }

    private bool CanRunAllQueries() =>
        !IsRunningAllQueries &&
        SelectedDatabase is not null &&
        SelectedTable is not null &&
        QueryRunners.Count > 0;

    [RelayCommand(CanExecute = nameof(CanRunAllQueries))]
    private async Task RunAllQueriesAsync()
    {
        if (SelectedDatabase is null || SelectedTable is null)
            return;

        IsRunningAllQueries = true;
        ErrorBanner = null;
        StatusMessage = $"Running all {QueryRunners.Count} template queries on [{SelectedTable.Name}]...";

        try
        {
            int succeeded = 0;
            foreach (var runner in QueryRunners)
            {
                await runner.RunQueryAsync();
                if (!runner.HasError) succeeded++;
            }

            ActiveQueryRunner ??= QueryRunners.FirstOrDefault();
            StatusMessage = $"Completed {succeeded}/{QueryRunners.Count} queries on [{SelectedTable.Name}].";
        }
        finally
        {
            IsRunningAllQueries = false;
            RunAllQueriesCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand]
    private void DismissError() => ErrorBanner = null;

    private void ApplyTreeFilter()
    {
        TreeNodes.Clear();
        foreach (var node in FileScannerService.FilterTree(_allRootNodes, SearchText))
        {
            TreeNodes.Add(node);
        }
    }

    private void ApplyTableFilter()
    {
        FilteredTables.Clear();
        if (SelectedDatabase is null) return;

        var query = TableSearchText?.Trim();
        var matches = string.IsNullOrWhiteSpace(query)
            ? SelectedDatabase.Tables
            : SelectedDatabase.Tables.Where(t => t.Name.Contains(query, StringComparison.OrdinalIgnoreCase));

        foreach (var table in matches)
        {
            FilteredTables.Add(table);
        }
    }
}
