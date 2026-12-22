using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace DBExplorer.Models;

public partial class FileTreeNode : ObservableObject
{
    public string Name { get; init; } = string.Empty;
    public string FullPath { get; init; } = string.Empty;
    public bool IsFolder { get; init; }
<<<<<<< HEAD
    public long FileSizeBytes { get; init; }
=======
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee
    public string FileSizeFormatted { get; init; } = string.Empty;
    public int DatabaseCount { get; set; }

    [ObservableProperty]
    private bool _isExpanded = true;

    [ObservableProperty]
    private bool _isSelected;

<<<<<<< HEAD
    /// <summary>
    /// Whether this .accdb database is checked/active (false = ignored).
    /// </summary>
    [ObservableProperty]
    private bool _isChecked = true;

    public Action<FileTreeNode>? CheckedChangedCallback { get; set; }

=======
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee
    public ObservableCollection<FileTreeNode> Children { get; } = [];

    public string BadgeText => IsFolder
        ? $"{DatabaseCount}"
        : FileSizeFormatted;
<<<<<<< HEAD

    partial void OnIsCheckedChanged(bool value)
    {
        CheckedChangedCallback?.Invoke(this);
    }
=======
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee
}
