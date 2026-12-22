<<<<<<< HEAD
using System.Collections.Concurrent;
using System.Data.OleDb;
using System.Diagnostics;
using System.IO;
using System.IO.Enumeration;
=======
using System.IO;
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee
using DBExplorer.Models;

namespace DBExplorer.Services;

public sealed class FileScannerService
{
<<<<<<< HEAD
    public sealed record ScanProgress(int FoldersScanned, int DatabasesFound, string CurrentFolder, bool UsedWindowsSearch);

    public sealed record ScanResult(
        List<FileTreeNode> RootNodes,
        List<CachedDatabaseEntry> Entries,
        int TotalDatabases,
        bool UsedWindowsSearch,
        long ElapsedMs,
        List<string> Warnings);

    private readonly record struct RawEntry(string FullPath, long Length, bool IsDirectory);
=======
    public sealed record ScanResult(List<FileTreeNode> RootNodes, int TotalDatabases, List<string> Warnings);
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee

    public Task<ScanResult> ScanAsync(
        string rootFolder,
        bool includeSubfolders,
<<<<<<< HEAD
        IReadOnlyDictionary<string, bool>? previousSelectionMap = null,
        IProgress<ScanProgress>? progress = null,
        Action<FileTreeNode>? onCheckedChanged = null,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(async () =>
        {
            var sw = Stopwatch.StartNew();
=======
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee
            var warnings = new List<string>();

            if (string.IsNullOrWhiteSpace(rootFolder) || !Directory.Exists(rootFolder))
            {
<<<<<<< HEAD
                return new ScanResult([], [], 0, false, 0, warnings);
            }

            var normalizedRoot = Path.GetFullPath(rootFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var foundFiles = new ConcurrentDictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            bool usedWindowsSearch = false;

            // Tier 1: Try Windows Search Index on STA thread (near-instant on indexed local & shared folders)
            if (await StaTaskRunner.Default.RunAsync(
                    () => TryQueryWindowsSearchIndex(normalizedRoot, includeSubfolders, foundFiles, cancellationToken),
                    cancellationToken))
            {
                usedWindowsSearch = true;
                progress?.Report(new ScanProgress(1, foundFiles.Count, normalizedRoot, true));
            }
            else
            {
                // Tier 2: Fast parallel Win32 FileSystemEnumerable (single FindFirstFileEx pass, zero extra stat calls)
                await ParallelScanAsync(normalizedRoot, includeSubfolders, foundFiles, warnings, progress, cancellationToken);
            }

            var entries = foundFiles
                .OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
                .Select(kv => new CachedDatabaseEntry
                {
                    FullPath = kv.Key,
                    FileSizeBytes = kv.Value,
                    IsSelected = previousSelectionMap is null || !previousSelectionMap.TryGetValue(kv.Key, out var wasSelected)
                        ? true
                        : wasSelected
                })
                .ToList();

            var roots = BuildTreeFromEntries(normalizedRoot, entries, onCheckedChanged);
            sw.Stop();

            return new ScanResult(roots, entries, entries.Count, usedWindowsSearch, sw.ElapsedMilliseconds, warnings);
        }, cancellationToken);
    }

    /// <summary>
    /// Queries Windows Search (SystemIndex) via Search.CollatorDSO — the same index Windows Explorer uses.
    /// Returns true if the index returned results; returns false if the path is not indexed so caller falls back to parallel scan.
    /// </summary>
    private static bool TryQueryWindowsSearchIndex(
        string rootFolder,
        bool includeSubfolders,
        ConcurrentDictionary<string, long> foundFiles,
        CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Convert local or UNC path to Windows Search file: URI scope
            string scopeUri;
            if (rootFolder.StartsWith(@"\\", StringComparison.Ordinal))
            {
                // \\server\share\dir -> file://server/share/dir
                scopeUri = "file:" + rootFolder.Replace('\\', '/');
            }
            else
            {
                // D:\Folder -> file:D:/Folder
                scopeUri = "file:" + rootFolder.Replace('\\', '/');
            }

            var escapedScope = scopeUri.Replace("'", "''");
            var scopeClause = includeSubfolders
                ? $"SCOPE='{escapedScope}'"
                : $"DIRECTORY='{escapedScope}'";

            var sql = $"SELECT System.ItemPathDisplay, System.Size FROM SystemIndex WHERE {scopeClause} AND System.FileExtension='.accdb'";

            using var conn = new OleDbConnection("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';");
            conn.Open();
            using var cmd = new OleDbCommand(sql, conn) { CommandTimeout = 4 };
            using var reg = cancellationToken.Register(() =>
            {
                try { cmd.Cancel(); } catch { /* ignore */ }
            });
            using var reader = cmd.ExecuteReader();

            int count = 0;
            while (reader.Read())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var path = reader.IsDBNull(0) ? null : reader.GetString(0);
                if (string.IsNullOrWhiteSpace(path)) continue;

                var fileName = Path.GetFileName(path);
                if (fileName.StartsWith("~$", StringComparison.Ordinal)) continue;

                long size = 0;
                if (!reader.IsDBNull(1))
                {
                    try { size = Convert.ToInt64(reader.GetValue(1)); } catch { /* ignore */ }
                }

                foundFiles[path] = size;
                count++;
            }

            return count > 0;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // Windows Search service unavailable or folder not indexed — fall back cleanly
            return false;
        }
    }

    private static async Task ParallelScanAsync(
        string rootFolder,
        bool includeSubfolders,
        ConcurrentDictionary<string, long> foundFiles,
        List<string> warnings,
        IProgress<ScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        var enumOptions = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            RecurseSubdirectories = false,
            ReturnSpecialDirectories = false,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System
        };

        var queue = new ConcurrentQueue<string>();
        queue.Enqueue(rootFolder);

        var warningBag = new ConcurrentBag<string>();
        int foldersScanned = 0;
        int activeWorkers = 0;
        long lastProgressTick = 0;

        int maxWorkers = includeSubfolders ? Math.Clamp(Environment.ProcessorCount * 2, 6, 16) : 1;
        using var signal = new SemaphoreSlim(1);

        var workers = new Task[maxWorkers];
        for (int w = 0; w < maxWorkers; w++)
        {
            workers[w] = Task.Run(async () =>
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    if (!queue.TryDequeue(out var currentDir))
                    {
                        if (Volatile.Read(ref activeWorkers) == 0 && queue.IsEmpty)
                            break;

                        try
                        {
                            await signal.WaitAsync(50, cancellationToken);
                        }
                        catch (OperationCanceledException)
                        {
                            break;
                        }
                        continue;
                    }

                    Interlocked.Increment(ref activeWorkers);
                    try
                    {
                        var enumerable = new FileSystemEnumerable<RawEntry>(
                            currentDir,
                            (ref FileSystemEntry entry) =>
                            {
                                if (entry.IsDirectory)
                                {
                                    return new RawEntry(entry.ToFullPath(), 0, true);
                                }

                                if (entry.FileName.EndsWith(".accdb", StringComparison.OrdinalIgnoreCase) &&
                                    !entry.FileName.StartsWith("~$", StringComparison.Ordinal))
                                {
                                    return new RawEntry(entry.ToFullPath(), entry.Length, false);
                                }

                                return default;
                            },
                            enumOptions)
                        {
                            ShouldIncludePredicate = (ref FileSystemEntry entry) =>
                                entry.IsDirectory ||
                                (entry.FileName.EndsWith(".accdb", StringComparison.OrdinalIgnoreCase) &&
                                 !entry.FileName.StartsWith("~$", StringComparison.Ordinal))
                        };

                        foreach (var item in enumerable)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            if (string.IsNullOrEmpty(item.FullPath)) continue;

                            if (item.IsDirectory)
                            {
                                if (includeSubfolders)
                                {
                                    queue.Enqueue(item.FullPath);
                                    if (signal.CurrentCount < maxWorkers)
                                        signal.Release();
                                }
                            }
                            else
                            {
                                foundFiles[item.FullPath] = item.Length;
                            }
                        }

                        var scanned = Interlocked.Increment(ref foldersScanned);
                        var now = Environment.TickCount64;
                        var prev = Volatile.Read(ref lastProgressTick);
                        if (progress is not null && now - prev >= 150 &&
                            Interlocked.CompareExchange(ref lastProgressTick, now, prev) == prev)
                        {
                            progress.Report(new ScanProgress(scanned, foundFiles.Count, currentDir, false));
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
                    {
                        warningBag.Add($"Skipped '{currentDir}': {ex.Message}");
                    }
                    finally
                    {
                        Interlocked.Decrement(ref activeWorkers);
                    }
                }
            }, cancellationToken);
        }

        await Task.WhenAll(workers);
        warnings.AddRange(warningBag);
    }

    /// <summary>
    /// Reconstructs the hierarchical folder -> .accdb tree purely in memory from cached entries (zero disk/network I/O).
    /// </summary>
    public static List<FileTreeNode> BuildTreeFromEntries(
        string rootFolder,
        IEnumerable<CachedDatabaseEntry> entries,
        Action<FileTreeNode>? onCheckedChanged = null)
    {
        var entryList = entries
            .Where(e => !string.IsNullOrWhiteSpace(e.FullPath))
            .OrderBy(e => e.FullPath, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (entryList.Count == 0)
            return [];

        var normalizedRoot = string.IsNullOrWhiteSpace(rootFolder)
            ? string.Empty
            : rootFolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        var rootDisplayName = string.IsNullOrWhiteSpace(normalizedRoot)
            ? "Databases"
            : Path.GetFileName(normalizedRoot);
        if (string.IsNullOrWhiteSpace(rootDisplayName))
            rootDisplayName = normalizedRoot;

        var rootNode = new FileTreeNode
        {
            Name = rootDisplayName,
            FullPath = normalizedRoot,
=======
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
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee
            IsFolder = true,
            IsExpanded = true
        };

<<<<<<< HEAD
        var folderMap = new Dictionary<string, FileTreeNode>(StringComparer.OrdinalIgnoreCase)
        {
            [normalizedRoot] = rootNode
        };

        foreach (var entry in entryList)
        {
            var fileDir = Path.GetDirectoryName(entry.FullPath) ?? string.Empty;
            var parentNode = GetOrCreateFolderNode(rootNode, normalizedRoot, fileDir, folderMap);

            var dbNode = new FileTreeNode
            {
                Name = Path.GetFileName(entry.FullPath),
                FullPath = entry.FullPath,
                IsFolder = false,
                FileSizeBytes = entry.FileSizeBytes,
                FileSizeFormatted = DatabaseFileInfo.FormatBytes(entry.FileSizeBytes),
                IsChecked = entry.IsSelected,
                CheckedChangedCallback = onCheckedChanged
            };

            parentNode.Children.Add(dbNode);
        }

        SortAndCount(rootNode);
        return [rootNode];
    }

    private static FileTreeNode GetOrCreateFolderNode(
        FileTreeNode rootNode,
        string normalizedRoot,
        string targetDir,
        Dictionary<string, FileTreeNode> folderMap)
    {
        if (string.IsNullOrWhiteSpace(targetDir) ||
            string.IsNullOrWhiteSpace(normalizedRoot) ||
            targetDir.Equals(normalizedRoot, StringComparison.OrdinalIgnoreCase))
        {
            return rootNode;
        }

        if (folderMap.TryGetValue(targetDir, out var existing))
            return existing;

        // If outside rootFolder (e.g. manually added .accdb from another folder), attach under a group node
        if (!targetDir.StartsWith(normalizedRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            var extNode = new FileTreeNode
            {
                Name = targetDir,
                FullPath = targetDir,
                IsFolder = true,
                IsExpanded = true
            };
            folderMap[targetDir] = extNode;
            rootNode.Children.Add(extNode);
            return extNode;
        }

        var relative = targetDir[(normalizedRoot.Length + 1)..];
        var parts = relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        var current = rootNode;
        var currentPath = normalizedRoot;

        foreach (var part in parts)
        {
            currentPath = Path.Combine(currentPath, part);
            if (!folderMap.TryGetValue(currentPath, out var next))
            {
                next = new FileTreeNode
                {
                    Name = part,
                    FullPath = currentPath,
                    IsFolder = true,
                    IsExpanded = true
                };
                folderMap[currentPath] = next;
                current.Children.Add(next);
            }
            current = next;
        }

        return current;
    }

    private static int SortAndCount(FileTreeNode folder)
    {
        var sorted = folder.Children
            .OrderBy(c => c.IsFolder ? 1 : 0) // files first, then subfolders
            .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        folder.Children.Clear();
        int count = 0;
        foreach (var child in sorted)
        {
            folder.Children.Add(child);
            count += child.IsFolder ? SortAndCount(child) : 1;
        }

        folder.DatabaseCount = count;
        return count;
    }

    /// <summary>
    /// Returns a filtered copy of the tree matching the search text and optional selected-only filter.
    /// </summary>
    public static List<FileTreeNode> FilterTree(
        IEnumerable<FileTreeNode> roots,
        string? searchText,
        bool selectedOnly = false)
    {
        var hasQuery = !string.IsNullOrWhiteSpace(searchText);
        if (!hasQuery && !selectedOnly)
            return roots.ToList();

        var query = searchText?.Trim() ?? string.Empty;
=======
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
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee
        var filtered = new List<FileTreeNode>();

        foreach (var root in roots)
        {
<<<<<<< HEAD
            var match = FilterNode(root, query, hasQuery, selectedOnly);
=======
            var match = FilterNode(root, query);
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee
            if (match is not null)
                filtered.Add(match);
        }

        return filtered;
    }

<<<<<<< HEAD
    private static FileTreeNode? FilterNode(FileTreeNode node, string query, bool hasQuery, bool selectedOnly)
    {
        if (!node.IsFolder)
        {
            if (selectedOnly && !node.IsChecked)
                return null;

            return !hasQuery || node.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
=======
    private static FileTreeNode? FilterNode(FileTreeNode node, string query)
    {
        if (!node.IsFolder)
        {
            return node.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee
                ? node
                : null;
        }

<<<<<<< HEAD
        var folderMatches = hasQuery && node.Name.Contains(query, StringComparison.OrdinalIgnoreCase);
=======
        var folderMatches = node.Name.Contains(query, StringComparison.OrdinalIgnoreCase);
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee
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
<<<<<<< HEAD
            var kept = folderMatches && !selectedOnly
                ? child
                : FilterNode(child, query, hasQuery && !folderMatches, selectedOnly);

=======
            var kept = folderMatches ? child : FilterNode(child, query);
>>>>>>> d604d6c9ff85835c1fa15c47e25fe71992e09fee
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
