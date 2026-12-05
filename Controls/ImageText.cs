using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TweakPal.Controls;

/// <summary>Rasterizes text into a white bitmap and draws the bitmap, bypassing live text/geometry rendering.</summary>
public sealed class ImageText : FrameworkElement
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(ImageText),
        new FrameworkPropertyMetadata(string.Empty,
            FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(ImageText),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FontFamilyProperty = DependencyProperty.Register(
        nameof(FontFamily), typeof(FontFamily), typeof(ImageText),
        new FrameworkPropertyMetadata(new FontFamily("Segoe UI"),
            FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FontSizeProperty = DependencyProperty.Register(
        nameof(FontSize), typeof(double), typeof(ImageText),
        new FrameworkPropertyMetadata(12.5,
            FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FontWeightProperty = DependencyProperty.Register(
        nameof(FontWeight), typeof(FontWeight), typeof(ImageText),
        new FrameworkPropertyMetadata(FontWeights.Normal,
            FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    private RenderTargetBitmap? _bitmap;
    private string _cacheKey = string.Empty;

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public Brush Fill
    {
        get => (Brush)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public FontFamily FontFamily
    {
        get => (FontFamily)GetValue(FontFamilyProperty);
        set => SetValue(FontFamilyProperty, value);
    }

    public double FontSize
    {
        get => (double)GetValue(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }

    public FontWeight FontWeight
    {
        get => (FontWeight)GetValue(FontWeightProperty);
        set => SetValue(FontWeightProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var text = CreateText();
        return new Size(
            Math.Ceiling(text.WidthIncludingTrailingWhitespace),
            Math.Ceiling(text.Height));
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (string.IsNullOrEmpty(Text)) return;

        var text = CreateText();
        var width = Math.Max(1, (int)Math.Ceiling(text.WidthIncludingTrailingWhitespace));
        var height = Math.Max(1, (int)Math.Ceiling(text.Height));
        var key = $"{Text}|{FontFamily}|{FontSize}|{FontWeight}|{Fill}";

        if (_bitmap is null || !string.Equals(key, _cacheKey, StringComparison.Ordinal))
        {
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen())
                context.DrawText(text, new Point(0, 0));

            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();

            _bitmap = bitmap;
            _cacheKey = key;
        }

        drawingContext.DrawImage(_bitmap, new Rect(0, 0, width, height));
    }

    private FormattedText CreateText()
        => new(
            Text ?? string.Empty,
            CultureInfo.CurrentUICulture,
            FlowDirection,
            new Typeface(FontFamily, FontStyles.Normal, FontWeight, FontStretches.Normal),
            FontSize,
            Fill ?? Brushes.White,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
}
