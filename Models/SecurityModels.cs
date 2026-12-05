using System.Windows.Media;

namespace TweakPal.Models;

public enum SecuritySeverity
{
    Good,
    Warning,
    Danger,
    Unknown
}

public sealed class SecurityItem
{
    private static readonly Brush GoodBrush = Frozen(0x22, 0xC5, 0x5E);
    private static readonly Brush GoodSoft = Frozen(0x22, 0xC5, 0x5E, 0x1F);
    private static readonly Brush WarnBrush = Frozen(0xF5, 0xA5, 0x24);
    private static readonly Brush WarnSoft = Frozen(0xF5, 0xA5, 0x24, 0x26);
    private static readonly Brush DangerBrush = Frozen(0xEF, 0x44, 0x44);
    private static readonly Brush DangerSoft = Frozen(0xEF, 0x44, 0x44, 0x22);
    private static readonly Brush UnknownBrush = Frozen(0x94, 0xA3, 0xB8);
    private static readonly Brush UnknownSoft = Frozen(0x94, 0xA3, 0xB8, 0x1F);

    private static SolidColorBrush Frozen(byte r, byte g, byte b, byte a = 0xFF)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    public string Title { get; init; } = string.Empty;
    public string Detail { get; init; } = string.Empty;
    public string Glyph { get; init; } = string.Empty;
    public SecuritySeverity Severity { get; init; }
    public string StatusText => Severity switch
    {
        SecuritySeverity.Good => "Protected",
        SecuritySeverity.Warning => "Attention",
        SecuritySeverity.Danger => "At risk",
        _ => "Unknown"
    };

    public Brush AccentBrush => Severity switch
    {
        SecuritySeverity.Good => GoodBrush,
        SecuritySeverity.Warning => WarnBrush,
        SecuritySeverity.Danger => DangerBrush,
        _ => UnknownBrush
    };

    public Brush SoftBrush => Severity switch
    {
        SecuritySeverity.Good => GoodSoft,
        SecuritySeverity.Warning => WarnSoft,
        SecuritySeverity.Danger => DangerSoft,
        _ => UnknownSoft
    };

    public bool NeedsAttention => Severity is SecuritySeverity.Warning or SecuritySeverity.Danger;
}

public sealed record SecuritySnapshot(
    List<SecurityItem> Items,
    string LatestHotfix,
    string UpdateService,
    string? Error);
