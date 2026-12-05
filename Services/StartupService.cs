using Microsoft.Win32;
using TweakPal.Infrastructure;
using TweakPal.Models;

namespace TweakPal.Services;

/// <summary>Enumerates and toggles per-user startup entries without touching all-user ones.</summary>
public sealed class StartupService
{
    private const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunOncePath = @"Software\Microsoft\Windows\CurrentVersion\RunOnce";
    private const string StorePath = @"Software\TweakPal\DisabledStartup";

    private static string UserStartupFolder => Environment.GetFolderPath(Environment.SpecialFolder.Startup);
    private static string CommonStartupFolder => Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup);

    private static string DisabledFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TweakPal", "StartupDisabled");

    public IReadOnlyList<StartupEntry> Enumerate()
    {
        var entries = new List<StartupEntry>();

        AddRunEntries(Registry.CurrentUser, RunPath, StartupKind.HkcuRun, false, entries);
        AddRunEntries(Registry.CurrentUser, RunOncePath, StartupKind.HkcuRunOnce, false, entries);
        AddRunEntries(Registry.LocalMachine, RunPath, StartupKind.HklmRun, true, entries);
        AddRunEntries(Registry.LocalMachine, RunOncePath, StartupKind.HklmRunOnce, true, entries);
        AddDisabledRunEntries(entries);
        AddFolderEntries(UserStartupFolder, StartupKind.UserStartupFolder, false, entries);
        AddFolderEntries(CommonStartupFolder, StartupKind.CommonStartupFolder, true, entries);
        AddDisabledFolderEntries(entries);

        return entries
            .OrderByDescending(e => e.IsEnabled)
            .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public bool SetEnabled(StartupEntry entry, bool enabled, out string error)
    {
        error = string.Empty;

        if (entry.RequiresAdmin)
        {
            error = "All-user startup entries require administrator rights.";
            return false;
        }

        try
        {
            bool ok = entry.Kind switch
            {
                StartupKind.HkcuRun or StartupKind.HkcuRunOnce => SetRunEntry(entry, enabled, out error),
                StartupKind.UserStartupFolder => SetFolderEntry(entry, enabled, out error),
                _ => Fail("This entry cannot be changed.", out error)
            };

            if (ok)
            {
                entry.IsEnabled = enabled;
                AppLog.Info($"Startup {entry.Name}: {(enabled ? "enabled" : "disabled")}.");
            }

            return ok;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            AppLog.Error($"Could not change startup entry {entry.Name}", ex);
            return false;
        }
    }

    // ---------------------------------------------------------------- registry

    private static void AddRunEntries(RegistryKey root, string path, StartupKind kind, bool machine,
        List<StartupEntry> entries)
    {
        try
        {
            using var key = root.OpenSubKey(path);
            if (key is null) return;

            foreach (var name in key.GetValueNames())
            {
                if (string.IsNullOrWhiteSpace(name)) continue;
                var command = key.GetValue(name) as string;
                if (string.IsNullOrWhiteSpace(command)) continue;

                entries.Add(new StartupEntry
                {
                    Name = name,
                    Command = command,
                    Kind = kind,
                    ValueName = name,
                    IsEnabled = true
                });
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not read startup key {path}: {ex.Message}");
        }
    }

    private static void AddDisabledRunEntries(List<StartupEntry> entries)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(StorePath);
            if (key is null) return;

            foreach (var storedName in key.GetValueNames())
            {
                var parts = storedName.Split('|', 2);
                if (parts.Length != 2) continue;

                var kind = parts[0] == "RunOnce" ? StartupKind.HkcuRunOnce : StartupKind.HkcuRun;
                var name = parts[1];
                var command = key.GetValue(storedName) as string ?? string.Empty;

                entries.Add(new StartupEntry
                {
                    Name = name,
                    Command = command,
                    Kind = kind,
                    ValueName = name,
                    IsEnabled = false
                });
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not read disabled startup entries: {ex.Message}");
        }
    }

    private static bool SetRunEntry(StartupEntry entry, bool enabled, out string error)
    {
        error = string.Empty;
        var keyPath = entry.Kind == StartupKind.HkcuRun ? RunPath : RunOncePath;
        var marker = entry.Kind == StartupKind.HkcuRun ? "Run" : "RunOnce";
        var valueName = entry.ValueName ?? entry.Name;
        var storedName = $"{marker}|{valueName}";

        try
        {
            if (enabled)
            {
                using var store = Registry.CurrentUser.OpenSubKey(StorePath, writable: false);
                var command = store?.GetValue(storedName) as string;
                if (string.IsNullOrWhiteSpace(command))
                {
                    error = "The saved startup command could not be found.";
                    return false;
                }

                using var run = Registry.CurrentUser.CreateSubKey(keyPath, writable: true);
                run.SetValue(valueName, command, RegistryValueKind.String);
                using var storeWrite = Registry.CurrentUser.OpenSubKey(StorePath, writable: true);
                storeWrite?.DeleteValue(storedName, throwOnMissingValue: false);
                return true;
            }

            using var read = Registry.CurrentUser.OpenSubKey(keyPath);
            var current = read?.GetValue(valueName) as string;
            if (string.IsNullOrWhiteSpace(current))
            {
                error = "The startup value no longer exists.";
                return false;
            }

            using var storeCreate = Registry.CurrentUser.CreateSubKey(StorePath, writable: true);
            storeCreate.SetValue(storedName, current, RegistryValueKind.String);

            using var write = Registry.CurrentUser.OpenSubKey(keyPath, writable: true);
            write?.DeleteValue(valueName, throwOnMissingValue: false);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    // ---------------------------------------------------------------- folders

    private static void AddFolderEntries(string folder, StartupKind kind, bool machine, List<StartupEntry> entries)
    {
        try
        {
            if (!Directory.Exists(folder)) return;

            foreach (var file in Directory.EnumerateFiles(folder))
            {
                var name = Path.GetFileName(file);
                if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;

                entries.Add(new StartupEntry
                {
                    Name = Path.GetFileNameWithoutExtension(file),
                    Command = file,
                    Kind = kind,
                    FilePath = file,
                    IsEnabled = true
                });
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not read startup folder {folder}: {ex.Message}");
        }
    }

    private static void AddDisabledFolderEntries(List<StartupEntry> entries)
    {
        try
        {
            if (!Directory.Exists(DisabledFolder)) return;

            foreach (var file in Directory.EnumerateFiles(DisabledFolder))
            {
                var fileName = Path.GetFileName(file);
                entries.Add(new StartupEntry
                {
                    Name = Path.GetFileNameWithoutExtension(file),
                    Command = Path.Combine(UserStartupFolder, fileName),
                    Kind = StartupKind.UserStartupFolder,
                    FilePath = Path.Combine(UserStartupFolder, fileName),
                    IsEnabled = false
                });
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not read the disabled startup folder: {ex.Message}");
        }
    }

    private static bool SetFolderEntry(StartupEntry entry, bool enabled, out string error)
    {
        error = string.Empty;
        try
        {
            var original = entry.FilePath;
            if (string.IsNullOrWhiteSpace(original))
            {
                error = "The startup shortcut path is unknown.";
                return false;
            }

            var fileName = Path.GetFileName(original);
            var disabledPath = Path.Combine(DisabledFolder, fileName);

            if (enabled)
            {
                if (!File.Exists(disabledPath))
                {
                    error = "The disabled shortcut could not be found.";
                    return false;
                }

                Directory.CreateDirectory(UserStartupFolder);
                if (File.Exists(original))
                {
                    error = "A startup shortcut with that name already exists.";
                    return false;
                }

                File.Move(disabledPath, original);
                return true;
            }

            if (!File.Exists(original))
            {
                error = "The startup shortcut no longer exists.";
                return false;
            }

            Directory.CreateDirectory(DisabledFolder);
            if (File.Exists(disabledPath)) File.Delete(disabledPath);
            File.Move(original, disabledPath);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static bool Fail(string message, out string error)
    {
        error = message;
        return false;
    }
}
