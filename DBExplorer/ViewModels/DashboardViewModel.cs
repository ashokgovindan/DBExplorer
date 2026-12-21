using System.Collections.ObjectModel;
using System.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DBExplorer.Models;
using DBExplorer.Services;
using Microsoft.Win32;

namespace DBExplorer.ViewModels;

public partial class DashboardViewModel : ObservableObject
{
    public IReadOnlyList<string> HealthFilters { get; } = ["All", "Healthy", "Attention", "Critical"];

    public IReadOnlyList<string> RawDatasetNames { get; } =
    [
        "DS 1 — Received Items",
        "DS 2 — Pending Backlog",
        "DS 3 — Processed Pivot (Machine × Status)",
        "DS 4 — SNOW Tickets"
    ];

    [ObservableProperty]
    private DashboardSnapshot? _snapshot;

    [ObservableProperty]
    private bool _isGenerating;

    [ObservableProperty]
    private string _progressText = string.Empty;

    [ObservableProperty]
    private string _filterText = string.Empty;

    [ObservableProperty]
    private string _selectedHealthFilter = "All";

    [ObservableProperty]
    private ConsolidatedProcessRow? _selectedProcess;

    [ObservableProperty]
    private int _selectedRawDatasetIndex;

    [ObservableProperty]
    private DataView? _activeRawDataView;

    [ObservableProperty]
    private int _activeRawRowCount;

    public ObservableCollection<ConsolidatedProcessRow> FilteredProcesses { get; } = [];
    public ObservableCollection<MachineExecutionRow> FilteredAllMachines { get; } = [];

    public bool HasSnapshot => Snapshot is not null;
    public bool HasSelectedProcess => SelectedProcess is not null;
    public bool HasWarnings => Snapshot is not null && Snapshot.Warnings.Count > 0;
    public string WarningsSummary => Snapshot is null || Snapshot.Warnings.Count == 0
        ? string.Empty
        : $"{Snapshot.Warnings.Count} warning(s): {string.Join(" | ", Snapshot.Warnings.Take(3))}";

    // KPI Cards
    public int TotalReceived => Snapshot?.TotalReceived ?? 0;
    public int TotalPending => Snapshot?.TotalPending ?? 0;
    public int TotalCompleted => Snapshot?.TotalCompleted ?? 0;
    public int TotalBusinessExceptions => Snapshot?.TotalBusinessExceptions ?? 0;
    public int TotalAppExceptions => Snapshot?.TotalAppExceptions ?? 0;
    public int TotalSnowTickets => Snapshot?.TotalSnowTickets ?? 0;
    public string OverallSuccessRateText => Snapshot is null ? "—" : $"{Snapshot.OverallSuccessRate:0.0}%";
    public string FleetSubtitle => Snapshot is null
        ? "0 Bots | 0 VMs"
        : $"{Snapshot.DistinctBotCount} Bots | {Snapshot.DistinctVmCount} VMs";

    public void LoadSnapshot(DashboardSnapshot snapshot)
    {
        Snapshot = snapshot;
        ApplyFilters();
        UpdateActiveRawDataset();
        NotifyKpiProperties();
    }

    partial void OnFilterTextChanged(string value) => ApplyFilters();

    partial void OnSelectedHealthFilterChanged(string value) => ApplyFilters();

    partial void OnSelectedProcessChanged(ConsolidatedProcessRow? value)
        => OnPropertyChanged(nameof(HasSelectedProcess));

    partial void OnSelectedRawDatasetIndexChanged(int value) => UpdateActiveRawDataset();

    private void NotifyKpiProperties()
    {
        OnPropertyChanged(nameof(HasSnapshot));
        OnPropertyChanged(nameof(HasWarnings));
        OnPropertyChanged(nameof(WarningsSummary));
        OnPropertyChanged(nameof(TotalReceived));
        OnPropertyChanged(nameof(TotalPending));
        OnPropertyChanged(nameof(TotalCompleted));
        OnPropertyChanged(nameof(TotalBusinessExceptions));
        OnPropertyChanged(nameof(TotalAppExceptions));
        OnPropertyChanged(nameof(TotalSnowTickets));
        OnPropertyChanged(nameof(OverallSuccessRateText));
        OnPropertyChanged(nameof(FleetSubtitle));
        ExportConsolidatedCsvCommand.NotifyCanExecuteChanged();
        ExportRawCsvCommand.NotifyCanExecuteChanged();
    }

