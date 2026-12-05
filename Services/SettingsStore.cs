using System.Text.Json;
using System.Text.Json.Serialization;
using TweakPal.Infrastructure;

namespace TweakPal.Services;

public sealed class AppSettings : ObservableObject
{
    public const string DefaultUpdateFeedUrl =
        "https://github.com/3amlatte/TweakPal/releases/latest/download/update.json";

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private bool _scanOnStartup;
    private bool _checkCatalog = true;
    private bool _createRestorePoint = true;
    private bool _showInboxDrivers = true;
    private string _updateFeedUrl = DefaultUpdateFeedUrl;
    private bool _checkForUpdatesOnStartup;
    private bool _installUpdatesAutomatically;
    private DateTime? _lastScanUtc;
    private string _themeId = "ocean";

    [JsonIgnore]
    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TweakPal", "settings.json");

    public bool ScanOnStartup
    {
        get => _scanOnStartup;
        set => Set(ref _scanOnStartup, value);
    }

    public bool CheckCatalog
    {
        get => _checkCatalog;
        set => Set(ref _checkCatalog, value);
    }

    public bool CreateRestorePoint
    {
        get => _createRestorePoint;
        set => Set(ref _createRestorePoint, value);
    }

    public bool ShowInboxDrivers
    {
        get => _showInboxDrivers;
        set => Set(ref _showInboxDrivers, value);
    }

    public string UpdateFeedUrl
    {
        get => _updateFeedUrl;
        set => Set(ref _updateFeedUrl, value);
    }

    public bool CheckForUpdatesOnStartup
    {
        get => _checkForUpdatesOnStartup;
        set => Set(ref _checkForUpdatesOnStartup, value);
    }

    public bool InstallUpdatesAutomatically
    {
        get => _installUpdatesAutomatically;
        set => Set(ref _installUpdatesAutomatically, value);
    }

    public DateTime? LastScanUtc
    {
        get => _lastScanUtc;
        set => Set(ref _lastScanUtc, value);
    }

    public string ThemeId
    {
        get => _themeId;
        set => Set(ref _themeId, value);
    }

    /// <summary>Folders and files the cleaner must never scan or delete.</summary>
    public List<string> CleanerExclusions { get; set; } = [];

    /// <summary>Hardware ID → driver version the user asked TweakPal to ignore.</summary>
    public Dictionary<string, string> PinnedDriverVersions { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var json = File.ReadAllText(FilePath);
                var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
                settings.CleanerExclusions ??= [];
                settings.PinnedDriverVersions ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (string.IsNullOrWhiteSpace(settings.UpdateFeedUrl))
                    settings.UpdateFeedUrl = DefaultUpdateFeedUrl;
                return settings;
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not read settings: {ex.Message}");
        }

        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            var dir = Path.GetDirectoryName(FilePath)!;
            Directory.CreateDirectory(dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not save settings: {ex.Message}");
        }
    }
}
