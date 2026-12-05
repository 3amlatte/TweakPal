using System.Text.Json;
using TweakPal.Infrastructure;
using TweakPal.Models;

namespace TweakPal.Services;

public sealed class DriverHistoryService
{
    private static readonly object Gate = new();
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "TweakPal", "driver-history.json");

    public IReadOnlyList<DriverHistoryEntry> Load()
    {
        lock (Gate)
        {
            try
            {
                if (!File.Exists(FilePath)) return [];
                var json = File.ReadAllText(FilePath);
                return JsonSerializer.Deserialize<List<DriverHistoryEntry>>(json, JsonOptions) ?? [];
            }
            catch (Exception ex)
            {
                AppLog.Warn($"Could not read driver history: {ex.Message}");
                return [];
            }
        }
    }

    public void Append(DriverHistoryEntry entry)
    {
        lock (Gate)
        {
            try
            {
                var entries = new List<DriverHistoryEntry>();

                if (File.Exists(FilePath))
                {
                    var json = File.ReadAllText(FilePath);
                    entries = JsonSerializer.Deserialize<List<DriverHistoryEntry>>(json, JsonOptions) ?? [];
                }

                entries.Insert(0, entry);
                if (entries.Count > 200) entries.RemoveRange(200, entries.Count - 200);

                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(entries, JsonOptions));
            }
            catch (Exception ex)
            {
                AppLog.Warn($"Could not write driver history: {ex.Message}");
            }
        }
    }

    public void Clear()
    {
        lock (Gate)
        {
            try { if (File.Exists(FilePath)) File.Delete(FilePath); }
            catch (Exception ex) { AppLog.Warn($"Could not clear driver history: {ex.Message}"); }
        }
    }
}
