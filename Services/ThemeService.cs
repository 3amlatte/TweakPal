using System.Windows;
using System.Windows.Media;
using TweakPal.Infrastructure;

namespace TweakPal.Services;

public sealed class ThemeDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Tagline { get; init; }
    public required string Bg { get; init; }
    public required string Sidebar { get; init; }
    public required string Surface { get; init; }
    public required string SurfaceAlt { get; init; }
    public required string SurfaceHover { get; init; }
    public required string SurfaceSunken { get; init; }
    public required string Border { get; init; }
    public required string BorderStrong { get; init; }
    public required string Text { get; init; }
    public required string TextDim { get; init; }
    public required string TextFaint { get; init; }
    public required string Accent { get; init; }
    public required string AccentDeep { get; init; }
    public required string Cyan { get; init; }
    public required string Glow { get; init; }
}

public static class ThemeCatalog
{
    private const string Blue = "#3B82F6";
    private const string Warn = "#F5A524";
    private const string Danger = "#EF4444";
    private const string Success = "#22C55E";

    public static IReadOnlyList<ThemeDefinition> All { get; } =
    [
        new ThemeDefinition
        {
            Id = "ocean", Name = "Ocean", Tagline = "Teal and cyan — the default TweakPal look.",
            Bg = "#080D15", Sidebar = "#070B12", Surface = "#101927", SurfaceAlt = "#15202F",
            SurfaceHover = "#1A2637", SurfaceSunken = "#0B131F", Border = "#1D2A3C", BorderStrong = "#2A3B52",
            Text = "#E9EFF8", TextDim = "#96A7BE", TextFaint = "#64758D",
            Accent = "#20D6A4", AccentDeep = "#0EA47D", Cyan = "#38BDF8", Glow = "#1A20D6A4"
        },
        new ThemeDefinition
        {
            Id = "midnight", Name = "Midnight", Tagline = "Deep blue, calm and low-glare.",
            Bg = "#0B1020", Sidebar = "#080C18", Surface = "#131A2E", SurfaceAlt = "#1A2340",
            SurfaceHover = "#223056", SurfaceSunken = "#0D1428", Border = "#243154", BorderStrong = "#33436B",
            Text = "#E6ECFF", TextDim = "#9AA8C7", TextFaint = "#6B7CA3",
            Accent = "#4F8CFF", AccentDeep = "#2E6BE6", Cyan = "#7DD3FC", Glow = "#1F4F8CFF"
        },
        new ThemeDefinition
        {
            Id = "graphite", Name = "Graphite", Tagline = "Understated neutral gray.",
            Bg = "#101114", Sidebar = "#0B0C0E", Surface = "#1A1C21", SurfaceAlt = "#23262C",
            SurfaceHover = "#2C3037", SurfaceSunken = "#14161A", Border = "#2A2E36", BorderStrong = "#3A3F4A",
            Text = "#E7E9EE", TextDim = "#A1A7B3", TextFaint = "#6E7582",
            Accent = "#60A5FA", AccentDeep = "#3B82F6", Cyan = "#93C5FD", Glow = "#1F60A5FA"
        },
        new ThemeDefinition
        {
            Id = "forest", Name = "Forest", Tagline = "Fresh emerald greens for long sessions.",
            Bg = "#07110C", Sidebar = "#050D09", Surface = "#0F1F16", SurfaceAlt = "#152B1E",
            SurfaceHover = "#1C3828", SurfaceSunken = "#0A1710", Border = "#1E3A28", BorderStrong = "#2B5239",
            Text = "#E8F5EC", TextDim = "#9AB8A6", TextFaint = "#67876F",
            Accent = "#4ADE80", AccentDeep = "#22C55E", Cyan = "#86EFAC", Glow = "#1F4ADE80"
        },
        new ThemeDefinition
        {
            Id = "ember", Name = "Ember", Tagline = "Cozy orange with high contrast.",
            Bg = "#140B08", Sidebar = "#0F0705", Surface = "#22120D", SurfaceAlt = "#2C1912",
            SurfaceHover = "#392117", SurfaceSunken = "#1A0D09", Border = "#3A2018", BorderStrong = "#563023",
            Text = "#F7EDE8", TextDim = "#C4A99C", TextFaint = "#8F7264",
            Accent = "#FB923C", AccentDeep = "#EA580C", Cyan = "#FDBA74", Glow = "#1FFB923C"
        },
        new ThemeDefinition
        {
            Id = "violet", Name = "Violet", Tagline = "Creative purple with neon energy.",
            Bg = "#0E0718", Sidebar = "#090411", Surface = "#1B1029", SurfaceAlt = "#241634",
            SurfaceHover = "#2F1E45", SurfaceSunken = "#130A1F", Border = "#2E1D42", BorderStrong = "#452C61",
            Text = "#F1EAFB", TextDim = "#B7A3CE", TextFaint = "#816B9B",
            Accent = "#C084FC", AccentDeep = "#A855F7", Cyan = "#E9D5FF", Glow = "#1FC084FC"
        },
        new ThemeDefinition
        {
            Id = "crimson", Name = "Crimson", Tagline = "Sharp ruby red accents.",
            Bg = "#14080B", Sidebar = "#0F0507", Surface = "#241016", SurfaceAlt = "#30151D",
            SurfaceHover = "#3E1B25", SurfaceSunken = "#1A0A0F", Border = "#3E1B25", BorderStrong = "#5A2836",
            Text = "#F8ECEF", TextDim = "#C9A3AC", TextFaint = "#936B76",
            Accent = "#F43F5E", AccentDeep = "#E11D48", Cyan = "#FDA4AF", Glow = "#1FF43F5E"
        },
        new ThemeDefinition
        {
            Id = "nord", Name = "Nord", Tagline = "Cool arctic blues and soft slate.",
            Bg = "#1B2230", Sidebar = "#151B26", Surface = "#262F3F", SurfaceAlt = "#2E394B",
            SurfaceHover = "#38455A", SurfaceSunken = "#1F2734", Border = "#36445A", BorderStrong = "#4A5C77",
            Text = "#ECEFF4", TextDim = "#B6C2D4", TextFaint = "#8394AB",
            Accent = "#88C0D0", AccentDeep = "#5E9FB2", Cyan = "#8FBCBB", Glow = "#1F88C0D0"
        },
        new ThemeDefinition
        {
            Id = "solar", Name = "Solar", Tagline = "Warm desk-lamp amber and stone.",
            Bg = "#1C1917", Sidebar = "#161311", Surface = "#292524", SurfaceAlt = "#322D2A",
            SurfaceHover = "#3D3733", SurfaceSunken = "#211D1B", Border = "#3A3330", BorderStrong = "#544A45",
            Text = "#F5F0EA", TextDim = "#C9BEB2", TextFaint = "#94877A",
            Accent = "#FBBF24", AccentDeep = "#D97706", Cyan = "#FCD34D", Glow = "#1FFBBF24"
        },
        new ThemeDefinition
        {
            Id = "rose", Name = "Rose", Tagline = "Soft rose and magenta.",
            Bg = "#140A12", Sidebar = "#0F070D", Surface = "#241021", SurfaceAlt = "#2E152A",
            SurfaceHover = "#3D1C38", SurfaceSunken = "#1A0B17", Border = "#3A1B34", BorderStrong = "#55284C",
            Text = "#FAECF7", TextDim = "#CBA8C1", TextFaint = "#96718A",
            Accent = "#F472B6", AccentDeep = "#DB2777", Cyan = "#F9A8D4", Glow = "#1FF472B6"
        },
        new ThemeDefinition
        {
            Id = "cyber", Name = "Cyber", Tagline = "High-energy neon cyan and indigo.",
            Bg = "#050510", Sidebar = "#04040C", Surface = "#0C0C20", SurfaceAlt = "#12122C",
            SurfaceHover = "#1A1A3D", SurfaceSunken = "#080818", Border = "#1D1D45", BorderStrong = "#2C2C63",
            Text = "#E8F9FF", TextDim = "#93B7C8", TextFaint = "#5F8596",
            Accent = "#22D3EE", AccentDeep = "#0891B2", Cyan = "#67E8F9", Glow = "#1F22D3EE"
        },
        new ThemeDefinition
        {
            Id = "slate", Name = "Slate", Tagline = "Cool, professional steel blue.",
            Bg = "#0F172A", Sidebar = "#0B1220", Surface = "#1E293B", SurfaceAlt = "#273449",
            SurfaceHover = "#314056", SurfaceSunken = "#162033", Border = "#2C3B52", BorderStrong = "#415675",
            Text = "#E2E8F0", TextDim = "#A3B2C7", TextFaint = "#7186A0",
            Accent = "#38BDF8", AccentDeep = "#0EA5E9", Cyan = "#7DD3FC", Glow = "#1F38BDF8"
        },
        new ThemeDefinition
        {
            Id = "contrast", Name = "High Contrast", Tagline = "Black surfaces, white text and a yellow accent.",
            Bg = "#000000", Sidebar = "#000000", Surface = "#0A0A0A", SurfaceAlt = "#161616",
            SurfaceHover = "#242424", SurfaceSunken = "#050505", Border = "#FFFFFF", BorderStrong = "#FFFFFF",
            Text = "#FFFFFF", TextDim = "#FFFFFF", TextFaint = "#D6D6D6",
            Accent = "#FFD400", AccentDeep = "#E6B800", Cyan = "#00E5FF", Glow = "#33FFD400"
        }
    ];

