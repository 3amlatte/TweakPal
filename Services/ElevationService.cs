using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using TweakPal.Infrastructure;
using TweakPal.Models;

namespace TweakPal.Services;

/// <summary>Starts the app again with administrator rights to perform driver operations.</summary>
public static class ElevationService
{
    public static bool IsElevated => WindowsUpdateService.IsElevated;

    public static async Task<PlanResult> ExecuteAsync(InstallPlan plan, IProgress<PlanStatus>? progress = null,
        CancellationToken ct = default)
    {
        var folder = Path.Combine(Path.GetTempPath(), "TweakPal");
        Directory.CreateDirectory(folder);

        var stamp = $"{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..6]}";
        var planPath = Path.Combine(folder, $"plan-{stamp}.json");
        var statusPath = Path.Combine(folder, $"plan-{stamp}.status.json");
        var resultPath = Path.Combine(folder, $"plan-{stamp}.result.json");

        File.WriteAllText(planPath, JsonSerializer.Serialize(plan, PlanJson.Options));

        var exePath = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exePath))
        {
            return new PlanResult { Success = false, Error = "Could not locate the TweakPal executable." };
        }

        var psi = new ProcessStartInfo
        {
            FileName = exePath,
            Arguments = $"--apply-plan \"{planPath}\"",
            UseShellExecute = true,
            Verb = "runas",
            WorkingDirectory = AppContext.BaseDirectory
        };

        Process? process;
        try
        {
            process = Process.Start(psi);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return new PlanResult { Success = false, Error = "Administrator permission was denied." };
        }
        catch (Exception ex)
        {
            return new PlanResult { Success = false, Error = $"Could not start the privileged helper: {ex.Message}" };
        }

        if (process is null)
            return new PlanResult { Success = false, Error = "Could not start the privileged helper." };

        using (process)
        {
            progress?.Report(new PlanStatus
            {
                Total = plan.Items.Count,
                Message = "Waiting for administrator approval…",
                Percent = 0
            });

            try
            {
                while (!process.HasExited)
                {
                    var status = TryRead<PlanStatus>(statusPath);
                    if (status is not null) progress?.Report(status);
                    await Task.Delay(250, ct);
                }
            }
            catch (OperationCanceledException)
            {
                AppLog.Warn("Stopped waiting for the elevated helper; it may still be running.");
                throw;
            }
        }

        var finalStatus = TryRead<PlanStatus>(statusPath);
        if (finalStatus is not null) progress?.Report(finalStatus);

        var result = TryRead<PlanResult>(resultPath);
        if (result is null)
        {
            return new PlanResult
            {
                Success = false,
                Error = "The privileged helper did not report a result. Check the application log for details."
            };
        }

        TryDelete(planPath);
        TryDelete(statusPath);
        return result;
    }

    private static T? TryRead<T>(string path) where T : class
    {
        try
        {
            if (!File.Exists(path)) return null;
            var json = File.ReadAllText(path);
            return string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<T>(json, PlanJson.Options);
        }
        catch
        {
            return null;
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* ignore */ }
    }
}
