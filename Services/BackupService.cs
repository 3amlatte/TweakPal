using System.Globalization;
using System.Diagnostics;
using TweakPal.Infrastructure;
using TweakPal.Models;

namespace TweakPal.Services;

public sealed class DriverBackup
{
    public string Path { get; init; } = "";
    public string Name { get; init; } = "";
    public DateTime Created { get; init; }
    public int DriverCount { get; init; }
    public long SizeBytes { get; init; }

    public string CreatedText => Created.ToString("MMM d, yyyy  ·  HH:mm", CultureInfo.CurrentCulture);
    public string Summary => DriverCount == 0
        ? $"Empty  ·  {Fmt.Bytes(SizeBytes)}"
        : $"{DriverCount} driver package{(DriverCount == 1 ? "" : "s")}  ·  {Fmt.Bytes(SizeBytes)}";
}

public static class BackupService
{
    public static string Root { get; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TweakPal", "Backups");

    public static IReadOnlyList<DriverBackup> List()
    {
        var results = new List<DriverBackup>();
        try
        {
            if (!Directory.Exists(Root)) return results;
            foreach (var dir in Directory.EnumerateDirectories(Root))
            {
                try
                {
                    var files = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).ToList();
                    int infCount = files.Count(f => f.EndsWith(".inf", StringComparison.OrdinalIgnoreCase));
                    long size = 0;
                    foreach (var file in files)
                    {
                        try { size += new FileInfo(file).Length; } catch { /* ignore */ }
                    }

                    results.Add(new DriverBackup
                    {
                        Path = dir,
                        Name = System.IO.Path.GetFileName(dir),
                        Created = Directory.GetCreationTime(dir),
                        DriverCount = infCount,
                        SizeBytes = size
                    });
                }
                catch (Exception ex)
                {
                    AppLog.Warn($"Could not read backup {dir}: {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not list backups: {ex.Message}");
        }

        return results.OrderByDescending(b => b.Created).ToList();
    }

    public static Task<PlanResult> CreateAsync(IProgress<PlanStatus>? progress = null, CancellationToken ct = default)
    {
        var target = System.IO.Path.Combine(Root,
            DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture));
        var plan = new InstallPlan
        {
            Kind = PlanKind.Backup,
            TargetDir = target
        };
        return ElevationService.ExecuteAsync(plan, progress, ct);
    }

    public static Task<PlanResult> RestoreAsync(DriverBackup backup, IProgress<PlanStatus>? progress = null,
        CancellationToken ct = default)
    {
        var plan = new InstallPlan
        {
            Kind = PlanKind.Restore,
            TargetDir = backup.Path
        };
        return ElevationService.ExecuteAsync(plan, progress, ct);
    }

    public static void OpenFolder(string? path = null)
    {
        try
        {
            var target = path ?? Root;
            Directory.CreateDirectory(target);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{target}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not open the backup folder: {ex.Message}");
        }
    }

    public static void Delete(DriverBackup backup)
    {
        try
        {
            if (Directory.Exists(backup.Path)) Directory.Delete(backup.Path, recursive: true);
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not delete backup {backup.Path}: {ex.Message}");
        }
    }
}