    public static ThemeDefinition Get(string? id)
        => All.FirstOrDefault(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) ?? All[0];
}

public static class ThemeService
{
    private static ResourceDictionary? _current;

    public static ThemeDefinition Current { get; private set; } = ThemeCatalog.All[0];

    public static void Apply(ThemeDefinition theme)
    {
        var app = Application.Current;
        if (app is null) return;

        var dictionary = Build(theme);

        if (_current is not null)
            app.Resources.MergedDictionaries.Remove(_current);

        app.Resources.MergedDictionaries.Add(dictionary);
        _current = dictionary;
        Current = theme;

        AppLog.Info($"Theme applied: {theme.Name}.");
    }

    private static ResourceDictionary Build(ThemeDefinition t)
    {
        var d = new ResourceDictionary();

        void Solid(string key, string hex) => d[key] = BrushFrom(hex);

        Solid("WindowBrush", t.Bg);
        Solid("SidebarBrush", t.Sidebar);
        Solid("SurfaceBrush", t.Surface);
        Solid("SurfaceAltBrush", t.SurfaceAlt);
        Solid("SurfaceHoverBrush", t.SurfaceHover);
        Solid("SurfaceSunkenBrush", t.SurfaceSunken);
        Solid("BorderBrush", t.Border);
        Solid("BorderStrongBrush", t.BorderStrong);
        // Text is intentionally white across every palette for maximum contrast.
        Solid("TextBrush", "#FFFFFF");
        Solid("TextDimBrush", "#FFFFFF");
        Solid("TextFaintBrush", "#FFFFFF");
        Solid("AccentBrush", t.Accent);
        Solid("AccentDeepBrush", t.AccentDeep);
        Solid("CyanBrush", t.Cyan);
        Solid("BlueBrush", "#3B82F6");
        Solid("WarnBrush", "#F5A524");
        Solid("DangerBrush", "#EF4444");
        Solid("SuccessBrush", "#22C55E");
        Solid("GaugeTrackBrush", t.SurfaceAlt);
        Solid("ScrollThumbBrush", t.BorderStrong);
        Solid("ScrollThumbHoverBrush", t.AccentDeep);
        Solid("HealthBrush", "#F472B6");
        Solid("HealthSoftBrush", "#1FF472B6");
        Solid("MemoryBrush", "#C084FC");

        d["AccentSoftBrush"] = Alpha(t.Accent, 0x26);
        d["AccentBorderBrush"] = Alpha(t.Accent, 0x55);
        d["WarnSoftBrush"] = Alpha("#F5A524", 0x26);
        d["DangerSoftBrush"] = Alpha("#EF4444", 0x22);
        d["SuccessSoftBrush"] = Alpha("#22C55E", 0x1F);
        d["BlueSoftBrush"] = Alpha("#3B82F6", 0x1F);
        d["GaugeGlowBrush"] = Alpha(t.Accent, 0x1F);
        d["OverlayBrush"] = Alpha(t.Bg, 0xC4);

        d["AccentGradient"] = Linear(t.Accent, t.Cyan);
        d["GaugeGradient"] = ThreeStop(t.Accent, t.Cyan, "#3B82F6");
        d["WindowGlow"] = RadialGlow(t.Glow);

        return d;
    }

    private static SolidColorBrush BrushFrom(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    private static SolidColorBrush Alpha(string hex, byte alpha)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex);
        var brush = new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
        brush.Freeze();
        return brush;
    }

    private static LinearGradientBrush Linear(string first, string second)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1)
        };

        brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(first), 0));
        brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(second), 1));
        brush.Freeze();
        return brush;
    }

    private static LinearGradientBrush ThreeStop(string first, string second, string third)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1)
        };

        brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(first), 0));
        brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(second), 0.75));
        brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(third), 1));
        brush.Freeze();
        return brush;
    }

    private static RadialGradientBrush RadialGlow(string hex)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex);

        var brush = new RadialGradientBrush
        {
            Center = new Point(0.92, 0.02),
            GradientOrigin = new Point(0.92, 0.02),
            RadiusX = 0.72,
            RadiusY = 0.72
        };

        brush.GradientStops.Add(new GradientStop(color, 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1));
        brush.Freeze();
        return brush;
    }
}
