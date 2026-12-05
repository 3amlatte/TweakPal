using System.Globalization;
using System.Windows.Media;
using TweakPal.Infrastructure;

namespace TweakPal.Models;

public enum UpdateSource
{
    None,
    WindowsUpdate,
    Catalog
}

public enum UpdateState
{
    Idle,
    Queued,
    Downloading,
    Ready,
    Installing,
    Done,
    Failed,
    Skipped
}

public sealed class DeviceDriver : ObservableObject
{
    private static readonly System.Windows.Media.Brush UpdateBg = Frozen(0x26, 0xF5, 0xA5, 0x24);
    private static readonly System.Windows.Media.Brush OkBg = Frozen(0x1F, 0x22, 0xC5, 0x5E);
    private static readonly System.Windows.Media.Brush MissingBg = Frozen(0x22, 0xEF, 0x44, 0x44);
    private static readonly System.Windows.Media.Brush PinnedBg = Frozen(0x1F, 0x3B, 0x82, 0xF6);

    private static System.Windows.Media.SolidColorBrush Frozen(byte a, byte r, byte g, byte b)
    {
        var brush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    private bool _isSelected;
    private bool _hasUpdate;
    private bool _isPinned;
    private UpdateState _updateState;
    private double _updateProgress;
    private string _updateMessage = string.Empty;

    // ---- immutable scan data -------------------------------------------------
    public string InstanceId { get; init; } = string.Empty;
    public List<string> InstanceIds { get; init; } = [];
    public List<string> HardwareIds { get; init; } = [];
    public string Name { get; init; } = string.Empty;
    public string ClassName { get; init; } = string.Empty;
    public string Manufacturer { get; init; } = string.Empty;
    public string Provider { get; init; } = string.Empty;
    public string Version { get; init; } = string.Empty;
    public DateTime? DriverDate { get; init; }
    public string InfPath { get; init; } = string.Empty;
    public string Service { get; init; } = string.Empty;
    public uint ProblemCode { get; init; }
    public int DeviceCount { get; set; } = 1;

    // ---- update info ---------------------------------------------------------
    public bool HasUpdate => _hasUpdate && !IsPinned;
    public bool IsPinned => _isPinned;
    public string PinnedKey => PrimaryHardwareId.Length > 0 ? PrimaryHardwareId : InstanceId;
    public string NewVersion { get; private set; } = string.Empty;
    public DateTime? NewDate { get; private set; }
    public UpdateSource Source { get; private set; }
    public string UpdateTitle { get; private set; } = string.Empty;
    public string UpdateId { get; private set; } = string.Empty;
    public string DownloadUrl { get; private set; } = string.Empty;
    public string Sha256 { get; private set; } = string.Empty;
    public string FileName { get; private set; } = string.Empty;
    public long UpdateSize { get; private set; }
    public string UpdateManufacturer { get; private set; } = string.Empty;
    public string UpdateModel { get; private set; } = string.Empty;

    // ---- UI state ------------------------------------------------------------
    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }

    public UpdateState UpdateState
    {
        get => _updateState;
        set
        {
            if (Set(ref _updateState, value))
            {
                OnPropertyChanged(nameof(IsBusy));
                OnPropertyChanged(nameof(StateText));
            }
        }
    }

    public double UpdateProgress
    {
        get => _updateProgress;
        set => Set(ref _updateProgress, value);
    }

    public string UpdateMessage
    {
        get => _updateMessage;
        set => Set(ref _updateMessage, value);
    }

    public bool IsBusy => UpdateState is UpdateState.Downloading or UpdateState.Installing or UpdateState.Queued;

    // ---- computed ------------------------------------------------------------
    public string ClassDisplay => DeviceVisuals.DisplayName(ClassName);
    public string Glyph => DeviceVisuals.Glyph(ClassName);
    public Brush IconBrush => DeviceVisuals.Tint(ClassName);
    public Brush IconBackground => DeviceVisuals.TintSoft(ClassName);

