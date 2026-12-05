using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using TweakPal.Infrastructure;

namespace TweakPal.Services;

/// <summary>Runs small, read-only PowerShell probes used by the tools pages.</summary>
public static class PowerShellRunner
{
    public static async Task<(int Code, string Output, string Error)> RunAsync(string script,
        int timeoutMs = 90_000, CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        psi.ArgumentList.Add("-NoProfile");
        psi.ArgumentList.Add("-NonInteractive");
        psi.ArgumentList.Add("-ExecutionPolicy");
        psi.ArgumentList.Add("Bypass");
        psi.ArgumentList.Add("-Command");
        psi.ArgumentList.Add("[Console]::OutputEncoding=[Text.Encoding]::UTF8; " + script);

        Process? process;
        try
        {
            process = Process.Start(psi);
        }
        catch (Win32Exception ex)
        {
            return (-1, string.Empty, ex.Message);
        }

        if (process is null) return (-1, string.Empty, "Could not start PowerShell.");

        using (process)
        {
            var stdout = process.StandardOutput.ReadToEndAsync(ct);
            var stderr = process.StandardError.ReadToEndAsync(ct);

            try
            {
                await process.WaitForExitAsync(ct).WaitAsync(TimeSpan.FromMilliseconds(timeoutMs), ct);
            }
            catch (TimeoutException)
            {
                TryKill(process);
                return (-1, string.Empty, "The system query timed out.");
            }
            catch (OperationCanceledException)
            {
                TryKill(process);
                throw;
            }

            string output;
            string error;
            try
            {
                output = (await stdout).Trim();
                error = (await stderr).Trim();
            }
            catch (OperationCanceledException)
            {
                TryKill(process);
                throw;
            }

            return (process.ExitCode, output, error);
        }
    }

    public static (int Code, string Output, string Error) RunSync(string script, int timeoutMs = 90_000)
        => RunAsync(script, timeoutMs, CancellationToken.None).GetAwaiter().GetResult();

    public static string CleanError(string error, string output)
    {
        var text = string.IsNullOrWhiteSpace(error) ? output : error;
        var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0)
            .Take(4);

        var joined = string.Join(" ", lines);
        if (joined.Length > 300) joined = joined[..300] + "…";
        AppLog.Warn($"PowerShell query failed: {joined}");
        return joined;
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch
        {
            // The process already exited.
        }
    }
}
