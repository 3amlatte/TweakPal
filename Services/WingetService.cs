using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using TweakPal.Infrastructure;
using TweakPal.Models;

namespace TweakPal.Services;

public sealed record WingetScanResult(
    bool Available,
    string Version,
    List<WingetUpdate> Updates,
    string Message,
    bool Success = true);

/// <summary>Reads available upgrades from winget and runs silent upgrades.</summary>
public sealed class WingetService
{
    private const int UpgradeTimeoutMs = 30 * 60 * 1000;
    private const string UpgradeCommand = "upgrade --include-unknown --accept-source-agreements --disable-interactivity";

    private static readonly Regex AnsiEscape = new(@"\x1B\[[0-?]*[ -/]*[@-~]", RegexOptions.Compiled);

    private readonly string? _wingetPath;

    public WingetService()
    {
        _wingetPath = FindWinget();
    }

    public bool IsAvailable => _wingetPath is not null;
    public string? ExecutablePath => _wingetPath;

    public async Task<WingetScanResult> GetUpdatesAsync(CancellationToken ct = default)
    {
        if (_wingetPath is null)
        {
            return new WingetScanResult(false, string.Empty, [],
                "winget is not installed. Install or update App Installer from the Microsoft Store.", false);
        }

        string version = string.Empty;
        try
        {
            var versionResult = await RunAsync(_wingetPath, ["--version"], 20_000, ct);
            version = FirstMeaningfulLine(versionResult.Output);
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not read the winget version: {ex.Message}");
        }

        if (ct.IsCancellationRequested)
            return new WingetScanResult(true, version, [], "Update check cancelled.", false);

        var result = await RunAsync(_wingetPath, SplitArguments(UpgradeCommand), 180_000, ct);
        var text = string.IsNullOrWhiteSpace(result.Output) ? result.Error : result.Output;
        var updates = ParseUpdates(text);

        if (updates.Count > 0)
        {
            return new WingetScanResult(true, version, updates,
                $"{updates.Count} update{(updates.Count == 1 ? "" : "s")} available.");
        }

        if (result.Code == 0 || LooksLikeNoUpdates(text))
            return new WingetScanResult(true, version, [], "Everything is up to date.");

        var error = PowerShellRunner.CleanError(result.Error, result.Output);
        return new WingetScanResult(true, version, [],
            error.Length > 0 ? error : $"winget exited with code {result.Code}.", false);
    }

    public async Task<(bool Success, string Message)> UpgradeAsync(WingetUpdate update,
        CancellationToken ct = default)
    {
        if (_wingetPath is null) return (false, "winget is not installed.");

        var arguments = new List<string>
        {
            "upgrade",
            "--id", update.Id,
            "--exact",
            "--silent",
            "--include-unknown",
            "--accept-package-agreements",
            "--accept-source-agreements",
            "--disable-interactivity"
        };

        if (!string.IsNullOrWhiteSpace(update.Source))
        {
            arguments.Add("--source");
            arguments.Add(update.Source);
        }

        var result = await RunAsync(_wingetPath, arguments, UpgradeTimeoutMs, ct);
        var output = string.IsNullOrWhiteSpace(result.Output) ? result.Error : result.Output;

        if (ct.IsCancellationRequested)
            return (false, "Update cancelled.");

        if (result.Code is 0 or 3010 && !LooksLikeFailure(output))
            return (true, result.Code == 3010
                ? "Updated. A restart is required to finish."
                : "Updated successfully.");

        if (HasElevationProblem(output))
            return (false, "This package needs administrator rights. Use \"Update all (admin)\" or restart TweakPal as administrator.");

        var detail = CleanOutput(output);
        return (false, detail.Length > 0
            ? $"winget exited with code {result.Code}. {detail}"
            : $"winget exited with code {result.Code}.");
    }

    /// <summary>Starts winget elevated, updating every available package. Returns the running process.</summary>
    public Process? StartElevatedUpgradeAll(out string message)
    {
        message = string.Empty;
        if (_wingetPath is null)
        {
            message = "winget is not installed.";
            return null;
        }

        try
        {
            var psi = new ProcessStartInfo(_wingetPath)
            {
                UseShellExecute = true,
                Verb = "runas",
                Arguments = "upgrade --all --include-unknown --silent --accept-package-agreements " +
                            "--accept-source-agreements --disable-interactivity"
            };

            var process = Process.Start(psi);
            if (process is null)
            {
                message = "winget could not be started.";
                return null;
            }

            message = "A winget window is updating all packages. This can take several minutes.";
            return process;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            message = "Administrator permission was denied.";
            return null;
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not start elevated winget: {ex.Message}");
            message = ex.Message;
            return null;
        }
    }

    // ---------------------------------------------------------------- parsing

