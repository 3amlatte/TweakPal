using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using TweakPal.Infrastructure;

namespace TweakPal.Services;

public enum ElevatedTool
{
    Sfc,
    Dism,
    Defrag,
    FlushDns,
    ResetWinsock,
    ResetTcp,
    RenewDhcp
}

public sealed record ElevatedToolResult(bool Success, int ExitCode, string Log, string Message);

/// <summary>Runs a small whitelist of repair/maintenance commands elevated and streams their output.</summary>
public sealed class ElevatedToolService
{
    private static readonly ConcurrentDictionary<string, byte> Active = new(StringComparer.OrdinalIgnoreCase);

    public async Task<ElevatedToolResult> RunAsync(ElevatedTool tool, string? argument = null,
        IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var key = $"{tool}|{argument}";
        if (!Active.TryAdd(key, 0))
            return new ElevatedToolResult(false, -1, string.Empty, "That task is already running.");

        try
        {
            return await RunCoreAsync(tool, argument, progress, ct).ConfigureAwait(false);
        }
        finally
        {
            Active.TryRemove(key, out _);
        }
    }

    private async Task<ElevatedToolResult> RunCoreAsync(ElevatedTool tool, string? argument,
        IProgress<string>? progress, CancellationToken ct)
    {
        var folder = Path.Combine(Path.GetTempPath(), "TweakPal", "tools");
        Directory.CreateDirectory(folder);
        var logPath = Path.Combine(folder, $"tool-{tool}-{Guid.NewGuid():N}.log");
        await File.WriteAllTextAsync(logPath, string.Empty, ct).ConfigureAwait(false);

        var exePath = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exePath))
            return new ElevatedToolResult(false, -1, string.Empty, "Could not locate the TweakPal executable.");

        bool elevated = ElevationService.IsElevated;
        var arguments = $"{ElevatedToolRunner.Command} {tool} \"{argument ?? string.Empty}\" " +
                        $"\"{logPath}\" \"{folder}\"";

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
            return new ElevatedToolResult(false, -1, string.Empty, "Administrator permission was denied.");
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not start the {tool} helper: {ex.Message}");
            return new ElevatedToolResult(false, -1, string.Empty, ex.Message);
        }

        if (process is null)
            return new ElevatedToolResult(false, -1, string.Empty, "The maintenance helper could not be started.");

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
                    return new ElevatedToolResult(false, -1, text,
                        "Stopped watching. The elevated task continues in the background.");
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

            var message = Describe(tool, exitCode);
            AppLog.Info($"{tool}: exit {exitCode}: {message}");
            return new ElevatedToolResult(exitCode == 0, exitCode, log, message);
        }
        finally
        {
            process.Dispose();
        }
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

    internal static string Describe(ElevatedTool tool, int exitCode) => tool switch
    {
        ElevatedTool.Sfc when exitCode == 0 => "System File Checker finished. Review the log for details.",
        ElevatedTool.Dism when exitCode == 0 => "Windows image repair completed.",
        ElevatedTool.Defrag when exitCode == 0 => "Volume optimization completed.",
        ElevatedTool.FlushDns when exitCode == 0 => "DNS cache flushed.",
        ElevatedTool.ResetWinsock when exitCode == 0 => "Winsock reset. Restart Windows to finish.",
        ElevatedTool.ResetTcp when exitCode == 0 => "TCP/IP stack reset. Restart Windows to finish.",
        ElevatedTool.RenewDhcp when exitCode == 0 => "DHCP lease renewed.",
        _ => $"{tool} exited with code {exitCode}. Review the log for details."
    };

    internal static bool IsKnown(ElevatedTool tool) => Enum.IsDefined(tool);
}

/// <summary>Elevated helper for the tool runner.</summary>
public static class ElevatedToolRunner
{
    public const string Command = "--run-tool";

    public static bool IsCommand(string[] args)
        => args.Any(a => a.Equals(Command, StringComparison.OrdinalIgnoreCase));

    public static async Task<int> RunAsync(string[] args)
    {
        int index = Array.FindIndex(args, a => a.Equals(Command, StringComparison.OrdinalIgnoreCase));
        if (index < 0 || args.Length <= index + 4) return 2;

        if (!Enum.TryParse<ElevatedTool>(args[index + 1], ignoreCase: true, out var tool) ||
            !ElevatedToolService.IsKnown(tool))
            return 2;

        var argument = args[index + 2];
        var logPath = args[index + 3];
        var root = Path.GetFullPath(args[index + 4]);
        if (!ElevatedToolService.IsKnown(tool)) return 2;

        var fullLog = Path.GetFullPath(logPath);
        if (!fullLog.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            return 2;

        await using var writer = new StreamWriter(fullLog, append: false, new UTF8Encoding(false))
        {
            AutoFlush = true
        };

        var (exe, arguments) = Build(tool, argument);
        if (exe.Length == 0)
        {
            await writer.WriteLineAsync($"Unsupported task: {tool}").ConfigureAwait(false);
            return 2;
        }

        await writer.WriteLineAsync($"TweakPal · {tool}").ConfigureAwait(false);
        await writer.WriteLineAsync().ConfigureAwait(false);

        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.Latin1,
            StandardErrorEncoding = Encoding.Latin1
        };

        foreach (var arg in arguments) psi.ArgumentList.Add(arg);

        Process? process;
        try
        {
            process = Process.Start(psi);
        }
        catch (Exception ex)
        {
            await writer.WriteLineAsync($"Could not start {exe}: {ex.Message}").ConfigureAwait(false);
            return 1;
        }

        if (process is null)
        {
            await writer.WriteLineAsync($"{exe} could not be started.").ConfigureAwait(false);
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
            await process.WaitForExitAsync().ConfigureAwait(false);
            process.WaitForExit();

            await writer.WriteLineAsync().ConfigureAwait(false);
            await writer.WriteLineAsync($"Exit code: {process.ExitCode}").ConfigureAwait(false);
            return process.ExitCode;
        }
    }

    private static (string Exe, string[] Args) Build(ElevatedTool tool, string argument) => tool switch
    {
        ElevatedTool.Sfc => ("sfc.exe", ["/scannow"]),
        ElevatedTool.Dism => ("dism.exe", ["/Online", "/Cleanup-Image", "/RestoreHealth"]),
        ElevatedTool.Defrag when IsDrive(argument) => ("defrag.exe", [argument, "/O", "/V"]),
        ElevatedTool.FlushDns => ("ipconfig.exe", ["/flushdns"]),
        ElevatedTool.ResetWinsock => ("netsh.exe", ["winsock", "reset"]),
        ElevatedTool.ResetTcp => ("netsh.exe", ["int", "ip", "reset"]),
        ElevatedTool.RenewDhcp => ("ipconfig.exe", ["/renew"]),
        _ => (string.Empty, [])
    };

    private static bool IsDrive(string value)
    {
        var letter = value.Trim().TrimEnd('\\', ':');
        return letter.Length == 1 && char.IsAsciiLetter(letter[0]);
    }
}
