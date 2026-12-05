using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using TweakPal.Infrastructure;

namespace TweakPal.Services;

public enum DriveRepairMode
{
    Check,
    Repair
}

public sealed record DriveRepairResult(bool Success, int ExitCode, string Log, string Message);

/// <summary>Runs chkdsk with elevation and streams its output into a temporary log.</summary>
public sealed class DiskRepairService
{
    private static readonly ConcurrentDictionary<string, byte> Active = new(StringComparer.OrdinalIgnoreCase);

    public async Task<DriveRepairResult> RunAsync(string driveLetter, DriveRepairMode mode, bool rescanBadSectors,
        IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var letter = NormalizeLetter(driveLetter);
        if (letter.Length != 1)
            return new DriveRepairResult(false, -1, string.Empty, "Choose a valid drive first.");

        if (!Active.TryAdd(letter, 0))
            return new DriveRepairResult(false, -1, string.Empty,
                "A check or repair is already running for this drive.");

        try
        {
            return await RunCoreAsync(letter, mode, rescanBadSectors, progress, ct).ConfigureAwait(false);
        }
        finally
        {
            Active.TryRemove(letter, out _);
        }
    }

    private async Task<DriveRepairResult> RunCoreAsync(string letter, DriveRepairMode mode, bool rescanBadSectors,
        IProgress<string>? progress, CancellationToken ct)
    {
        var folder = Path.Combine(Path.GetTempPath(), "TweakPal", "repair");
        Directory.CreateDirectory(folder);
        var logPath = Path.Combine(folder, $"repair-{letter}-{Guid.NewGuid():N}.log");
        await File.WriteAllTextAsync(logPath, string.Empty, ct).ConfigureAwait(false);

        var exePath = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exePath))
            return new DriveRepairResult(false, -1, string.Empty, "Could not locate the TweakPal executable.");

        bool elevated = ElevationService.IsElevated;
        var arguments = $"{DiskRepairRunner.Command} \"{letter}\" " +
                        $"{(mode == DriveRepairMode.Repair ? "repair" : "check")} \"{logPath}\" \"{folder}\"" +
                        (rescanBadSectors ? " --rescan" : string.Empty);

        var psi = new ProcessStartInfo(exePath)
        {
            Arguments = arguments,
            UseShellExecute = !elevated,
            Verb = elevated ? string.Empty : "runas",
            CreateNoWindow = elevated,
            WorkingDirectory = AppContext.BaseDirectory
        };

        Process? process;
        try
        {
            process = Process.Start(psi);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return new DriveRepairResult(false, -1, string.Empty, "Administrator permission was denied.");
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not start the drive repair helper: {ex.Message}");
            return new DriveRepairResult(false, -1, string.Empty, ex.Message);
        }

        if (process is null)
            return new DriveRepairResult(false, -1, string.Empty, "The repair helper could not be started.");

        try
        {
            var lastReported = string.Empty;
            while (!process.HasExited)
            {
                var text = ReadLog(logPath);
                if (text.Length > lastReported.Length)
                {
                    lastReported = text;
                    progress?.Report(text);
                }

                try
                {
                    await Task.Delay(700, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    // The elevated chkdsk must be allowed to finish; stop watching but do not kill it.
                    return new DriveRepairResult(false, -1, text,
                        "Stopped watching the repair. chkdsk continues in the background.");
                }
            }

            int exitCode;
            try
            {
                await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
                exitCode = process.ExitCode;
            }
            catch (InvalidOperationException)
            {
                exitCode = -1;
            }

            var log = ReadLog(logPath);
            if (log.Length > 0) progress?.Report(log);

            try { File.Delete(logPath); } catch { /* ignore */ }

            var message = Describe(mode, exitCode, log);
            AppLog.Info($"Drive repair {letter}: {mode} exit {exitCode}: {message}");
            return new DriveRepairResult(exitCode is 0 or 1 or 2 or 10, exitCode, log, message);
        }
        finally
        {
            process.Dispose();
        }
    }

    private static string NormalizeLetter(string driveLetter)
    {
        var letter = driveLetter.Trim().TrimEnd('\\', ':').ToUpperInvariant();
        return letter.Length == 1 && char.IsAsciiLetter(letter[0]) ? letter : string.Empty;
    }

    private static string ReadLog(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return reader.ReadToEnd();
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string Describe(DriveRepairMode mode, int exitCode, string log)
    {
        if (exitCode == 10 ||
            log.Contains("next time the system restarts", StringComparison.OrdinalIgnoreCase) ||
            log.Contains("at the next restart", StringComparison.OrdinalIgnoreCase))
            return "Windows scheduled the check for the next restart. Restart to complete the repair.";

        if (mode == DriveRepairMode.Check)
        {
            return exitCode switch
            {
                0 => "No file-system errors were found.",
                1 or 2 => "chkdsk found errors. Run the repair to fix them.",
                3 => "chkdsk could not check this drive.",
                _ => $"chkdsk exited with code {exitCode}."
            };
        }

        return exitCode switch
        {
            0 => "No problems were found. The drive is healthy.",
            1 => "Problems were found and repaired.",
            2 => "Repair completed, including cleanup.",
            3 => "chkdsk could not repair this drive. Back up your files and try again from Windows Recovery.",
            _ => $"chkdsk exited with code {exitCode}."
        };
    }
}

