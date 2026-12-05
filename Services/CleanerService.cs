using System.Diagnostics;
using System.Runtime.InteropServices;
using TweakPal.Infrastructure;
using TweakPal.Models;

namespace TweakPal.Services;

public sealed record CleanProgress(int Percent, string Message);

public sealed class CleanScanReport
{
    public long TotalBytes { get; init; }
    public int TotalItems { get; init; }
    public TimeSpan Duration { get; init; }
    public Dictionary<string, CategoryMeasurement> Measurements { get; init; } =
        new(StringComparer.OrdinalIgnoreCase);
}

public sealed record CategoryMeasurement(long Bytes, int Files);

public sealed class CleanReport
{
    public long FreedBytes { get; init; }
    public long DeletedItems { get; init; }
    public long SkippedItems { get; init; }
    public TimeSpan Duration { get; init; }
    public bool RecycleBinEmptied { get; init; }
    public List<string> Errors { get; init; } = [];
}

/// <summary>
/// A safe, CCleaner-style junk scanner. Only temp folders, browser/application caches,
/// Windows diagnostic files and the Recycle Bin are touched; personal files are never included.
/// </summary>
public sealed class CleanerService
{
    private static readonly string AppTempPrefix =
        Path.Combine(Path.GetTempPath(), "TweakPal") + Path.DirectorySeparatorChar;

    private readonly HashSet<string> _exclusions = new(StringComparer.OrdinalIgnoreCase);

    public CleanerService(IEnumerable<string>? exclusions = null)
    {
        SetExclusions(exclusions);
    }

    public void SetExclusions(IEnumerable<string>? exclusions)
    {
        _exclusions.Clear();
        if (exclusions is null) return;

        foreach (var path in exclusions)
        {
            if (string.IsNullOrWhiteSpace(path)) continue;
            try
            {
                _exclusions.Add(Path.GetFullPath(path).TrimEnd('\\') + '\\');
            }
            catch
            {
                // Ignore malformed paths.
            }
        }
    }

