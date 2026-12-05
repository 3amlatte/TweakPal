using System.Diagnostics;

namespace TweakPal.Services;

public static class ToolRunner
{
    public static string PnPUtil => Path.Combine(Environment.SystemDirectory, "pnputil.exe");
    public static string Expand => Path.Combine(Environment.SystemDirectory, "expand.exe");

    public static (int ExitCode, string Output) Run(string fileName, string arguments, int timeoutMs = 600_000,
        CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo(fileName, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        using var process = Process.Start(psi) ?? throw new InvalidOperationException($"Could not start {fileName}.");
        var stdout = process.StandardOutput.ReadToEndAsync(ct);
        var stderr = process.StandardError.ReadToEndAsync(ct);

        if (!process.WaitForExit(timeoutMs))
        {
            try { process.Kill(entireProcessTree: true); } catch { /* ignore */ }
            throw new TimeoutException($"{Path.GetFileName(fileName)} did not finish in time.");
        }

        var output = $"{stdout.GetAwaiter().GetResult()}{Environment.NewLine}{stderr.GetAwaiter().GetResult()}".Trim();
        return (process.ExitCode, output);
    }
}
