using Microsoft.Win32;
using TweakPal.Infrastructure;
using TweakPal.Models;

namespace TweakPal.Services;

/// <summary>Searches common install locations and registry roots for leftover names.</summary>
public sealed class LeftoversService
{
    public Task<List<LeftoverItem>> ScanAsync(string query, CancellationToken ct = default)
        => Task.Run(() => Scan(query, ct), ct);

    private static List<LeftoverItem> Scan(string query, CancellationToken ct)
    {
        var tokens = query.Split([' ', '\t', ',', ';'], StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.Trim())
            .Where(t => t.Length >= 3)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var results = new List<LeftoverItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (tokens.Count == 0) return results;

        bool Matches(string name)
            => tokens.All(token => name.Contains(token, StringComparison.OrdinalIgnoreCase));

        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs")
        };

        foreach (var root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;

            try
            {
                foreach (var directory in Directory.EnumerateDirectories(root))
                {
                    var name = Path.GetFileName(directory);
                    if (!Matches(name)) continue;
                    if (!seen.Add(directory)) continue;

                    results.Add(new LeftoverItem
                    {
                        Name = name,
                        FullPath = directory,
                        Detail = "Folder in " + root,
                        IsFolder = true
                    });

                    if (results.Count >= 100) return results;
                }
            }
            catch
            {
                // inaccessible root
            }
        }

        ScanRegistry(Registry.LocalMachine, @"SOFTWARE", "HKLM", tokens, seen, results, ct);
        if (results.Count < 100)
            ScanRegistry(Registry.LocalMachine, @"SOFTWARE\WOW6432Node", "HKLM", tokens, seen, results, ct);
        if (results.Count < 100)
            ScanRegistry(Registry.CurrentUser, @"SOFTWARE", "HKCU", tokens, seen, results, ct);

        return results;
    }

    private static void ScanRegistry(RegistryKey root, string path, string hiveLabel,
        List<string> tokens, HashSet<string> seen, List<LeftoverItem> results, CancellationToken ct)
    {
        bool Matches(string name)
            => tokens.All(token => name.Contains(token, StringComparison.OrdinalIgnoreCase));

        try
        {
            using var key = root.OpenSubKey(path);
            if (key is null) return;

            foreach (var childName in key.GetSubKeyNames())
            {
                ct.ThrowIfCancellationRequested();
                if (results.Count >= 100) return;

                var childPath = path + "\\" + childName;
                if (Matches(childName))
                {
                    AddRegistry(hiveLabel, childPath, childName, seen, results);
                }

                using var child = key.OpenSubKey(childName);
                if (child is null) continue;

                foreach (var grandChildName in child.GetSubKeyNames())
                {
                    ct.ThrowIfCancellationRequested();
                    if (results.Count >= 100) return;

                    if (!Matches(grandChildName)) continue;
                    var grandPath = childPath + "\\" + grandChildName;
                    AddRegistry(hiveLabel, grandPath, grandChildName, seen, results);
                }
            }
        }
        catch
        {
            // access denied or missing
        }
    }

    private static void AddRegistry(string hiveLabel, string path, string name,
        HashSet<string> seen, List<LeftoverItem> results)
    {
        var full = hiveLabel + "\\" + path;
        if (!seen.Add(full)) return;

        results.Add(new LeftoverItem
        {
            Name = name,
            FullPath = full,
            Detail = "Registry key · " + hiveLabel,
            IsFolder = false
        });
    }
}
