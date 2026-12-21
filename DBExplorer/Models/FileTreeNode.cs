using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace DBExplorer.Models;

public partial class FileTreeNode : ObservableObject
{
    public string Name { get; init; } = string.Empty;
    public string FullPath { get; init; } = string.Empty;
    public bool IsFolder { get; init; }
    public string FileSizeFormatted { get; init; } = string.Empty;
    public int DatabaseCount { get; set; }

    [ObservableProperty]
    private bool _isExpanded = true;

    [ObservableProperty]
    private bool _isSelected;

    public ObservableCollection<FileTreeNode> Children { get; } = [];

    public string BadgeText => IsFolder
        ? $"{DatabaseCount}"
        : FileSizeFormatted;
}
