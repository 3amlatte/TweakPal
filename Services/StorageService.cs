using System.Diagnostics;
using System.IO.Enumeration;
using System.Security.Cryptography;
using TweakPal.Infrastructure;
using TweakPal.Models;

namespace TweakPal.Services;

/// <summary>Read-only storage analysis: folder sizes, large files and duplicate groups.</summary>
public sealed class StorageService
{
    private static readonly EnumerationOptions Recursive = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
        ReturnSpecialDirectories = false
    };

    private static readonly EnumerationOptions Shallow = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
        ReturnSpecialDirectories = false
    };

    public Task<FolderScanResult> AnalyzeFoldersAsync(string root, IProgress<StorageProgress>? progress,
        CancellationToken ct = default)
        => Task.Run(() => AnalyzeFolders(root, progress, ct), ct);

    public Task<List<StorageFileRow>> FindLargeFilesAsync(string root, long minBytes, int maxResults,
        IProgress<StorageProgress>? progress, CancellationToken ct = default)
        => Task.Run(() => FindLargeFiles(root, minBytes, maxResults, progress, ct), ct);

    public Task<List<DuplicateGroup>> FindDuplicatesAsync(string root, long minBytes, int maxGroups,
        IProgress<StorageProgress>? progress, CancellationToken ct = default)
        => Task.Run(() => FindDuplicates(root, minBytes, maxGroups, progress, ct), ct);

    // ---------------------------------------------------------------- folders

    private static FolderScanResult AnalyzeFolders(string root, IProgress<StorageProgress>? progress,
        CancellationToken ct)
    {
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException(root);

        var stopwatch = Stopwatch.StartNew();
        var directories = Directory.EnumerateDirectories(root).ToList();
        var measured = new (string Path, long Bytes, int Files)[directories.Count];
        int completed = 0;

        // Measure top-level folders in parallel: on SSDs this is typically several times
        // faster than walking them one after another, and each branch is independent.
        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount, 1, 4),
            CancellationToken = ct
        };

        Parallel.For(0, directories.Count, options, i =>
        {
            var dir = directories[i];
            var (bytes, files) = MeasureDirectory(dir, ct);
            measured[i] = (dir, bytes, files);

            var done = Interlocked.Increment(ref completed);
            progress?.Report(new StorageProgress(
                directories.Count == 0 ? 0 : (int)(100.0 * done / directories.Count),
                $"Measured {done:N0} of {directories.Count:N0} folders…"));
        });

        long rootBytes = 0;
        int rootFiles = 0;
        try
        {
            foreach (var file in Directory.EnumerateFiles(root, "*", Shallow))
            {
                try
                {
                    rootBytes += new FileInfo(file).Length;
                    rootFiles++;
                }
                catch { /* ignore */ }
            }
        }
        catch { /* ignore */ }

        long total = measured.Sum(m => m.Bytes) + rootBytes;

        var folders = measured
            .OrderByDescending(m => m.Bytes)
            .Take(50)
            .Select(m => new StorageFolderRow
            {
                Name = Path.GetFileName(m.Path),
                FullPath = m.Path,
                SizeBytes = m.Bytes,
                FileCount = m.Files,
                Percent = total > 0 ? 100.0 * m.Bytes / total : 0
            })
            .ToList();

        stopwatch.Stop();
        progress?.Report(new StorageProgress(100, "Analysis complete"));
        AppLog.Info($"Storage folder scan {root}: {Fmt.Bytes(total)} in {stopwatch.Elapsed.TotalSeconds:0.0}s.");

        return new FolderScanResult
        {
            Folders = folders,
            TotalBytes = total,
            RootBytes = rootBytes,
            RootFiles = rootFiles,
            Duration = stopwatch.Elapsed
        };
    }

    private static (long Bytes, int Files) MeasureDirectory(string directory, CancellationToken ct)
    {
        long bytes = 0;
        int files = 0;

        try
        {
            // FileSystemEnumerable exposes the size from the directory entry itself,
            // so we avoid a separate stat call (and FileInfo allocation) per file.
            var entries = new FileSystemEnumerable<long>(
                directory,
                (ref FileSystemEntry entry) => entry.Length,
                Recursive)
            {
                ShouldIncludePredicate = (ref FileSystemEntry entry) => !entry.IsDirectory
            };

            foreach (var length in entries)
            {
                ct.ThrowIfCancellationRequested();
                bytes += length;
                files++;
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch { /* inaccessible branch */ }

        return (bytes, files);
    }

    // ---------------------------------------------------------------- large files

    private static List<StorageFileRow> FindLargeFiles(string root, long minBytes, int maxResults,
        IProgress<StorageProgress>? progress, CancellationToken ct)
    {
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException(root);

        var results = new List<StorageFileRow>();
        int scanned = 0;

        try
        {
            foreach (var file in Directory.EnumerateFiles(root, "*", Recursive))
            {
                ct.ThrowIfCancellationRequested();
                scanned++;

                if (scanned % 500 == 0)
                {
                    progress?.Report(new StorageProgress(Math.Min(90, 5 + scanned / 1000),
                        $"Scanned {scanned:N0} files…"));
                }

                try
                {
                    var info = new FileInfo(file);
                    if (info.Length < minBytes) continue;

                    results.Add(new StorageFileRow
                    {
                        Name = info.Name,
                        FullPath = info.FullName,
                        SizeBytes = info.Length,
                        Modified = info.LastWriteTime
                    });
                }
                catch { /* ignore */ }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch { /* inaccessible branch */ }

        progress?.Report(new StorageProgress(100, "Scan complete"));
        return results.OrderByDescending(r => r.SizeBytes).Take(maxResults).ToList();
    }

    // ---------------------------------------------------------------- duplicates

    private static List<DuplicateGroup> FindDuplicates(string root, long minBytes, int maxGroups,
        IProgress<StorageProgress>? progress, CancellationToken ct)
    {
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException(root);

        var candidates = new List<(string Path, long Size)>();

        try
        {
            foreach (var file in Directory.EnumerateFiles(root, "*", Recursive))
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    var size = new FileInfo(file).Length;
                    if (size >= minBytes) candidates.Add((file, size));
                }
                catch { /* ignore */ }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch { /* inaccessible branch */ }

        var sizeGroups = candidates
            .GroupBy(c => c.Size)
            .Where(g => g.Count() > 1)
            .OrderByDescending(g => g.Key * (g.Count() - 1))
            .Take(1000)
            .ToList();

        var duplicateGroups = new List<DuplicateGroup>();

        for (int i = 0; i < sizeGroups.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var group = sizeGroups[i];

            progress?.Report(new StorageProgress(
                sizeGroups.Count == 0 ? 0 : (int)(100.0 * i / sizeGroups.Count),
                $"Comparing {group.Count()} files of {Fmt.Bytes(group.Key)}…"));

            var byHash = new Dictionary<string, List<string>>(StringComparer.Ordinal);

            foreach (var (path, _) in group)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    var hash = HashFile(path, ct);
                    if (!byHash.TryGetValue(hash, out var list))
                        byHash[hash] = list = [];
                    list.Add(path);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch { /* unreadable */ }
            }

            foreach (var files in byHash.Values.Where(f => f.Count > 1))
            {
                duplicateGroups.Add(new DuplicateGroup
                {
                    SizeBytes = group.Key,
                    Files = files.Select(f => new StorageFileRow
                    {
                        Name = Path.GetFileName(f),
                        FullPath = f,
                        SizeBytes = group.Key,
                        Modified = SafeLastWrite(f)
                    }).ToList()
                });
            }
        }

        progress?.Report(new StorageProgress(100, "Scan complete"));

        return duplicateGroups
            .OrderByDescending(g => g.WastedBytes)
            .Take(maxGroups)
            .ToList();
    }

    private static DateTime? SafeLastWrite(string path)
    {
        try { return File.GetLastWriteTime(path); } catch { return null; }
    }

    private static string HashFile(string path, CancellationToken ct)
    {
        using var sha = SHA256.Create();
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920,
            FileOptions.SequentialScan);

        var buffer = new byte[81920];
        long total = 0;
        int read;

        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            sha.TransformBlock(buffer, 0, read, buffer, 0);
            total += read;
            if ((total & 0xFFFFF) == 0) ct.ThrowIfCancellationRequested();
        }

        sha.TransformFinalBlock([], 0, 0);
        return Convert.ToHexString(sha.Hash!);
    }
}