/// <summary>Elevated helper that runs chkdsk and writes its output for the TweakPal UI.</summary>
public static class DiskRepairRunner
{
    public const string Command = "--repair-volume";

    public static bool IsCommand(string[] args)
        => args.Any(a => a.Equals(Command, StringComparison.OrdinalIgnoreCase));

    public static async Task<int> RunAsync(string[] args)
    {
        int index = Array.FindIndex(args, a => a.Equals(Command, StringComparison.OrdinalIgnoreCase));
        if (index < 0 || args.Length <= index + 4) return 2;

        var letter = args[index + 1].Trim().TrimEnd('\\', ':').ToUpperInvariant();
        if (letter.Length != 1 || !char.IsAsciiLetter(letter[0])) return 2;

        bool repair = args[index + 2].Equals("repair", StringComparison.OrdinalIgnoreCase);
        bool rescan = args.Any(a => a.Equals("--rescan", StringComparison.OrdinalIgnoreCase));
        var logPath = args[index + 3];
        var repairRoot = Path.GetFullPath(args[index + 4]);
        var fullLogPath = Path.GetFullPath(logPath);
        if (!fullLogPath.StartsWith(repairRoot + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase))
            return 2;

        await using var writer = new StreamWriter(fullLogPath, append: false, new UTF8Encoding(false))
        {
            AutoFlush = true
        };

        await writer.WriteLineAsync($"TweakPal drive repair · {letter}:").ConfigureAwait(false);
        await writer.WriteLineAsync().ConfigureAwait(false);

        // The system volume cannot be dismounted while Windows is running.
        var systemLetter = Path.GetPathRoot(Environment.SystemDirectory)?
            .TrimEnd('\\', ':').ToUpperInvariant();
        if (repair && string.Equals(letter, systemLetter, StringComparison.OrdinalIgnoreCase))
        {
            await writer.WriteLineAsync(
                "This is the Windows system drive, so chkdsk cannot repair it while Windows is running.")
                .ConfigureAwait(false);
            await writer.WriteLineAsync("Scheduling a Windows check for the next restart…").ConfigureAwait(false);

            int scheduleCode = await RunToolAsync("chkntfs.exe", [$"{letter}:", "/c"], writer)
                .ConfigureAwait(false);

            if (scheduleCode == 0)
            {
                await writer.WriteLineAsync(
                    "Scheduled. Restart Windows and allow the disk check to finish before signing in.")
                    .ConfigureAwait(false);
                return 10;
            }

            await writer.WriteLineAsync($"Could not schedule the check (exit code {scheduleCode}).")
                .ConfigureAwait(false);
            return scheduleCode;
        }

        var psi = new ProcessStartInfo("chkdsk.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.Latin1,
            StandardErrorEncoding = Encoding.Latin1
        };

        psi.ArgumentList.Add($"{letter}:");
        if (repair)
        {
            psi.ArgumentList.Add("/f");
            psi.ArgumentList.Add("/x");
            if (rescan) psi.ArgumentList.Add("/r");
        }

        Process? process;
        try
        {
            process = Process.Start(psi);
        }
        catch (Exception ex)
        {
            await writer.WriteLineAsync($"Could not start chkdsk: {ex.Message}").ConfigureAwait(false);
            return 1;
        }

        if (process is null)
        {
            await writer.WriteLineAsync("chkdsk could not be started.").ConfigureAwait(false);
            return 1;
        }

        using (process)
        {
            var gate = new object();
            process.OutputDataReceived += (_, e) =>
            {
                if (e.Data is null) return;
                lock (gate) writer.WriteLine(e.Data);
            };
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is null) return;
                lock (gate) writer.WriteLine(e.Data);
            };

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            // Answer any "schedule this volume at restart?" prompt with Y. With /x this is
            // rarely needed, but it keeps the helper from waiting forever if Windows asks.
            try
            {
                await process.StandardInput.WriteLineAsync("Y").ConfigureAwait(false);
                process.StandardInput.Close();
            }
            catch (IOException)
            {
                // The process already closed its input.
            }

            await process.WaitForExitAsync().ConfigureAwait(false);

            // Drain the asynchronous output handlers before writing the trailer.
            process.WaitForExit();

            await writer.WriteLineAsync().ConfigureAwait(false);
            await writer.WriteLineAsync($"Exit code: {process.ExitCode}").ConfigureAwait(false);
            return process.ExitCode;
        }
    }

    private static async Task<int> RunToolAsync(string exe, IEnumerable<string> arguments, StreamWriter log)
    {
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.Latin1,
            StandardErrorEncoding = Encoding.Latin1
        };

        foreach (var argument in arguments) psi.ArgumentList.Add(argument);

        try
        {
            using var process = Process.Start(psi);
            if (process is null) return 1;

            var output = await process.StandardOutput.ReadToEndAsync().ConfigureAwait(false);
            var error = await process.StandardError.ReadToEndAsync().ConfigureAwait(false);
            await process.WaitForExitAsync().ConfigureAwait(false);

            if (output.Trim().Length > 0) await log.WriteLineAsync(output.Trim()).ConfigureAwait(false);
            if (error.Trim().Length > 0) await log.WriteLineAsync(error.Trim()).ConfigureAwait(false);
            return process.ExitCode;
        }
        catch (Exception ex)
        {
            await log.WriteLineAsync($"Could not start {exe}: {ex.Message}").ConfigureAwait(false);
            return 1;
        }
    }
}