    private static readonly EnumerationOptions RecursiveOptions = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
        ReturnSpecialDirectories = false
    };

    private static readonly EnumerationOptions ShallowOptions = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
        ReturnSpecialDirectories = false
    };

    public IReadOnlyList<CleanCategory> CreateCategories()
    {
        var temp = Path.GetTempPath();
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

        var chrome = Path.Combine(local, @"Google\Chrome\User Data");
        var edge = Path.Combine(local, @"Microsoft\Edge\User Data");
        var brave = Path.Combine(local, @"BraveSoftware\Brave-Browser\User Data");
        var firefox = Path.Combine(local, @"Mozilla\Firefox\Profiles");
        var explorer = Path.Combine(local, @"Microsoft\Windows\Explorer");

        List<CleanCategory> categories =
        [
            new CleanCategory("temp", "Temporary files",
                "Leftover files from installers, updates and applications.",
                "Windows", "\uE74D", CleanKind.Files, temp),

            new CleanCategory("windows-temp", "Windows temporary files",
                "System-wide scratch files. Anything in use is skipped.",
                "Windows", "\uE950", CleanKind.Files, Path.Combine(windows, "Temp")),

            new CleanCategory("recycle-bin", "Recycle Bin",
                "Deleted files still occupying space. Emptying it is permanent.",
                "Windows", "\uE74D", CleanKind.RecycleBin),

            new CleanCategory("thumbnails", "Thumbnail cache",
                "Cached picture previews. Windows recreates them automatically.",
                "Windows", "\uE722", CleanKind.Files, Path.Combine(explorer, "thumbcache_*.db")),

            new CleanCategory("error-reports", "Windows error reports",
                "Diagnostic reports and crash telemetry queued locally.",
                "Windows", "\uE7BA", CleanKind.Files,
                Path.Combine(local, @"Microsoft\Windows\WER"),
                Path.Combine(programData, @"Microsoft\Windows\WER")),

            new CleanCategory("crash-dumps", "Crash dumps",
                "Memory dumps left behind by crashed applications.",
                "Windows", "\uE7BA", CleanKind.Files, Path.Combine(local, "CrashDumps")),

            new CleanCategory("recent", "Recent documents",
                "Shortcuts to files you opened recently (not the files themselves).",
                "Windows", "\uE81C", CleanKind.Files, Path.Combine(roaming, @"Microsoft\Windows\Recent")),

            new CleanCategory("chrome", "Google Chrome",
                "Cached pages, scripts and images. Bookmarks and passwords are untouched.",
                "Applications", "\uE774", CleanKind.Files,
                Path.Combine(chrome, "*", "Cache"),
                Path.Combine(chrome, "*", "Code Cache"),
                Path.Combine(chrome, "*", "GPUCache")),

            new CleanCategory("edge", "Microsoft Edge",
                "Cached pages, scripts and images. Bookmarks and passwords are untouched.",
                "Applications", "\uE774", CleanKind.Files,
                Path.Combine(edge, "*", "Cache"),
                Path.Combine(edge, "*", "Code Cache"),
                Path.Combine(edge, "*", "GPUCache")),

            new CleanCategory("brave", "Brave",
                "Cached pages, scripts and images. Bookmarks and passwords are untouched.",
                "Applications", "\uE774", CleanKind.Files,
                Path.Combine(brave, "*", "Cache"),
                Path.Combine(brave, "*", "Code Cache"),
                Path.Combine(brave, "*", "GPUCache")),

            new CleanCategory("firefox", "Mozilla Firefox",
                "The Firefox disk cache. History, logins and bookmarks are untouched.",
                "Applications", "\uE774", CleanKind.Files,
                Path.Combine(firefox, "*", "cache2"),
                Path.Combine(firefox, "*", "startupCache")),

            new CleanCategory("discord", "Discord",
                "Cached media and web assets from the desktop client.",
                "Applications", "\uE7FC", CleanKind.Files,
                Path.Combine(roaming, @"discord\Cache"),
                Path.Combine(roaming, @"discord\Code Cache"),
                Path.Combine(roaming, @"discord\GPUCache")),

            new CleanCategory("teams", "Microsoft Teams",
                "Cached media and web assets from the desktop client.",
                "Applications", "\uE8BD", CleanKind.Files,
                Path.Combine(roaming, @"Microsoft\Teams\Cache"),
                Path.Combine(roaming, @"Microsoft\Teams\Code Cache"),
                Path.Combine(roaming, @"Microsoft\Teams\GPUCache")),

            new CleanCategory("slack", "Slack",
                "Cached media and web assets from the desktop client.",
                "Applications", "\uE8BD", CleanKind.Files,
                Path.Combine(roaming, @"Slack\Cache"),
                Path.Combine(roaming, @"Slack\Code Cache"),
                Path.Combine(roaming, @"Slack\GPUCache")),

            new CleanCategory("vscode", "Visual Studio Code",
                "Editor caches and symbol data. Settings and extensions are untouched.",
                "Applications", "\uE950", CleanKind.Files,
                Path.Combine(roaming, @"Code\Cache"),
                Path.Combine(roaming, @"Code\CachedData"),
                Path.Combine(roaming, @"Code\Code Cache"),
                Path.Combine(roaming, @"Code\GPUCache"))
        ];

        // Emptying the Recycle Bin is irreversible, so it is never pre-selected.
        categories.First(c => c.Id == "recycle-bin").IsSelected = false;
        return categories;
    }

    public Task<CleanScanReport> ScanAsync(IReadOnlyList<CleanCategory> categories,
        IProgress<CleanProgress>? progress = null, CancellationToken ct = default)
        => Task.Run(() => Scan(categories, progress, ct), ct);

    public Task<CleanReport> CleanAsync(IReadOnlyList<CleanCategory> categories,
        IProgress<CleanProgress>? progress = null, CancellationToken ct = default)
        => Task.Run(() => Clean(categories, progress, ct), ct);

    private CleanScanReport Scan(IReadOnlyList<CleanCategory> categories,
        IProgress<CleanProgress>? progress, CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();
        long totalBytes = 0;
        int totalItems = 0;
        var measurements = new Dictionary<string, CategoryMeasurement>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < categories.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var category = categories[i];

            progress?.Report(new CleanProgress(
                categories.Count == 0 ? 0 : (int)(100.0 * i / categories.Count),
                $"Scanning {category.Name}…"));

            if (category.Kind == CleanKind.RecycleBin)
            {
                var (bytes, items) = QueryRecycleBin();
                measurements[category.Id] = new CategoryMeasurement(bytes, items);
            }
            else
            {
                long bytes = 0;
                int files = 0;

                foreach (var file in EnumerateCategoryFiles(category))
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        bytes += new FileInfo(file).Length;
                        files++;
                    }
                    catch
                    {
                        // deleted or locked while scanning
                    }
                }

                measurements[category.Id] = new CategoryMeasurement(bytes, files);
            }

            totalBytes += measurements[category.Id].Bytes;
            totalItems += measurements[category.Id].Files;
        }

        progress?.Report(new CleanProgress(100, "Analysis complete"));
        stopwatch.Stop();

        AppLog.Info($"Cleaner scan: {Fmt.Bytes(totalBytes)} in {totalItems:N0} items ({stopwatch.Elapsed.TotalSeconds:0.0}s).");
        return new CleanScanReport
        {
            TotalBytes = totalBytes,
            TotalItems = totalItems,
            Duration = stopwatch.Elapsed,
            Measurements = measurements
        };
    }

    private CleanReport Clean(IReadOnlyList<CleanCategory> categories,
        IProgress<CleanProgress>? progress, CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();
        long freed = 0;
        long deleted = 0;
        long skipped = 0;
        bool recycleEmptied = false;
        var errors = new List<string>();

        var selected = categories.Where(c => c.IsSelected).ToList();

        for (int i = 0; i < selected.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var category = selected[i];

            progress?.Report(new CleanProgress(
                selected.Count == 0 ? 0 : (int)(100.0 * i / selected.Count),
                $"Cleaning {category.Name}…"));

            if (category.Kind == CleanKind.RecycleBin)
            {
                var (bytes, items) = QueryRecycleBin();
                if (bytes == 0 && items == 0) continue;

                if (EmptyRecycleBin())
                {
                    freed += bytes;
                    deleted += items;
                    recycleEmptied = true;
                }
                else
                {
                    skipped += items;
                    errors.Add("The Recycle Bin could not be emptied.");
                }

                continue;
            }

            foreach (var file in EnumerateCategoryFiles(category))
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    long length = new FileInfo(file).Length;
                    File.Delete(file);
                    freed += length;
                    deleted++;
                }
                catch (Exception ex)
                {
                    skipped++;
                    if (errors.Count < 8) errors.Add($"{Path.GetFileName(file)}: {ex.Message}");
                }
            }

            DeleteEmptyDirectories(category);
        }

        progress?.Report(new CleanProgress(100, "Cleanup complete"));
        stopwatch.Stop();

        AppLog.Info($"Cleaner removed {Fmt.Bytes(freed)} in {deleted:N0} items, skipped {skipped:N0}.");

        return new CleanReport
        {
            FreedBytes = freed,
            DeletedItems = deleted,
            SkippedItems = skipped,
            Duration = stopwatch.Elapsed,
            RecycleBinEmptied = recycleEmptied,
            Errors = errors
        };
    }

    // ---------------------------------------------------------------- files

    private IEnumerable<string> EnumerateCategoryFiles(CleanCategory category)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var pattern in category.Roots)
        {
            foreach (var resolved in ResolvePattern(pattern))
            {
                if (IsExcluded(resolved)) continue;

                if (File.Exists(resolved))
                {
                    if (seen.Add(resolved)) yield return resolved;
                    continue;
                }

                if (!Directory.Exists(resolved)) continue;

                List<string> files;
                try { files = Directory.EnumerateFiles(resolved, "*", RecursiveOptions).ToList(); }
                catch { continue; }

                foreach (var file in files)
                {
                    if (IsExcluded(file)) continue;
                    if (seen.Add(file)) yield return file;
                }
            }
        }
    }

    private bool IsExcluded(string path)
    {
        if (path.StartsWith(AppTempPrefix, StringComparison.OrdinalIgnoreCase)) return true;

        try
        {
            var full = Path.GetFullPath(path);
            foreach (var exclusion in _exclusions)
            {
                if (full.StartsWith(exclusion, StringComparison.OrdinalIgnoreCase) ||
                    full.Equals(exclusion.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        catch
        {
            // Malformed path; do not exclude it.
        }

        return false;
    }

    /// <summary>Expands environment variables and per-segment wildcards (profiles, cache folders).</summary>
    private static List<string> ResolvePattern(string raw)
    {
        var path = Environment.ExpandEnvironmentVariables(raw);
        var results = new List<string>();

        if (!path.Contains('*') && !path.Contains('?'))
        {
            if (File.Exists(path) || Directory.Exists(path)) results.Add(path);
            return results;
        }

        var parts = path.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return results;

        var current = new List<string>
        {
            parts[0].EndsWith(':') ? parts[0] + "\\" : parts[0]
        };

        for (int i = 1; i < parts.Length; i++)
        {
            var part = parts[i];
            bool wildcard = part.Contains('*') || part.Contains('?');
            var next = new List<string>();

            foreach (var basePath in current)
            {
                try
                {
                    if (wildcard)
                    {
                        next.AddRange(Directory.EnumerateFileSystemEntries(basePath, part));
                    }
                    else
                    {
                        var candidate = Path.Combine(basePath, part);
                        if (File.Exists(candidate) || Directory.Exists(candidate)) next.Add(candidate);
                    }
                }
                catch
                {
                    // inaccessible or missing
                }
            }

            current = next;
            if (current.Count == 0) break;
        }

        return current;
    }

    private void DeleteEmptyDirectories(CleanCategory category)
    {
        foreach (var pattern in category.Roots)
        {
            foreach (var root in ResolvePattern(pattern))
            {
                if (!Directory.Exists(root) || IsExcluded(root)) continue;

                List<string> directories;
                try
                {
                    directories = Directory.EnumerateDirectories(root, "*", RecursiveOptions).ToList();
                }
                catch
                {
                    continue;
                }

                foreach (var directory in directories.OrderByDescending(d => d.Length))
                {
                    try
                    {
                        if (!Directory.EnumerateFileSystemEntries(directory).Any())
                            Directory.Delete(directory);
                    }
                    catch
                    {
                        // in use or not empty
                    }
                }
            }
        }
    }

    // ---------------------------------------------------------------- recycle bin

    [StructLayout(LayoutKind.Sequential)]
    private struct ShQueryRbInfo
    {
        public int Size;
        public long Bytes;
        public long Items;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBinW(string? rootPath, ref ShQueryRbInfo info);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBinW(IntPtr hwnd, string? rootPath, uint flags);

    private static (long Bytes, int Items) QueryRecycleBin()
    {
        long bytes = 0;
        long items = 0;

        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue;

                var info = new ShQueryRbInfo { Size = Marshal.SizeOf<ShQueryRbInfo>() };
                if (SHQueryRecycleBinW(drive.RootDirectory.FullName, ref info) != 0) continue;

                bytes += info.Bytes;
                items += info.Items;
            }
            catch
            {
                // ignore inaccessible drives
            }
        }

        return (bytes, (int)Math.Min(int.MaxValue, items));
    }

    private static bool EmptyRecycleBin()
    {
        const uint noConfirmation = 0x00000001;
        const uint noProgressUi = 0x00000002;
        const uint noSound = 0x00000004;

        try
        {
            return SHEmptyRecycleBinW(IntPtr.Zero, null, noConfirmation | noProgressUi | noSound) >= 0;
        }
        catch
        {
            return false;
        }
    }
}
