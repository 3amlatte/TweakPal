using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using TweakPal.Infrastructure;
using TweakPal.Models;

namespace TweakPal.Services;

public sealed class UninstallService
{
    private const string UninstallPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    public IReadOnlyList<InstalledProgram> Enumerate()
    {
        var programs = new List<InstalledProgram>();
        AddPrograms(RegistryHive.LocalMachine, RegistryView.Registry64, true, programs);
        AddPrograms(RegistryHive.LocalMachine, RegistryView.Registry32, true, programs);
        AddPrograms(RegistryHive.CurrentUser, RegistryView.Default, false, programs);

        return programs
            .GroupBy(p => $"{p.Name}|{p.Version}|{p.Publisher}", StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void AddPrograms(RegistryHive hive, RegistryView view, bool machine, List<InstalledProgram> output)
    {        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var root = baseKey.OpenSubKey(UninstallPath);
            if (root is null) return;

            foreach (var subName in root.GetSubKeyNames())
            {
                try
                {
                    using var key = root.OpenSubKey(subName);
                    if (key is null) continue;

                    var name = key.GetValue("DisplayName") as string;
                    if (string.IsNullOrWhiteSpace(name)) continue;

                    if (Convert.ToInt32(key.GetValue("SystemComponent") ?? 0, CultureInfo.InvariantCulture) == 1) continue;
                    if (!string.IsNullOrWhiteSpace(key.GetValue("ParentKeyName") as string)) continue;

                    var release = key.GetValue("ReleaseType") as string ?? string.Empty;
                    if (release.Contains("Update", StringComparison.OrdinalIgnoreCase) ||
                        release.Contains("Hotfix", StringComparison.OrdinalIgnoreCase))
                        continue;

                    long size = 0;
                    try
                    {
                        var estimated = key.GetValue("EstimatedSize");
                        if (estimated is not null) size = Convert.ToInt64(estimated, CultureInfo.InvariantCulture) * 1024;
                    }
                    catch { /* ignore */ }

                    DateTime? installDate = null;
                    var dateValue = key.GetValue("InstallDate") as string;
                    if (!string.IsNullOrWhiteSpace(dateValue) &&
                        DateTime.TryParseExact(dateValue, "yyyyMMdd", null,
                            System.Globalization.DateTimeStyles.None, out var parsed))
                        installDate = parsed;

                    output.Add(new InstalledProgram
                    {
                        Name = name.Trim(),
                        Version = (key.GetValue("DisplayVersion") as string ?? string.Empty).Trim(),
                        Publisher = (key.GetValue("Publisher") as string ?? string.Empty).Trim(),
                        InstallLocation = (key.GetValue("InstallLocation") as string ?? string.Empty).Trim(),
                        UninstallString = key.GetValue("UninstallString") as string ?? string.Empty,
                        QuietUninstallString = key.GetValue("QuietUninstallString") as string ?? string.Empty,
                        RegistryPath = $"{hive}\\{UninstallPath}\\{subName}",
                        SizeBytes = size,
                        InstallDate = installDate,
                        IsMachine = machine
                    });
                }
                catch (Exception ex)
                {
                    AppLog.Warn($"Could not read uninstall entry: {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not open the uninstall registry: {ex.Message}");
        }
    }

    public sealed record SilentUninstallInfo(bool Supported, string FileName, string Arguments, string Description);

    public SilentUninstallInfo GetSilentUninstall(InstalledProgram program)
    {
        if (!program.CanUninstall)
            return new(false, "", "", "This program does not provide an uninstall command.");

        var quiet = program.QuietUninstallString.Trim();
        if (quiet.Length > 0)
        {
            if (TryGetMsiGuid(quiet, out var quietGuid))
                return new(true, "msiexec.exe", $"/x {quietGuid} /quiet /norestart",
                    "Windows Installer (MSI) silent uninstall. Windows may still ask for administrator approval.");

            return new(true, "cmd.exe", $"/c {quiet}",
                "Vendor-provided silent uninstall command. Windows may still ask for administrator approval.");
        }

        if (TryGetMsiGuid(program.UninstallString, out var msiGuid))
            return new(true, "msiexec.exe", $"/x {msiGuid} /quiet /norestart",
                "Windows Installer (MSI) silent uninstall. Windows may still ask for administrator approval.");

        var executable = ExtractExecutable(program.UninstallString);
        if (executable is null)
            return new(false, "", "", "The uninstaller path could not be found. Use the manual option.");

        try
        {
            var name = Path.GetFileName(executable);
            var directory = Path.GetDirectoryName(executable) ?? "";

            bool inno = name.Equals("unins000.exe", StringComparison.OrdinalIgnoreCase)
                        || File.Exists(Path.Combine(directory, "unins000.dat"))
                        || File.Exists(Path.Combine(directory, "unins000.msg"));

            if (inno)
                return new(true, executable, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART",
                    "Inno Setup silent uninstall. Windows may still ask for administrator approval.");

            var info = FileVersionInfo.GetVersionInfo(executable);
            bool nsis = Contains(info.CompanyName, "Nullsoft")
                        || Contains(info.FileDescription, "Nullsoft")
                        || Contains(info.ProductName, "Nullsoft");

            if (nsis)
                return new(true, executable, "/S",
                    "NSIS silent uninstall. Windows may still ask for administrator approval.");
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not inspect uninstaller {executable}: {ex.Message}");
        }

        return new(false, "", "",
            "No reliable silent uninstall method was found for this app. Use the manual option.");
    }

    public Task<(bool Success, string Message)> RunSilentAsync(InstalledProgram program,
        CancellationToken ct = default)
        => Task.Run(() => RunSilent(program, ct), ct);

    private (bool Success, string Message) RunSilent(InstalledProgram program, CancellationToken ct)
    {
        var info = GetSilentUninstall(program);
        if (!info.Supported) return (false, info.Description);

        try
        {
            ct.ThrowIfCancellationRequested();

            var psi = new ProcessStartInfo(info.FileName, info.Arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            Process? process;
            try
            {
                process = Process.Start(psi);
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 740)
            {
                return RunElevated(info, ct);
            }

            if (process is null) return (false, "The uninstaller could not be started.");

            using (process)
            {
                var stdout = process.StandardOutput.ReadToEndAsync(ct);
                var stderr = process.StandardError.ReadToEndAsync(ct);

                if (!process.WaitForExit(600_000))
                    return (false, "The uninstaller is still running. Refresh the list later.");

                var output = $"{stdout.GetAwaiter().GetResult()} {stderr.GetAwaiter().GetResult()}".Trim();
                return Interpret(process.ExitCode, output);
            }
        }
        catch (OperationCanceledException)
        {
            return (false, "Uninstall cancelled.");
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return (false, "Administrator permission was denied.");
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Silent uninstall failed for {program.Name}: {ex.Message}");
            return (false, ex.Message);
        }
    }

    private static (bool Success, string Message) RunElevated(SilentUninstallInfo info, CancellationToken ct)
    {
        try
        {
            ct.ThrowIfCancellationRequested();

            var psi = new ProcessStartInfo(info.FileName, info.Arguments)
            {
                UseShellExecute = true,
                Verb = "runas"
            };

            using var process = Process.Start(psi);
            if (process is null) return (false, "The uninstaller could not be started.");

            if (!process.WaitForExit(600_000))
                return (false, "The uninstaller is still running. Refresh the list later.");

            return Interpret(process.ExitCode, string.Empty);
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return (false, "Administrator permission was denied.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static (bool Success, string Message) Interpret(int exitCode, string output)
    {
        if (exitCode is 0 or 3010)
        {
            return (true, exitCode == 3010
                ? "The uninstaller completed. A restart is required to finish."
                : "The uninstaller completed successfully.");
        }

        var detail = output.ReplaceLineEndings(" ").Trim();
        if (detail.Length > 200) detail = detail[..200] + "…";

        return (false, $"The uninstaller exited with code {exitCode}." +
                       (detail.Length > 0 ? $" {detail}" : string.Empty));
    }

    private static bool TryGetMsiGuid(string command, out string guid)
    {
        guid = string.Empty;
        if (!command.Contains("msiexec", StringComparison.OrdinalIgnoreCase)) return false;

        var match = Regex.Match(command, @"\{[0-9A-Fa-f\-]{36}\}");
        if (!match.Success) return false;

        guid = match.Value;
        return true;
    }

    private static string? ExtractExecutable(string command)
    {
        if (string.IsNullOrWhiteSpace(command)) return null;
        command = command.Trim();

        if (command.StartsWith('"'))
        {
            int end = command.IndexOf('"', 1);
            if (end > 1)
            {
                var quoted = command[1..end];
                return File.Exists(quoted) ? quoted : null;
            }
        }

        var parts = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (int i = parts.Length; i >= 1; i--)
        {
            var candidate = string.Join(' ', parts.Take(i)).Trim('"');
            if (File.Exists(candidate)) return candidate;
        }

        return null;
    }

    private static bool Contains(string? value, string needle)
        => value?.Contains(needle, StringComparison.OrdinalIgnoreCase) == true;
}
