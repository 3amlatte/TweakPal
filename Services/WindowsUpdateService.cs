using System.Runtime.InteropServices;
using TweakPal.Infrastructure;
using TweakPal.Models;

namespace TweakPal.Services;

public sealed record WuaDriverUpdate(
    string UpdateId,
    string Title,
    string HardwareId,
    string DriverClass,
    string Manufacturer,
    string Model,
    DateTime? VersionDate,
    long Size);

/// <summary>Queries the Windows Update Agent for driver-class updates.</summary>
public static class WindowsUpdateService
{
    private const string MicrosoftUpdateServiceId = "7971f918-a847-4430-9279-4a52d1efe18d";
    private const string DriverCriteria = "IsInstalled=0 and Type='Driver' and IsHidden=0";

    public static async Task<List<WuaDriverUpdate>> SearchDriverUpdatesAsync(CancellationToken ct = default)
    {
        var work = Task.Run(() => SearchCore(), ct);
        var timeout = Task.Delay(TimeSpan.FromSeconds(75), ct);
        var finished = await Task.WhenAny(work, timeout);
        if (finished != work)
        {
            AppLog.Warn("Windows Update driver search timed out.");
            return [];
        }

        try
        {
            return await work;
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Windows Update driver search failed: {ex.Message}");
            return [];
        }
    }

    private static List<WuaDriverUpdate> SearchCore()
    {
        var results = new List<WuaDriverUpdate>();
        var sessionType = Type.GetTypeFromProgID("Microsoft.Update.Session");
        if (sessionType is null)
        {
            AppLog.Warn("Windows Update Agent is not available on this system.");
            return results;
        }

        dynamic session = Activator.CreateInstance(sessionType)!;
        dynamic searcher = session.CreateUpdateSearcher();
        dynamic? result = null;

        try
        {
            searcher.ServerSelection = 3; // ssOthers
            searcher.ServiceID = MicrosoftUpdateServiceId;
            result = searcher.Search(DriverCriteria);
            AppLog.Info("Windows Update: searched Microsoft Update for drivers.");
        }
        catch (Exception ex)
        {
            AppLog.Info($"Microsoft Update service unavailable ({ex.Message}); using the default Windows Update service.");
            try
            {
                searcher = session.CreateUpdateSearcher();
                result = searcher.Search(DriverCriteria);
            }
            catch (Exception inner)
            {
                AppLog.Warn($"Windows Update search failed: {inner.Message}");
                return results;
            }
        }

        if (result is null) return results;

        foreach (dynamic update in result.Updates)
        {
            try
            {
                string id = update.Identity.UpdateID;
                if (string.IsNullOrWhiteSpace(id)) continue;

                long size = 0;
                try { size = Convert.ToInt64(update.MaxDownloadSize); } catch { /* ignore */ }

                DateTime? versionDate = null;
                try
                {
                    var raw = update.DriverVerDate;
                    if (raw is DateTime dt && dt.Year > 1990) versionDate = dt;
                }
                catch { /* ignore */ }

                results.Add(new WuaDriverUpdate(
                    id,
                    (string?)update.Title ?? "Driver update",
                    (string?)update.DriverHardwareID ?? string.Empty,
                    (string?)update.DriverClass ?? string.Empty,
                    (string?)update.DriverProvider ?? string.Empty,
                    (string?)update.DriverModel ?? string.Empty,
                    versionDate,
                    size));
            }
            catch (Exception ex)
            {
                AppLog.Warn($"Could not read a Windows Update entry: {ex.Message}");
            }
        }

        AppLog.Info($"Windows Update returned {results.Count} driver update(s).");
        return results;
    }

    /// <summary>Downloads and installs a Windows Update driver. Must run elevated.</summary>
    public static Task<(bool Success, bool RebootRequired, string Message)> InstallAsync(string updateId,
        CancellationToken ct = default) => Task.Run(() => InstallCore(updateId), ct);

    private static (bool Success, bool RebootRequired, string Message) InstallCore(string updateId)
    {
        try
        {
            var sessionType = Type.GetTypeFromProgID("Microsoft.Update.Session");
            if (sessionType is null) return (false, false, "Windows Update Agent is unavailable.");

            dynamic session = Activator.CreateInstance(sessionType)!;
            dynamic searcher = session.CreateUpdateSearcher();
            dynamic result = searcher.Search(DriverCriteria);

            object? match = null;
            foreach (dynamic update in result.Updates)
            {
                if (string.Equals((string)update.Identity.UpdateID, updateId, StringComparison.OrdinalIgnoreCase))
                {
                    match = update;
                    break;
                }
            }

            if (match is null)
                return (false, false, "This driver is no longer offered by Windows Update.");

            var collectionType = Type.GetTypeFromProgID("Microsoft.Update.UpdateColl");
            if (collectionType is null) return (false, false, "Could not create an update collection.");
            dynamic collection = Activator.CreateInstance(collectionType)!;
            collection.Add(match);

            dynamic downloader = session.CreateUpdateDownloader();
            downloader.Updates = collection;
            dynamic downloadResult = downloader.Download();
            int downloadCode = Convert.ToInt32(downloadResult.ResultCode);
            if (downloadCode is not (2 or 3))
                return (false, false, $"Windows Update download failed (code {downloadCode}).");

            dynamic installer = session.CreateUpdateInstaller();
            installer.Updates = collection;
            dynamic installResult = installer.Install();
            int installCode = Convert.ToInt32(installResult.ResultCode);
            bool reboot = Convert.ToBoolean(installResult.RebootRequired);
            bool ok = installCode is 2 or 3;
            return (ok, reboot, ok
                ? "Installed through Windows Update."
                : $"Windows Update install failed (code {installCode}).");
        }
        catch (Exception ex)
        {
            return (false, false, ex.Message);
        }
    }

    public static bool IsElevated
    {
        get
        {
            try
            {
                using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
                var principal = new System.Security.Principal.WindowsPrincipal(identity);
                return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }
    }
}
