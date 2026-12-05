using System.Text;
using TweakPal.Infrastructure;

namespace TweakPal.Services;

public static class DriverInstaller
{
    public static (bool Success, bool RebootRequired, string Message) InstallInf(string infPath)
    {
        var (code, output) = ToolRunner.Run(ToolRunner.PnPUtil, $"/add-driver \"{infPath}\" /install", 600_000);
        bool ok = code == 0;
        bool reboot = output.Contains("reboot", StringComparison.OrdinalIgnoreCase)
                      || output.Contains("restart", StringComparison.OrdinalIgnoreCase);
        return (ok, reboot, Summarize(output, ok));
    }

    public static (bool Success, int Count, string Message) ExportAllDrivers(string targetDirectory)
    {
        Directory.CreateDirectory(targetDirectory);
        var (code, output) = ToolRunner.Run(ToolRunner.PnPUtil, $"/export-driver * \"{targetDirectory}\"", 900_000);
        bool ok = code == 0;

        int count = 0;
        var match = System.Text.RegularExpressions.Regex.Match(output, @"Total exported drivers:\s*(?<n>\d+)");
        if (match.Success && int.TryParse(match.Groups["n"].Value, out var parsedCount))
            count = parsedCount;
        if (count == 0 && Directory.Exists(targetDirectory))
            count = Directory.EnumerateFiles(targetDirectory, "*.inf", SearchOption.AllDirectories).Count();

        return (ok, count, Summarize(output, ok));
    }

    public static (bool Success, string Message) AddDrivers(string directory)
    {
        if (!Directory.Exists(directory))
            return (false, "The backup folder no longer exists.");

        var pattern = Path.Combine(directory, "*.inf");
        var (code, output) = ToolRunner.Run(ToolRunner.PnPUtil, $"/add-driver \"{pattern}\" /install /subdirs", 900_000);
        return (code == 0, Summarize(output, code == 0));
    }

    private static string Summarize(string output, bool success)
    {
        var lines = output
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith("Microsoft PnP Utility", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var text = string.Join("  ·  ", lines);
        if (text.Length > 400) text = text[..400] + "…";
        if (text.Length == 0) text = success ? "Driver installed." : "The driver could not be installed.";
        return text;
    }
}
