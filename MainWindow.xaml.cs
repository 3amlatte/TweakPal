using System.Windows;
using System.Windows.Input;
using TweakPal.Infrastructure;
using TweakPal.Interop;
using TweakPal.Services;
using TweakPal.ViewModels;

namespace TweakPal;

public partial class MainWindow : Window
{
    public MainWindow() : this(AppSettings.Load())
    {
    }

    public MainWindow(AppSettings settings)
    {
        InitializeComponent();

        DataContext = new MainViewModel(settings);
        Loaded += OnLoaded;
        StateChanged += (_, _) => UpdateMaximizeGlyph();
    }

    public MainViewModel ViewModel => (MainViewModel)DataContext;
    public bool AutoStart { get; set; } = true;

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        if (AutoStart) await ViewModel.InitializeAsync();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        NativeMethods.EnableRoundedCorners(handle);
    }

    protected override void OnClosed(EventArgs e)
    {
        try { ViewModel.Dispose(); }
        catch (Exception ex) { AppLog.Error("Failed to dispose the view model", ex); }

        base.OnClosed(e);
    }

    private void TopBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }

        try { DragMove(); }
        catch (InvalidOperationException) { /* the mouse was released mid-drag */ }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void ToggleMaximize()
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void UpdateMaximizeGlyph()
    {
        if (MaximizeGlyph is null) return;
        MaximizeGlyph.Text = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
    }
}
