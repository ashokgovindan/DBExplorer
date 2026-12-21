using System.Data;

namespace DBExplorer.Models;

public enum HealthStatus
{
    Healthy,
    Attention,
    Critical
}

public sealed class MachineExecutionRow
{
    public string ProcessName { get; init; } = string.Empty;
    public string MachineHost { get; init; } = string.Empty;
    public int Completed { get; init; }
    public int BusinessExceptions { get; init; }
    public int ApplicationExceptions { get; init; }
    public int SnowTickets { get; init; }

    public int TotalProcessed => Completed + BusinessExceptions + ApplicationExceptions;
    public double SuccessRate => TotalProcessed > 0 ? (double)Completed / TotalProcessed * 100.0 : 100.0;
    public string SuccessRateText => $"{SuccessRate:0.0}%";

    // Auto-scaling ratios (0.0 - 1.0) computed across the sibling rows
    public double CompletedRatio { get; set; }
    public double BusinessExceptionRatio { get; set; }
    public double AppExceptionRatio { get; set; }
    public double SnowTicketsRatio { get; set; }
}

public sealed class ConsolidatedProcessRow
{
    public string DatabasePath { get; init; } = string.Empty;
    public string ProcessName { get; init; } = string.Empty;
    public string MainTableName { get; init; } = string.Empty;

    public int VolumeReceived { get; init; }
    public int VolumePending { get; init; }
    public int Completed { get; init; }
    public int BusinessExceptions { get; init; }
    public int ApplicationExceptions { get; init; }
    public int SnowTickets { get; init; }

    public int TotalProcessed => Completed + BusinessExceptions + ApplicationExceptions;
    public double SuccessRate => TotalProcessed > 0 ? (double)Completed / TotalProcessed * 100.0 : 100.0;
    public string SuccessRateText => $"{SuccessRate:0.0}%";

    public HealthStatus Health =>
        SuccessRate >= 90.0 && ApplicationExceptions <= 2 ? HealthStatus.Healthy
        : SuccessRate >= 75.0 ? HealthStatus.Attention
        : HealthStatus.Critical;

    public string HealthText => Health.ToString();

    // Auto-scaling ratios (0.0 - 1.0) for Excel Gradient DataBars
    public double ReceivedRatio { get; set; }
    public double PendingRatio { get; set; }
    public double CompletedRatio { get; set; }
    public double BusinessExceptionRatio { get; set; }
    public double AppExceptionRatio { get; set; }
    public double SnowTicketsRatio { get; set; }

    public List<MachineExecutionRow> MachineBreakdown { get; init; } = [];
}

public sealed class DashboardSnapshot
{
    public DateTime TargetDate { get; init; }
    public DateTime GeneratedAt { get; init; } = DateTime.Now;
    public List<ConsolidatedProcessRow> Processes { get; init; } = [];
    public List<MachineExecutionRow> AllMachines { get; init; } = [];

    public DataTable RawDataset1Received { get; init; } = new("DS1_Received");
    public DataTable RawDataset2Pending { get; init; } = new("DS2_Pending");
    public DataTable RawDataset3ProcessedPivot { get; init; } = new("DS3_ProcessedPivot");
    public DataTable RawDataset4SnowTickets { get; init; } = new("DS4_SnowTickets");

    public List<string> Warnings { get; init; } = [];

    public int TotalReceived => Processes.Sum(p => p.VolumeReceived);
    public int TotalPending => Processes.Sum(p => p.VolumePending);
    public int TotalCompleted => Processes.Sum(p => p.Completed);
    public int TotalBusinessExceptions => Processes.Sum(p => p.BusinessExceptions);
    public int TotalAppExceptions => Processes.Sum(p => p.ApplicationExceptions);
    public int TotalSnowTickets => Processes.Sum(p => p.SnowTickets);

    public int TotalProcessed => TotalCompleted + TotalBusinessExceptions + TotalAppExceptions;
    public double OverallSuccessRate => TotalProcessed > 0 ? (double)TotalCompleted / TotalProcessed * 100.0 : 100.0;
    public int DistinctBotCount => Processes.Count;
    public int DistinctVmCount => AllMachines.Select(m => m.MachineHost).Distinct(StringComparer.OrdinalIgnoreCase).Count();
}