    private void ApplyFilters()
    {
        FilteredProcesses.Clear();
        FilteredAllMachines.Clear();

        if (Snapshot is null)
        {
            SelectedProcess = null;
            return;
        }

        var query = FilterText?.Trim() ?? string.Empty;
        var hasQuery = !string.IsNullOrEmpty(query);

        foreach (var proc in Snapshot.Processes)
        {
            if (SelectedHealthFilter != "All" &&
                !proc.HealthText.Equals(SelectedHealthFilter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (hasQuery)
            {
                var matchesProc = proc.ProcessName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                                  proc.MainTableName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                                  proc.MachineBreakdown.Any(m => m.MachineHost.Contains(query, StringComparison.OrdinalIgnoreCase));
                if (!matchesProc) continue;
            }

            FilteredProcesses.Add(proc);
        }

        foreach (var machine in Snapshot.AllMachines)
        {
            if (hasQuery &&
                !machine.ProcessName.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !machine.MachineHost.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            FilteredAllMachines.Add(machine);
        }

        if (SelectedProcess is null || !FilteredProcesses.Contains(SelectedProcess))
        {
            SelectedProcess = FilteredProcesses.FirstOrDefault();
        }
    }

    private void UpdateActiveRawDataset()
    {
        var dt = GetActiveRawDataTable();
        ActiveRawDataView = dt?.DefaultView;
        ActiveRawRowCount = dt?.Rows.Count ?? 0;
        ExportRawCsvCommand.NotifyCanExecuteChanged();
    }

    private DataTable? GetActiveRawDataTable() => Snapshot is null
        ? null
        : SelectedRawDatasetIndex switch
        {
            0 => Snapshot.RawDataset1Received,
            1 => Snapshot.RawDataset2Pending,
            2 => Snapshot.RawDataset3ProcessedPivot,
            3 => Snapshot.RawDataset4SnowTickets,
            _ => Snapshot.RawDataset1Received
        };

    private bool CanExportConsolidated() => Snapshot is not null && Snapshot.Processes.Count > 0;

    [RelayCommand(CanExecute = nameof(CanExportConsolidated))]
    private async Task ExportConsolidatedCsvAsync()
    {
        if (Snapshot is null) return;

        var dialog = new SaveFileDialog
        {
            Title = "Export Consolidated RPA Performance Report",
            Filter = "CSV Files (*.csv)|*.csv",
            FileName = $"RPA_Consolidated_Report_{Snapshot.TargetDate:yyyyMMdd}.csv"
        };

        if (dialog.ShowDialog() != true) return;

        var dt = new DataTable("Consolidated");
        dt.Columns.Add("RPA Process Name");
        dt.Columns.Add("Health");
        dt.Columns.Add("Vol Received (DS1)");
        dt.Columns.Add("Vol Pending (DS2)");
        dt.Columns.Add("Completed (DS3)");
        dt.Columns.Add("Business Exceptions (DS3)");
        dt.Columns.Add("App Exceptions (DS3)");
        dt.Columns.Add("SNOW Tickets (DS4)");
        dt.Columns.Add("Total Processed");
        dt.Columns.Add("Success Rate");

        foreach (var p in Snapshot.Processes)
        {
            dt.Rows.Add(
                p.ProcessName, p.HealthText, p.VolumeReceived, p.VolumePending,
                p.Completed, p.BusinessExceptions, p.ApplicationExceptions,
                p.SnowTickets, p.TotalProcessed, p.SuccessRateText);
        }

        await AccessDatabaseService.ExportDataTableToCsvAsync(dt, dialog.FileName);
    }

    private bool CanExportRaw() => GetActiveRawDataTable() is { Rows.Count: > 0 };

    [RelayCommand(CanExecute = nameof(CanExportRaw))]
    private async Task ExportRawCsvAsync()
    {
        var dt = GetActiveRawDataTable();
        if (dt is null || Snapshot is null) return;

        var dialog = new SaveFileDialog
        {
            Title = $"Export {dt.TableName}",
            Filter = "CSV Files (*.csv)|*.csv",
            FileName = $"{dt.TableName}_{Snapshot.TargetDate:yyyyMMdd}.csv"
        };

        if (dialog.ShowDialog() == true)
        {
            await AccessDatabaseService.ExportDataTableToCsvAsync(dt, dialog.FileName);
        }
    }
}
