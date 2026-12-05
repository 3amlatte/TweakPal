using TweakPal.Infrastructure;
using TweakPal.Models;

namespace TweakPal.Services;

/// <summary>Headless maintenance scan used by the scheduled task (--maintenance).</summary>
public static class MaintenanceRunner
{
    public static async Task<int> RunAsync()
    {
        var started = DateTime.Now;

        try
        {
            AppLog.Info("Scheduled maintenance scan started.");

            var scan = await new ScanService().ScanAsync(
                new ScanOptions { CheckCatalog = true, CheckWindowsUpdate = true, MaxCatalogDevices = 40 },
                null, CancellationToken.None);

            var cleaner = new CleanerService();
            var categories = cleaner.CreateCategories();
            var clean = await cleaner.ScanAsync(categories, null, CancellationToken.None);
            long selectedJunk = categories.Where(c => c.IsSelected)
                .Sum(c => clean.Measurements.TryGetValue(c.Id, out var m) ? m.Bytes : 0);
            int selectedFiles = categories.Where(c => c.IsSelected)
                .Sum(c => clean.Measurements.TryGetValue(c.Id, out var m) ? m.Files : 0);

            var lines = new List<string>
            {
                $"TweakPal maintenance report — {started:yyyy-MM-dd HH:mm}",
                $"Completed     : {DateTime.Now:HH:mm:ss}",
                $"Devices       : {scan.Devices.Count}",
                $"Outdated      : {scan.OutdatedCount}",
                $"Up to date    : {scan.UpToDateCount}",
                $"Junk selected : {Fmt.Bytes(selectedJunk)} in {selectedFiles:N0} files",
                $"Junk found    : {Fmt.Bytes(clean.TotalBytes)} in {clean.TotalItems:N0} files (including Recycle Bin)",
                string.Empty
            };

            foreach (var device in scan.Devices.Where(d => d.HasUpdate))
                lines.Add($"  driver  {device.Name}: {device.VersionText} → {device.NewVersionText} ({device.SizeText})");

            foreach (var category in categories)
            {
                if (!clean.Measurements.TryGetValue(category.Id, out var measurement) || measurement.Bytes <= 0)
                    continue;

                lines.Add($"  clean   {category.Name}: {Fmt.Bytes(measurement.Bytes)} ({measurement.Files:N0} files)");
            }

            var reportPath = Path.Combine(AppLog.Directory, "maintenance-report.txt");
            Directory.CreateDirectory(AppLog.Directory);
            File.WriteAllLines(reportPath, lines);

            AppLog.Info($"Scheduled maintenance finished: {scan.OutdatedCount} outdated drivers, " +
                        $"junk {Fmt.Bytes(selectedJunk)}. Report: {reportPath}");

            return 0;
        }
        catch (Exception ex)
        {
            AppLog.Error("Scheduled maintenance failed", ex);
            return 1;
        }
    }
}