    public string PrimaryHardwareId => HardwareIds.Count > 0 ? HardwareIds[0] : string.Empty;
    public bool HasHardwareId => HardwareIds.Count > 0;
    public bool IsUnknown => string.IsNullOrEmpty(Version) || Version == "0.0.0.0";
    public bool IsInbox => Provider.Contains("Microsoft", StringComparison.OrdinalIgnoreCase);
    public bool IsCatalogSource => Source == UpdateSource.Catalog;
    public string ProviderDisplay => string.IsNullOrWhiteSpace(Provider) ? Manufacturer : Provider;
    public string VersionText => IsUnknown ? "Not installed" : Version;
    public string DateText => DriverDate?.ToString("MMM d, yyyy", CultureInfo.CurrentCulture) ?? "—";
    public string MetaLine => string.IsNullOrWhiteSpace(ProviderDisplay)
        ? ClassDisplay
        : $"{ClassDisplay}  ·  {ProviderDisplay}";
    public string NewVersionText => string.IsNullOrWhiteSpace(NewVersion) ? "Latest driver" : NewVersion;
    public string SizeText => UpdateSize > 0 ? Fmt.Bytes(UpdateSize) : string.Empty;
    public string DeviceCountText => DeviceCount > 1 ? $"×{DeviceCount}" : string.Empty;
    public string BadgeText => IsPinned ? "Pinned" : HasUpdate ? "Update available" : IsUnknown ? "Driver missing" : "Up to date";
    public System.Windows.Media.Brush BadgeBackground => IsPinned ? PinnedBg : HasUpdate ? UpdateBg : IsUnknown ? MissingBg : OkBg;
    public System.Windows.Media.Brush BadgeForeground => System.Windows.Media.Brushes.White;
    public string StateText => UpdateState switch
    {
        UpdateState.Queued => "Queued",
        UpdateState.Downloading => "Downloading",
        UpdateState.Ready => "Ready",
        UpdateState.Installing => "Installing",
        UpdateState.Done => "Installed",
        UpdateState.Failed => "Failed",
        UpdateState.Skipped => "Skipped",
        _ => string.Empty
    };

    public string UpdateTooltip
    {
        get
        {
            if (IsPinned) return "Pinned. TweakPal ignores this driver version until you unpin it.";
            if (!HasUpdate) return string.Empty;
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(UpdateTitle)) parts.Add(UpdateTitle);
            if (Source == UpdateSource.WindowsUpdate) parts.Add("From Windows Update");
            if (Source == UpdateSource.Catalog) parts.Add("From Microsoft Update Catalog");
            if (UpdateSize > 0) parts.Add(Fmt.Bytes(UpdateSize));
            return string.Join("\n", parts);
        }
    }

    public void ApplyUpdate(string newVersion, DateTime? newDate, UpdateSource source, string updateId,
        string title, string downloadUrl, string sha256, string fileName, long size,
        string? manufacturer = null, string? model = null)
    {
        NewVersion = newVersion ?? string.Empty;
        NewDate = newDate;
        Source = source;
        UpdateId = updateId ?? string.Empty;
        UpdateTitle = title ?? string.Empty;
        DownloadUrl = downloadUrl ?? string.Empty;
        Sha256 = sha256 ?? string.Empty;
        FileName = fileName ?? string.Empty;
        UpdateSize = size;
        UpdateManufacturer = manufacturer ?? string.Empty;
        UpdateModel = model ?? string.Empty;
        _hasUpdate = true;
        _isPinned = false;
        IsSelected = true;
        UpdateState = UpdateState.Idle;
        UpdateMessage = string.Empty;
        UpdateProgress = 0;

        OnPropertyChanged(nameof(HasUpdate));
        OnPropertyChanged(nameof(IsPinned));
        OnPropertyChanged(nameof(NewVersion));
        OnPropertyChanged(nameof(NewVersionText));
        OnPropertyChanged(nameof(NewDate));
        OnPropertyChanged(nameof(Source));
        OnPropertyChanged(nameof(IsCatalogSource));
        OnPropertyChanged(nameof(SizeText));
        OnPropertyChanged(nameof(BadgeText));
        OnPropertyChanged(nameof(BadgeBackground));
        OnPropertyChanged(nameof(BadgeForeground));
        OnPropertyChanged(nameof(UpdateTooltip));
    }

    public void SetPinned(bool pinned)
    {
        if (_isPinned == pinned) return;
        _isPinned = pinned;
        if (pinned) IsSelected = false;

        OnPropertyChanged(nameof(IsPinned));
        OnPropertyChanged(nameof(HasUpdate));
        OnPropertyChanged(nameof(BadgeText));
        OnPropertyChanged(nameof(BadgeBackground));
        OnPropertyChanged(nameof(BadgeForeground));
        OnPropertyChanged(nameof(UpdateTooltip));
    }

    public void ClearUpdate()
    {
        _hasUpdate = false;
        _isPinned = false;
        UpdateState = UpdateState.Idle;
        UpdateMessage = string.Empty;
        UpdateProgress = 0;
        OnPropertyChanged(nameof(HasUpdate));
        OnPropertyChanged(nameof(IsPinned));
        OnPropertyChanged(nameof(BadgeText));
        OnPropertyChanged(nameof(BadgeBackground));
        OnPropertyChanged(nameof(BadgeForeground));
        OnPropertyChanged(nameof(UpdateTooltip));
    }

    public void ResetUpdateState()
    {
        UpdateState = UpdateState.Idle;
        UpdateMessage = string.Empty;
        UpdateProgress = 0;
    }
}
