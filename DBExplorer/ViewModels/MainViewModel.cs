using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DBExplorer.Models;
using DBExplorer.Services;
<<<<<<< HEAD
using Microsoft.Win32;
=======
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee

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
<<<<<<< HEAD
    private bool _suppressCheckPersistence;
=======
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee

    [ObservableProperty]
    private AppConfig _config;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
<<<<<<< HEAD
    private bool _showSelectedOnly;

    [ObservableProperty]
    private bool _isScanning;

    [ObservableProperty]
    private string _scanProgressText = string.Empty;

    [ObservableProperty]
=======
    private bool _isScanning;

    [ObservableProperty]
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee
    private bool _isLoadingDatabase;

    [ObservableProperty]
    private bool _isRunningAllQueries;

    [ObservableProperty]
    private int _discoveredDatabaseCount;

    [ObservableProperty]
<<<<<<< HEAD
    private int _selectedDatabaseCount;

    [ObservableProperty]
=======
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee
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

<<<<<<< HEAD
    public string SelectionSummaryBadge => DiscoveredDatabaseCount == 0
        ? "0 DB"
        : $"{SelectedDatabaseCount}/{DiscoveredDatabaseCount} DB";

=======
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee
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
<<<<<<< HEAD
        // Cache-first startup: if we already scanned this folder previously, load instantaneously without rescanning!
        if (HasValidCacheForCurrentFolder())
        {
            LoadTreeFromCache();
            var lastStamp = Config.LastScannedAt is { } dt ? dt.ToString("yyyy-MM-dd HH:mm") : "previous session";
            StatusMessage = $"Loaded {DiscoveredDatabaseCount} cached database(s) ({SelectedDatabaseCount} selected) from {lastStamp}. Click ↻ to rescan.";

            // Automatically reopen the previously selected .accdb file if available
            await TryRestoreLastSelectedDatabaseAsync();
            return;
        }

        if (HasScanFolderConfigured)
        {
            await ScanFolderAsync();
            await TryRestoreLastSelectedDatabaseAsync();
        }
        else
        {
            StatusMessage = "Configure a main scan folder in Settings (or click + File to open an .accdb directly).";
        }
    }

    private bool HasValidCacheForCurrentFolder()
    {
        if (Config.CachedDatabases is null || Config.CachedDatabases.Count == 0)
            return false;

        var currentRoot = NormalizeFolder(Config.ScanRootFolder);
        var cachedRoot = NormalizeFolder(Config.LastScannedFolder);

        // Valid if same folder (or if user only added individual files without a folder)
        return string.Equals(currentRoot, cachedRoot, StringComparison.OrdinalIgnoreCase);
    }

    private void LoadTreeFromCache()
    {
        _allRootNodes = FileScannerService.BuildTreeFromEntries(
            Config.ScanRootFolder,
            Config.CachedDatabases,
            OnNodeCheckedChanged);

        RecalculateCounts();
        ApplyTreeFilter();
    }

    private async Task TryRestoreLastSelectedDatabaseAsync()
    {
        var lastPath = Config.LastSelectedDatabasePath;
        if (string.IsNullOrWhiteSpace(lastPath) || !File.Exists(lastPath))
            return;

        var node = FindNodeByPath(_allRootNodes, lastPath);
        if (node is not null)
        {
            node.IsSelected = true;
            await SelectTreeNodeAsync(node);
=======
        if (HasScanFolderConfigured)
        {
            await ScanFolderAsync();
        }
        else
        {
            StatusMessage = "Configure a main scan folder in Settings to discover .accdb files.";
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee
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
<<<<<<< HEAD
        var folderChanged = !string.Equals(NormalizeFolder(Config.ScanRootFolder), NormalizeFolder(updatedConfig.ScanRootFolder), StringComparison.OrdinalIgnoreCase)
                            || Config.IncludeSubfolders != updatedConfig.IncludeSubfolders;

        // Preserve saved per-database profiles & cache state when saving from ConfigWindow
        updatedConfig.DatabaseProfiles = Config.DatabaseProfiles;
        if (!folderChanged)
        {
            updatedConfig.CachedDatabases = Config.CachedDatabases;
            updatedConfig.LastScannedFolder = Config.LastScannedFolder;
            updatedConfig.LastScannedAt = Config.LastScannedAt;
            updatedConfig.LastSelectedDatabasePath = Config.LastSelectedDatabasePath;
        }
=======
        var folderChanged = !string.Equals(Config.ScanRootFolder, updatedConfig.ScanRootFolder, StringComparison.OrdinalIgnoreCase)
                            || Config.IncludeSubfolders != updatedConfig.IncludeSubfolders;

        // Preserve saved per-database profiles when saving from ConfigWindow
        updatedConfig.DatabaseProfiles = Config.DatabaseProfiles;
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee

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

<<<<<<< HEAD
    partial void OnShowSelectedOnlyChanged(bool value) => ApplyTreeFilter();

=======
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee
    partial void OnTableSearchTextChanged(string value) => ApplyTableFilter();

    partial void OnTargetDateChanged(DateTime value)
    {
        foreach (var runner in QueryRunners)
        {
            runner.RefreshResolvedSql();
        }
    }

<<<<<<< HEAD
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

        var cachedEntry = Config.CachedDatabases.FirstOrDefault(c =>
            c.FullPath.Equals(value.FullPath, StringComparison.OrdinalIgnoreCase));

        CurrentProcessName = !string.IsNullOrWhiteSpace(profile?.ProcessName)
            ? profile.ProcessName
            : DatabaseProfile.DeriveProcessName(value.FullPath);
        CurrentIncludeInDashboard = cachedEntry?.IsSelected ?? profile?.IncludeInDashboard ?? true;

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
        KeepOnlyCurrentDatabaseCommand.NotifyCanExecuteChanged();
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
        SaveCurrentDatabaseProfileCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void OpenConfig() => OpenConfigRequested?.Invoke();

    [RelayCommand]
    private void CancelScan()
    {
        _scanCts?.Cancel();
        ScanProgressText = "Cancelling scan...";
    }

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
            RecalculateCounts();
            StatusMessage = "Please select a valid scan folder in Configuration.";
            return;
        }

        IsScanning = true;
        ScanProgressText = "Starting fast scan...";
        StatusMessage = $"Scanning '{Config.ScanRootFolder}' for .accdb files...";

        // Preserve any previous user checked/ignored choices across rescans
        var prevSelections = Config.CachedDatabases
            .Where(c => !string.IsNullOrWhiteSpace(c.FullPath))
            .ToDictionary(c => c.FullPath, c => c.IsSelected, StringComparer.OrdinalIgnoreCase);

        try
        {
            var progress = new Progress<FileScannerService.ScanProgress>(p =>
            {
                ScanProgressText = p.UsedWindowsSearch
                    ? $"Windows Search Index: found {p.DatabasesFound} .accdb"
                    : $"Scanned {p.FoldersScanned:N0} folders • {p.DatabasesFound} .accdb found";
                StatusMessage = ScanProgressText;
            });

            var result = await _scannerService.ScanAsync(
                Config.ScanRootFolder,
                Config.IncludeSubfolders,
                prevSelections,
                progress,
                OnNodeCheckedChanged,
                ct);

            _allRootNodes = result.RootNodes;

            // Persist scan cache so next app launch is instant with zero rescanning
            Config.CachedDatabases = result.Entries;
            Config.LastScannedFolder = NormalizeFolder(Config.ScanRootFolder);
            Config.LastScannedAt = DateTime.Now;
            _configService.Save(Config);

            RecalculateCounts();
            ApplyTreeFilter();

            var modeTag = result.UsedWindowsSearch ? "via Windows Search Index" : "via parallel scan";
            var sec = result.ElapsedMs / 1000.0;
            StatusMessage = result.TotalDatabases == 0
                ? $"No .accdb files found in '{Config.ScanRootFolder}' ({sec:0.0}s)."
                : $"Found {result.TotalDatabases} database{(result.TotalDatabases == 1 ? "" : "s")} ({SelectedDatabaseCount} selected) in {sec:0.0}s {modeTag}.";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Folder scan cancelled.";
        }
        catch (Exception ex)
        {
            ErrorBanner = $"Scan failed: {ex.Message}";
            StatusMessage = "Scan error.";
        }
        finally
        {
            IsScanning = false;
            ScanProgressText = string.Empty;
        }
    }

    [RelayCommand]
    private async Task AddDatabaseFileAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select Access Database (.accdb) File",
            Filter = "Access Databases (*.accdb)|*.accdb|All Files (*.*)|*.*",
            Multiselect = true
        };

        if (dialog.ShowDialog() != true || dialog.FileNames.Length == 0)
            return;

        string? lastAdded = null;
        foreach (var filePath in dialog.FileNames)
        {
            var existing = Config.CachedDatabases.FirstOrDefault(c =>
                c.FullPath.Equals(filePath, StringComparison.OrdinalIgnoreCase));

            if (existing is null)
            {
                var fi = new FileInfo(filePath);
                Config.CachedDatabases.Add(new CachedDatabaseEntry
                {
                    FullPath = filePath,
                    FileSizeBytes = fi.Exists ? fi.Length : 0,
                    IsSelected = true
                });
            }
            else
            {
                existing.IsSelected = true;
            }
            lastAdded = filePath;
        }

        if (string.IsNullOrWhiteSpace(Config.LastScannedFolder))
        {
            Config.LastScannedFolder = NormalizeFolder(Config.ScanRootFolder);
        }
        Config.LastScannedAt = DateTime.Now;
        _configService.Save(Config);

        LoadTreeFromCache();

        if (lastAdded is not null)
        {
            var node = FindNodeByPath(_allRootNodes, lastAdded);
            if (node is not null)
            {
                node.IsSelected = true;
                await SelectTreeNodeAsync(node);
            }
        }
    }

    [RelayCommand]
    private void SelectAllDatabases() => SetAllNodesChecked(true);

    [RelayCommand]
    private void UnselectAllDatabases() => SetAllNodesChecked(false);

    private bool CanKeepOnlyCurrent() => SelectedDatabase is not null;

    [RelayCommand(CanExecute = nameof(CanKeepOnlyCurrent))]
    private void KeepOnlyCurrentDatabase()
    {
        if (SelectedDatabase is null) return;
        var keepPath = SelectedDatabase.FullPath;

        _suppressCheckPersistence = true;
        try
        {
            foreach (var node in EnumerateDatabaseNodes(_allRootNodes))
            {
                node.IsChecked = node.FullPath.Equals(keepPath, StringComparison.OrdinalIgnoreCase);
            }
        }
        finally
        {
            _suppressCheckPersistence = false;
        }

        SyncCheckedStateToConfig();
        CurrentIncludeInDashboard = true;
        StatusMessage = $"Selected only '{SelectedDatabase.FileName}'; all other databases are ignored.";
    }

    private void SetAllNodesChecked(bool isChecked)
    {
        _suppressCheckPersistence = true;
        try
        {
            foreach (var node in EnumerateDatabaseNodes(_allRootNodes))
            {
                node.IsChecked = isChecked;
            }
        }
        finally
        {
            _suppressCheckPersistence = false;
        }

        SyncCheckedStateToConfig();
        StatusMessage = isChecked
            ? $"Selected all {DiscoveredDatabaseCount} database(s)."
            : "Unselected all databases (all ignored).";
    }

    private void OnNodeCheckedChanged(FileTreeNode changedNode)
    {
        if (_suppressCheckPersistence) return;

        SyncCheckedStateToConfig();

        if (SelectedDatabase is not null &&
            changedNode.FullPath.Equals(SelectedDatabase.FullPath, StringComparison.OrdinalIgnoreCase))
        {
            CurrentIncludeInDashboard = changedNode.IsChecked;
        }

        if (ShowSelectedOnly)
        {
            ApplyTreeFilter();
        }
    }

    private void SyncCheckedStateToConfig()
    {
        var stateByPath = EnumerateDatabaseNodes(_allRootNodes)
            .ToDictionary(n => n.FullPath, n => n.IsChecked, StringComparer.OrdinalIgnoreCase);

        foreach (var entry in Config.CachedDatabases)
        {
            if (stateByPath.TryGetValue(entry.FullPath, out var isSelected))
                entry.IsSelected = isSelected;
        }

        foreach (var profile in Config.DatabaseProfiles)
        {
            if (stateByPath.TryGetValue(profile.DatabasePath, out var isSelected))
                profile.IncludeInDashboard = isSelected;
        }

        _configService.Save(Config);
        RecalculateCounts();
        RefreshSavedProfilesCollection();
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

            // Remember this selected .accdb file for next launch
            if (!string.Equals(Config.LastSelectedDatabasePath, node.FullPath, StringComparison.OrdinalIgnoreCase))
            {
                Config.LastSelectedDatabasePath = node.FullPath;
                _configService.Save(Config);
            }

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

=======
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee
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

<<<<<<< HEAD
        // Also sync tree checkbox & cache entry
        var cached = Config.CachedDatabases.FirstOrDefault(c =>
            c.FullPath.Equals(SelectedDatabase.FullPath, StringComparison.OrdinalIgnoreCase));
        if (cached is not null) cached.IsSelected = CurrentIncludeInDashboard;

        var node = FindNodeByPath(_allRootNodes, SelectedDatabase.FullPath);
        if (node is not null && node.IsChecked != CurrentIncludeInDashboard)
        {
            _suppressCheckPersistence = true;
            node.IsChecked = CurrentIncludeInDashboard;
            _suppressCheckPersistence = false;
        }

        _configService.Save(Config);
        RecalculateCounts();
=======
        _configService.Save(Config);
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee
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

<<<<<<< HEAD
        // Only run on checked/selected databases — all unchecked databases are ignored!
        var selectedDbPaths = EnumerateDatabaseNodes(_allRootNodes)
            .Where(n => n.IsChecked)
            .Select(n => n.FullPath)
            .ToList();

        if (selectedDbPaths.Count == 0)
        {
            StatusMessage = "No databases are selected. Check at least one .accdb file in DB Explorer to include it in the dashboard.";
=======
        var dbPaths = CollectAllDatabasePaths(_allRootNodes);
        if (dbPaths.Count == 0 && Config.DatabaseProfiles.Count == 0)
        {
            StatusMessage = "No .accdb databases discovered yet. Configure a scan folder first.";
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee
            return;
        }

        Dashboard.IsGenerating = true;
<<<<<<< HEAD
        Dashboard.ProgressText = $"Executing 3 template queries across {selectedDbPaths.Count} selected database(s)...";
=======
        Dashboard.ProgressText = $"Scanning and executing 3 template queries across {dbPaths.Count} database(s)...";
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee
        StatusMessage = Dashboard.ProgressText;

        try
        {
            var progress = new Progress<string>(msg =>
            {
                Dashboard.ProgressText = msg;
                StatusMessage = msg;
            });

            var snapshot = await _dashboardService.GenerateDashboardAsync(
<<<<<<< HEAD
                Config, selectedDbPaths, TargetDate, progress, ct);
=======
                Config, dbPaths, TargetDate, progress, ct);
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee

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

<<<<<<< HEAD
    [RelayCommand]
    private void DismissError() => ErrorBanner = null;

    private void RecalculateCounts()
    {
        var all = EnumerateDatabaseNodes(_allRootNodes).ToList();
        DiscoveredDatabaseCount = all.Count;
        SelectedDatabaseCount = all.Count(n => n.IsChecked);
        OnPropertyChanged(nameof(SelectionSummaryBadge));
    }

=======
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee
    private void RefreshSavedProfilesCollection()
    {
        SavedProfiles.Clear();
        foreach (var p in Config.DatabaseProfiles.OrderBy(p => p.ProcessName, StringComparer.OrdinalIgnoreCase))
        {
            SavedProfiles.Add(p);
        }
    }

<<<<<<< HEAD
    private static IEnumerable<FileTreeNode> EnumerateDatabaseNodes(IEnumerable<FileTreeNode> nodes)
    {
        foreach (var node in nodes)
        {
            if (!node.IsFolder)
                yield return node;

            foreach (var child in EnumerateDatabaseNodes(node.Children))
                yield return child;
        }
    }

    private static FileTreeNode? FindNodeByPath(IEnumerable<FileTreeNode> nodes, string fullPath)
    {
        foreach (var node in EnumerateDatabaseNodes(nodes))
        {
            if (node.FullPath.Equals(fullPath, StringComparison.OrdinalIgnoreCase))
                return node;
        }
        return null;
    }

    private static string NormalizeFolder(string? folder)
        => string.IsNullOrWhiteSpace(folder)
            ? string.Empty
            : folder.Trim().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
=======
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
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee

    private void ApplyTreeFilter()
    {
        TreeNodes.Clear();
<<<<<<< HEAD
        foreach (var node in FileScannerService.FilterTree(_allRootNodes, SearchText, ShowSelectedOnly))
=======
        foreach (var node in FileScannerService.FilterTree(_allRootNodes, SearchText))
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee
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
