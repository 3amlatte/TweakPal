using System.Windows.Media;

namespace TweakPal.Models;

/// <summary>Maps Windows device classes to friendly labels, glyphs and tints.</summary>
public static class DeviceVisuals
{
    private static readonly Dictionary<string, (string Glyph, string Tint)> Map = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Display"] = ("\uE7F4", "#3B82F6"),
        ["Media"] = ("\uE8D6", "#A855F7"),
        ["AudioEndpoint"] = ("\uE8D6", "#A855F7"),
        ["Net"] = ("\uE774", "#20D6A4"),
        ["NetTrans"] = ("\uE774", "#20D6A4"),
        ["NetClient"] = ("\uE774", "#20D6A4"),
        ["Bluetooth"] = ("\uE702", "#38BDF8"),
        ["USB"] = ("\uE88E", "#06B6D4"),
        ["HDC"] = ("\uE950", "#F59E0B"),
        ["SCSIAdapter"] = ("\uE950", "#F59E0B"),
        ["DiskDrive"] = ("\uE950", "#F59E0B"),
        ["Mouse"] = ("\uE962", "#8B5CF6"),
        ["Keyboard"] = ("\uE765", "#8B5CF6"),
        ["HIDClass"] = ("\uE7FC", "#8B5CF6"),
        ["Camera"] = ("\uE722", "#EC4899"),
        ["Imaging"] = ("\uE722", "#EC4899"),
        ["Battery"] = ("\uE83F", "#84CC16"),
        ["Modem"] = ("\uE774", "#20D6A4"),
        ["Ports"] = ("\uE88E", "#06B6D4"),
        ["Processor"] = ("\uE950", "#F97316"),
        ["Firmware"] = ("\uE950", "#64748B"),
        ["System"] = ("\uE950", "#64748B"),
        ["SmartCardReader"] = ("\uE8C7", "#8B5CF6"),
        ["PrintQueue"] = ("\uE749", "#94A3B8"),
        ["Printer"] = ("\uE749", "#94A3B8"),
        ["WPD"] = ("\uE88E", "#06B6D4"),
        ["MTD"] = ("\uE88E", "#06B6D4"),
    };

    private static readonly Dictionary<string, SolidColorBrush> BrushCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, SolidColorBrush> SoftCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object Gate = new();

    public static string DisplayName(string? className)
    {
        if (string.IsNullOrWhiteSpace(className)) return "Unknown device";
        return className.ToLowerInvariant() switch
        {
            "display" => "Display adapter",
            "media" or "audioendpoint" => "Audio",
            "net" or "nettrans" or "netclient" => "Network",
            "bluetooth" => "Bluetooth",
            "usb" => "USB controller",
            "hdc" or "scsiadapter" => "Storage controller",
            "diskdrive" => "Disk drive",
            "mouse" => "Mouse",
            "keyboard" => "Keyboard",
            "hidclass" => "Human interface",
            "camera" or "imaging" => "Camera",
            "battery" => "Battery",
            "modem" => "Modem",
            "ports" => "Port",
            "processor" => "Processor",
            "firmware" => "Firmware",
            "system" => "System device",
            "smartcardreader" => "Smart card",
            "printqueue" or "printer" => "Printer",
            "wpd" or "mtd" => "Portable device",
            "usbdevice" => "USB device",
            _ => className
        };
    }

    public static string Glyph(string? className)
        => className is not null && Map.TryGetValue(className, out var v) ? v.Glyph : "\uE7BA";

    public static string TintHex(string? className)
        => className is not null && Map.TryGetValue(className, out var v) ? v.Tint : "#94A3B8";

    public static Brush Tint(string? className)
    {
        var key = className ?? "";
        lock (Gate)
        {
            if (BrushCache.TryGetValue(key, out var brush)) return brush;
            var color = (Color)ColorConverter.ConvertFromString(TintHex(className));
            brush = new SolidColorBrush(color);
            brush.Freeze();
            BrushCache[key] = brush;
            return brush;
        }
    }

    public static Brush TintSoft(string? className)
    {
        var key = className ?? "";
        lock (Gate)
        {
            if (SoftCache.TryGetValue(key, out var brush)) return brush;
            var color = (Color)ColorConverter.ConvertFromString(TintHex(className));
            brush = new SolidColorBrush(Color.FromArgb(34, color.R, color.G, color.B));
            brush.Freeze();
            SoftCache[key] = brush;
            return brush;
        }
    }

    /// <summary>Devices that get a Microsoft Update Catalog lookup first.</summary>
    public static int ScanPriority(string? className) => className?.ToLowerInvariant() switch
    {
        "display" => 0,
        "net" or "nettrans" or "netclient" => 1,
        "media" => 2,
        "bluetooth" => 3,
        "hdc" or "scsiadapter" => 4,
        "usb" => 5,
        "camera" or "imaging" => 6,
        "system" => 7,
        "processor" => 8,
        "firmware" => 9,
        _ => 10
    };
}
