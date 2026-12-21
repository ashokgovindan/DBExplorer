using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace DBExplorer.Models;

public partial class FileTreeNode : ObservableObject
{
    public string Name { get; init; } = string.Empty;
    public string FullPath { get; init; } = string.Empty;
    public bool IsFolder { get; init; }
    public long FileSizeBytes { get; init; }
    public string FileSizeFormatted { get; init; } = string.Empty;
    public int DatabaseCount { get; set; }

    [ObservableProperty]
    private bool _isExpanded = true;

    [ObservableProperty]
    private bool _isSelected;

    /// <summary>
    /// Whether this .accdb database is checked/active (false = ignored).
    /// </summary>
    [ObservableProperty]
    private bool _isChecked = true;

    public Action<FileTreeNode>? CheckedChangedCallback { get; set; }

    public ObservableCollection<FileTreeNode> Children { get; } = [];

    public string BadgeText => IsFolder
        ? $"{DatabaseCount}"
        : FileSizeFormatted;

    partial void OnIsCheckedChanged(bool value)
    {
        CheckedChangedCallback?.Invoke(this);
    }
}
