using System.Diagnostics;
using TweakPal.Infrastructure;

namespace TweakPal.Services;

/// <summary>Creates/removes a per-user weekly task that runs the headless maintenance scan.</summary>
public sealed class ScheduledTaskService
{
    public const string DefaultTaskName = "TweakPal Weekly Maintenance";

    public ScheduledTaskService(string? taskName = null)
    {
        TaskName = string.IsNullOrWhiteSpace(taskName) ? DefaultTaskName : taskName;
    }

    public string TaskName { get; }

    public bool IsInstalled()
    {
        var (code, _, _) = Run(["/Query", "/TN", TaskName]);
        return code == 0;
    }

    public (bool Ok, string Message) Create(string executablePath)
    {
        var (code, output, error) = Run(
        [
            "/Create",
            "/TN", TaskName,
            "/TR", $"\"{executablePath}\" --maintenance",
            "/SC", "WEEKLY",
            "/D", "SUN",
            "/ST", "12:00",
            "/F"
        ]);

        if (code == 0) return (true, "Weekly maintenance scan scheduled for Sundays at 12:00.");
        AppLog.Warn($"Could not create scheduled task: {error} {output}");
        return (false, Clean(error, output));
    }

    public (bool Ok, string Message) Delete()
    {
        var (code, output, error) = Run(["/Delete", "/TN", TaskName, "/F"]);
        if (code == 0) return (true, "Weekly maintenance scan removed.");
        return (false, Clean(error, output));
    }

    public (bool Ok, string Message) RunNow()
    {
        var (code, output, error) = Run(["/Run", "/TN", TaskName]);
        if (code == 0) return (true, "Maintenance scan started.");
        return (false, Clean(error, output));
    }

    private static (int Code, string Output, string Error) Run(IReadOnlyList<string> arguments)
    {
        try
        {
            var psi = new ProcessStartInfo("schtasks.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            foreach (var argument in arguments) psi.ArgumentList.Add(argument);

            using var process = Process.Start(psi);
            if (process is null) return (-1, string.Empty, "Could not start schtasks.exe.");

            string output = process.StandardOutput.ReadToEnd();
            string error = process.StandardError.ReadToEnd();
            process.WaitForExit(30_000);

            return (process.ExitCode, output.Trim(), error.Trim());
        }
        catch (Exception ex)
        {
            return (-1, string.Empty, ex.Message);
        }
    }

    private static string Clean(string error, string output)
    {
        var text = string.IsNullOrWhiteSpace(error) ? output : error;
        var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0)
            .Take(3);
        var joined = string.Join(" ", lines);
        return joined.Length > 240 ? joined[..240] + "…" : joined;
    }
}