    /// <summary>Parses the fixed-width table printed by <c>winget upgrade</c>. Exposed for self-tests.</summary>
    public static List<WingetUpdate> ParseUpdates(string output)
    {
        var updates = new List<WingetUpdate>();
        if (string.IsNullOrWhiteSpace(output)) return updates;

        var cleaned = AnsiEscape.Replace(output, string.Empty)
            .Replace("\r\n", "\n")
            .Replace('\r', '\n');

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var lines = cleaned.Split('\n');

        int nameStart = -1, idStart = -1, versionStart = -1, availableStart = -1, sourceStart = -1;

        foreach (var raw in lines)
        {
            var line = raw.TrimEnd();
            if (line.Length == 0) continue;

            if (TryReadHeader(line, out var positions))
            {
                (nameStart, idStart, versionStart, availableStart, sourceStart) = positions;
                continue;
            }

            if (idStart < 0) continue;
            if (line.Trim().All(c => c is '-' or '=')) continue;

            var name = Slice(line, nameStart, idStart);
            var id = Slice(line, idStart, versionStart);
            var version = Slice(line, versionStart, availableStart);
            var available = Slice(line, availableStart, sourceStart);
            var source = Slice(line, sourceStart, int.MaxValue);

            if (id.Length == 0 || available.Length == 0) continue;
            if (available.StartsWith("upgrades", StringComparison.OrdinalIgnoreCase)) continue;

            var key = id + "|" + source;
            if (!seen.Add(key)) continue;

            updates.Add(new WingetUpdate
            {
                Name = name.Length > 0 ? name : id,
                Id = id,
                CurrentVersion = version.Length > 0 ? version : "Unknown",
                AvailableVersion = available,
                Source = source
            });
        }

        return updates;
    }

    private static bool TryReadHeader(string line, out (int Name, int Id, int Version, int Available, int Source) positions)
    {
        positions = default;
        if (!line.StartsWith("Name", StringComparison.Ordinal)) return false;

        int id = IndexOfToken(line, "Id", 4);
        if (id < 0) return false;

        int version = IndexOfToken(line, "Version", id + 2);
        if (version < 0) return false;

        int available = IndexOfToken(line, "Available", version + 7);
        if (available < 0) return false;

        int source = IndexOfToken(line, "Source", available + 9);
        if (source < 0) return false;

        positions = (0, id, version, available, source);
        return true;
    }

    private static int IndexOfToken(string text, string token, int start)
    {
        int index = text.IndexOf(token, Math.Min(start, text.Length), StringComparison.Ordinal);
        while (index >= 0)
        {
            bool left = index == 0 || !char.IsLetterOrDigit(text[index - 1]);
            int end = index + token.Length;
            bool right = end >= text.Length || !char.IsLetterOrDigit(text[end]);
            if (left && right) return index;
            index = text.IndexOf(token, index + 1, StringComparison.Ordinal);
        }

        return -1;
    }

    private static string Slice(string line, int start, int end)
    {
        if (start < 0 || start >= line.Length) return string.Empty;
        if (end <= start) return string.Empty;
        int max = Math.Min(end, line.Length);
        return line[start..max].Trim();
    }

    private static bool LooksLikeNoUpdates(string text)
        => text.Contains("No installed package", StringComparison.OrdinalIgnoreCase)
           || text.Contains("No applicable upgrade", StringComparison.OrdinalIgnoreCase)
           || text.Contains("No package found", StringComparison.OrdinalIgnoreCase)
           || text.Contains("No updates available", StringComparison.OrdinalIgnoreCase);

    private static bool LooksLikeFailure(string text)
        => text.Contains("failed", StringComparison.OrdinalIgnoreCase)
           || text.Contains("error", StringComparison.OrdinalIgnoreCase)
           || text.Contains("0x8A15", StringComparison.OrdinalIgnoreCase);

    private static bool HasElevationProblem(string text)
        => text.Contains("requires elevation", StringComparison.OrdinalIgnoreCase)
           || text.Contains("requires administrator", StringComparison.OrdinalIgnoreCase)
           || text.Contains("elevated", StringComparison.OrdinalIgnoreCase)
           || text.Contains("access is denied", StringComparison.OrdinalIgnoreCase);

    private static string CleanOutput(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;

        var cleaned = AnsiEscape.Replace(text, string.Empty)
            .ReplaceLineEndings(" ")
            .Trim();

        if (cleaned.Length > 260) cleaned = cleaned[..260] + "…";
        return cleaned;
    }

    private static string FirstMeaningfulLine(string text)
        => text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(l => AnsiEscape.Replace(l, string.Empty).Trim())
            .FirstOrDefault(l => l.Length > 0) ?? string.Empty;

    private static string[] SplitArguments(string command)
        => command.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    // ---------------------------------------------------------------- process

    private static async Task<(int Code, string Output, string Error)> RunAsync(string executable,
        IReadOnlyList<string> arguments, int timeoutMs, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        foreach (var argument in arguments) psi.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = psi };
        if (!process.Start()) return (-1, string.Empty, "winget could not be started.");

        var stdout = process.StandardOutput.ReadToEndAsync(ct);
        var stderr = process.StandardError.ReadToEndAsync(ct);

        try
        {
            await process.WaitForExitAsync(ct).WaitAsync(TimeSpan.FromMilliseconds(timeoutMs), ct);
        }
        catch (TimeoutException)
        {
            TryKill(process);
            return (-1, string.Empty, "winget timed out.");
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            throw;
        }

        return (process.ExitCode, await stdout, await stderr);
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch
        {
            // Already exited.
        }
    }

    public static string? FindWinget()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var candidate = Path.Combine(local, "Microsoft", "WindowsApps", "winget.exe");
        if (File.Exists(candidate)) return candidate;

        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var file = Path.Combine(directory.Trim(), "winget.exe");
                if (File.Exists(file)) return file;
            }
            catch
            {
                // Invalid PATH entry.
            }
        }

        return null;
    }
}
