using System.IO;
using DBExplorer.Models;

namespace DBExplorer.Services;

public sealed class FileScannerService
{
    public sealed record ScanResult(List<FileTreeNode> RootNodes, int TotalDatabases, List<string> Warnings);

    public Task<ScanResult> ScanAsync(
        string rootFolder,
        bool includeSubfolders,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            var warnings = new List<string>();

            if (string.IsNullOrWhiteSpace(rootFolder) || !Directory.Exists(rootFolder))
            {
                return new ScanResult([], 0, warnings);
            }

            var rootDirInfo = new DirectoryInfo(rootFolder);
            var rootNode = ScanDirectory(rootDirInfo, includeSubfolders, warnings, cancellationToken);

            if (rootNode is null)
            {
                return new ScanResult([], 0, warnings);
            }

            return new ScanResult([rootNode], rootNode.DatabaseCount, warnings);
        }, cancellationToken);
    }

    private static FileTreeNode? ScanDirectory(
        DirectoryInfo directory,
        bool includeSubfolders,
        List<string> warnings,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var folderNode = new FileTreeNode
        {
            Name = directory.Name,
            FullPath = directory.FullName,
            IsFolder = true,
            IsExpanded = true
        };

        var dbCount = 0;

        try
        {
            var files = directory.EnumerateFiles("*.accdb", SearchOption.TopDirectoryOnly)
                .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase);

            foreach (var file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();

                // Skip Access lock files or hidden temp files
                if (file.Name.StartsWith("~$", StringComparison.Ordinal))
                    continue;

                folderNode.Children.Add(new FileTreeNode
                {
                    Name = file.Name,
                    FullPath = file.FullName,
                    IsFolder = false,
                    FileSizeFormatted = DatabaseFileInfo.FormatBytes(file.Length)
                });
                dbCount++;
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            warnings.Add($"Skipped files in '{directory.FullName}': {ex.Message}");
        }

        if (includeSubfolders)
        {
            try
            {
                var subDirs = directory.EnumerateDirectories()
                    .OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase);

                foreach (var subDir in subDirs)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var childNode = ScanDirectory(subDir, includeSubfolders, warnings, cancellationToken);
                    if (childNode is not null && childNode.DatabaseCount > 0)
                    {
                        folderNode.Children.Add(childNode);
                        dbCount += childNode.DatabaseCount;
                    }
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                warnings.Add($"Skipped folder '{directory.FullName}': {ex.Message}");
            }
        }

        folderNode.DatabaseCount = dbCount;
        return dbCount > 0 ? folderNode : null;
    }

    /// <summary>
    /// Returns a filtered copy of the tree matching the search text.
    /// </summary>
    public static List<FileTreeNode> FilterTree(IEnumerable<FileTreeNode> roots, string? searchText)
    {
        if (string.IsNullOrWhiteSpace(searchText))
            return roots.ToList();

        var query = searchText.Trim();
        var filtered = new List<FileTreeNode>();

        foreach (var root in roots)
        {
            var match = FilterNode(root, query);
            if (match is not null)
                filtered.Add(match);
        }

        return filtered;
    }

    private static FileTreeNode? FilterNode(FileTreeNode node, string query)
    {
        if (!node.IsFolder)
        {
            return node.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                ? node
                : null;
        }

        var folderMatches = node.Name.Contains(query, StringComparison.OrdinalIgnoreCase);
        var copy = new FileTreeNode
        {
            Name = node.Name,
            FullPath = node.FullPath,
            IsFolder = true,
            IsExpanded = true
        };

        int dbCount = 0;
        foreach (var child in node.Children)
        {
            var kept = folderMatches ? child : FilterNode(child, query);
            if (kept is not null)
            {
                copy.Children.Add(kept);
                dbCount += kept.IsFolder ? kept.DatabaseCount : 1;
            }
        }

        copy.DatabaseCount = dbCount;
        return dbCount > 0 ? copy : null;
    }
}
