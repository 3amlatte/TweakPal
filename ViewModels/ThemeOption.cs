using System.Windows.Media;
using TweakPal.Services;

namespace TweakPal.ViewModels;

public sealed class ThemeOption
{
    public ThemeOption(ThemeDefinition definition)
    {
        Definition = definition;
        PreviewWindow = Brush(definition.Bg);
        PreviewSurface = Brush(definition.SurfaceAlt);
        PreviewAccent = Brush(definition.Accent);
        PreviewText = Brush(definition.Text);
    }

    public ThemeDefinition Definition { get; }
    public string Name => Definition.Name;
    public string Tagline => Definition.Tagline;

    public Brush PreviewWindow { get; }
    public Brush PreviewSurface { get; }
    public Brush PreviewAccent { get; }
    public Brush PreviewText { get; }

    private static SolidColorBrush Brush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}
