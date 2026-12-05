using System.Diagnostics;
using System.Text.RegularExpressions;
using TweakPal.Infrastructure;
using TweakPal.Models;

namespace TweakPal.Services;

/// <summary>Runs a full scan: local devices, Windows Update, then the Microsoft Update Catalog.</summary>
public sealed class ScanService
{
    private readonly DeviceScanner _scanner = new();
    private readonly CatalogService _catalog = new();

    public async Task<ScanResult> ScanAsync(ScanOptions options, IProgress<ScanProgress>? progress = null,
        CancellationToken ct = default)
    {
        var startedAt = DateTime.Now;
        var stopwatch = Stopwatch.StartNew();
        var warnings = new List<string>();

        progress?.Report(new ScanProgress(2, "Enumerating hardware…", "devices"));
        var devices = await Task.Run(
            () => _scanner.Scan(message => progress?.Report(new ScanProgress(4, message, "devices")), ct), ct);

        progress?.Report(new ScanProgress(18, $"{devices.Count} devices detected", "devices"));

        int wuaCount = 0;
        if (options.CheckWindowsUpdate)
        {
            progress?.Report(new ScanProgress(22, "Checking Windows Update…", "windowsupdate"));
            var updates = await WindowsUpdateService.SearchDriverUpdatesAsync(ct);
            wuaCount = updates.Count;
            ApplyWindowsUpdateMatches(devices, updates);
            progress?.Report(new ScanProgress(38,
                wuaCount > 0 ? $"{wuaCount} Windows Update driver(s) found" : "Windows Update has no driver updates",
                "windowsupdate"));
        }

        int catalogChecked = 0;
        if (options.CheckCatalog)
        {
            var candidates = devices
                .Where(d => d.HasHardwareId)
                .OrderBy(d => DeviceVisuals.ScanPriority(d.ClassName))
                .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                .Take(options.MaxCatalogDevices)
                .ToList();

            int total = candidates.Count;
            int done = 0;

            if (total > 0)
            {
                progress?.Report(new ScanProgress(40, "Checking the Microsoft Update Catalog…", "catalog"));
                using var gate = new SemaphoreSlim(6);

                var tasks = candidates.Select(async device =>
                {
                    await gate.WaitAsync(ct);
                    try
                    {
                        var found = await _catalog.FindLatestAsync(device, ct);
                        if (found is not null)
                        {
                            bool newer = string.IsNullOrEmpty(device.Version)
                                         || DriverVersion.Compare(found.Version, device.Version) > 0;

                            // Keep whichever source offers the newer package.
                            if (newer && (!device.HasUpdate || DriverVersion.Compare(found.Version, device.NewVersion) > 0))
                                ApplyCatalogMatch(device, found);
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        lock (warnings) warnings.Add($"{device.Name}: {ex.Message}");
                    }
                    finally
                    {
                        gate.Release();
                    }

                    int current = Interlocked.Increment(ref done);
                    int percent = 40 + (int)(57.0 * current / total);
                    progress?.Report(new ScanProgress(percent,
                        $"Checking driver database…  {current}/{total}", "catalog"));
                });

                await Task.WhenAll(tasks);
            }

            catalogChecked = total;
        }

        progress?.Report(new ScanProgress(98, "Finalizing results…", "finalize"));

        foreach (var device in devices)
        {
            device.ResetUpdateState();
            device.IsSelected = device.HasUpdate;
        }

        var ordered = devices
            .OrderBy(d => d.HasUpdate ? 0 : d.IsUnknown ? 1 : 2)
            .ThenBy(d => DeviceVisuals.ScanPriority(d.ClassName))
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        stopwatch.Stop();
        progress?.Report(new ScanProgress(100, "Scan complete", "done"));

        AppLog.Info($"Scan finished in {stopwatch.Elapsed.TotalSeconds:0.0}s: {ordered.Count} devices, " +
                    $"{ordered.Count(d => d.HasUpdate)} outdated, {wuaCount} from Windows Update, " +
                    $"{catalogChecked} catalog lookups.");

        return new ScanResult
        {
            Devices = ordered,
            StartedAt = startedAt,
            Duration = stopwatch.Elapsed,
            WindowsUpdateCount = wuaCount,
            CatalogChecked = catalogChecked,
            Warning = warnings.Count > 0 ? string.Join(" · ", warnings.Take(3)) : null
        };
    }

    private static void ApplyCatalogMatch(DeviceDriver device, CatalogDriver found)
    {
        device.ApplyUpdate(
            found.Version,
            found.VersionDate,
            UpdateSource.Catalog,
            found.UpdateId,
            found.Title,
            string.Empty,
            string.Empty,
            string.Empty,
            found.SizeBytes,
            found.Manufacturer,
            found.Model);
    }

    private static void ApplyWindowsUpdateMatches(IReadOnlyList<DeviceDriver> devices, List<WuaDriverUpdate> updates)
    {
        foreach (var update in updates)
        {
            var device = MatchDevice(devices, update);
            if (device is null) continue;

            var version = ExtractVersion(update.Title);
            if (version is null) continue;
            if (!string.IsNullOrEmpty(device.Version) && DriverVersion.Compare(version, device.Version) <= 0) continue;

            if (device.HasUpdate && DriverVersion.Compare(version, device.NewVersion) <= 0) continue;

            device.ApplyUpdate(
                version,
                update.VersionDate,
                UpdateSource.WindowsUpdate,
                update.UpdateId,
                update.Title,
                string.Empty,
                string.Empty,
                string.Empty,
                update.Size,
                update.Manufacturer,
                update.Model);
        }
    }

    private static DeviceDriver? MatchDevice(IReadOnlyList<DeviceDriver> devices, WuaDriverUpdate update)
    {
        if (!string.IsNullOrWhiteSpace(update.HardwareId))
        {
            var target = NormalizeHardwareId(update.HardwareId);
            if (target.Length > 3)
            {
                foreach (var device in devices)
                {
                    foreach (var hwid in device.HardwareIds)
                    {
                        var candidate = NormalizeHardwareId(hwid);
                        if (candidate.Length > 3 &&
                            (candidate.StartsWith(target, StringComparison.Ordinal) ||
                             target.StartsWith(candidate, StringComparison.Ordinal)))
                        {
                            return device;
                        }
                    }
                }
            }
        }

        // Fall back to a model-name match ("Intel Corporation - Bluetooth - 23.60.0.1").
        var title = update.Title;
        return devices.FirstOrDefault(d =>
            d.Name.Length > 4 && title.Contains(d.Name, StringComparison.OrdinalIgnoreCase));
    }

    private static string NormalizeHardwareId(string id)
    {
        var value = id.Trim().ToLowerInvariant();
        int cut = value.IndexOf("&subsys", StringComparison.Ordinal);
        if (cut > 0) value = value[..cut];
        cut = value.IndexOf("&rev", StringComparison.Ordinal);
        if (cut > 0) value = value[..cut];
        return value;
    }

    private static string? ExtractVersion(string title)
    {
        var matches = Regex.Matches(title, @"\d+(?:\.\d+){1,3}");
        if (matches.Count == 0) return null;

        string? best = null;
        foreach (Match match in matches)
        {
            if (match.Value.Count(c => c == '.') >= 2) best = match.Value;
        }

        return best ?? matches[matches.Count - 1].Value;
    }
}
