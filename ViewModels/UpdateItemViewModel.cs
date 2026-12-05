using System.Windows.Media;
using TweakPal.Infrastructure;
using TweakPal.Models;

namespace TweakPal.ViewModels;

public sealed class NavPage : ObservableObject
{
    private string _badge = string.Empty;

    public NavPage(string title, string glyph, object content)
    {
        Title = title;
        Glyph = glyph;
        Content = content;
    }

    public string Title { get; }
    public string Glyph { get; }
    public object Content { get; }

    public string Badge
    {
        get => _badge;
        set
        {
            if (Set(ref _badge, value)) OnPropertyChanged(nameof(HasBadge));
        }
    }

    public bool HasBadge => _badge.Length > 0;
}

public sealed class UpdateItemViewModel : ObservableObject
{
    private static readonly Brush Accent = Freeze(Color.FromRgb(0x20, 0xD6, 0xA4));
    private static readonly Brush Green = Freeze(Color.FromRgb(0x4A, 0xDE, 0x80));
    private static readonly Brush Red = Freeze(Color.FromRgb(0xF8, 0x71, 0x71));
    private static readonly Brush Amber = Freeze(Color.FromRgb(0xF5, 0xA5, 0x24));

    private static SolidColorBrush Freeze(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private string _state = "queued";
    private string _status = "Queued";
    private double _progress;

    public UpdateItemViewModel(DeviceDriver device) => Device = device;

    public DeviceDriver Device { get; }
    public string Name => Device.Name;
    public string Meta => $"{Device.VersionText}  →  {Device.NewVersionText}";

    public string State
    {
        get => _state;
        set
        {
            if (!Set(ref _state, value)) return;
            OnPropertyChanged(nameof(IsActive));
            OnPropertyChanged(nameof(IsDone));
            OnPropertyChanged(nameof(IsFailed));
            OnPropertyChanged(nameof(StatusBrush));
            OnPropertyChanged(nameof(Glyph));
            OnPropertyChanged(nameof(ShowProgress));
        }
    }

    public string Status
    {
        get => _status;
        set => Set(ref _status, value);
    }

    public double Progress
    {
        get => _progress;
        set => Set(ref _progress, value);
    }

    public bool IsActive => _state is "downloading" or "installing" or "ready";
    public bool IsDone => _state == "done";
    public bool IsFailed => _state == "failed";
    public bool ShowProgress => _state == "downloading";

    public Brush StatusBrush => _state switch
    {
        "done" => Green,
        "failed" => Red,
        "installing" => Amber,
        _ => Accent
    };

    public string Glyph => _state switch
    {
        "done" => "\uE73E",
        "failed" => "\uE711",
        "installing" => "\uE895",
        "ready" => "\uE896",
        _ => "\uE769"
    };
}
