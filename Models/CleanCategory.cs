using System.Windows.Media;
using TweakPal.Infrastructure;

namespace TweakPal.Models;

public enum CleanKind
{
    Files,
    RecycleBin
}

public sealed class CleanCategory : ObservableObject
{
    private static readonly Brush WindowsIcon = Freeze(Color.FromRgb(0x20, 0xD6, 0xA4));
    private static readonly Brush WindowsBackground = Freeze(Color.FromArgb(0x26, 0x20, 0xD6, 0xA4));
    private static readonly Brush AppsIcon = Freeze(Color.FromRgb(0x38, 0xBD, 0xF8));
    private static readonly Brush AppsBackground = Freeze(Color.FromArgb(0x22, 0x38, 0xBD, 0xF8));

    private static SolidColorBrush Freeze(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private bool _isSelected = true;
    private long _sizeBytes;
    private int _fileCount;
    private bool _measured;

    public CleanCategory(string id, string name, string description, string group, string glyph,
        CleanKind kind, params string[] roots)
    {
        Id = id;
        Name = name;
        Description = description;
        Group = group;
        Glyph = glyph;
        Kind = kind;
        Roots = roots;
    }

    public string Id { get; }
    public string Name { get; }
    public string Description { get; }
    public string Group { get; }
    public string Glyph { get; }
    public CleanKind Kind { get; }
    public IReadOnlyList<string> Roots { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }

    public bool Measured
    {
        get => _measured;
        private set
        {
            if (Set(ref _measured, value)) OnPropertyChanged(nameof(SizeText));
        }
    }

    public long SizeBytes
    {
        get => _sizeBytes;
        private set
        {
            if (Set(ref _sizeBytes, value)) OnPropertyChanged(nameof(SizeText));
        }
    }

    public int FileCount
    {
        get => _fileCount;
        private set
        {
            if (Set(ref _fileCount, value)) OnPropertyChanged(nameof(CountText));
        }
    }

    public string SizeText => !Measured ? "—" : SizeBytes > 0 ? Fmt.Bytes(SizeBytes) : "0 B";

    public string CountText => !Measured || FileCount == 0 ? string.Empty : $"{FileCount:N0} items";

    public Brush IconBrush => Group.Equals("Windows", StringComparison.OrdinalIgnoreCase)
        ? WindowsIcon
        : AppsIcon;

    public Brush IconBackground => Group.Equals("Windows", StringComparison.OrdinalIgnoreCase)
        ? WindowsBackground
        : AppsBackground;

    public void Measure(long bytes, int files)
    {
        Measured = true;
        SizeBytes = bytes;
        FileCount = files;
    }

    public void ClearMeasurement()
    {
        Measured = false;
        SizeBytes = 0;
        FileCount = 0;
    }
}
