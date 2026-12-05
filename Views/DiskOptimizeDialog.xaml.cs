using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using TweakPal.Interop;
using TweakPal.Models;
using TweakPal.Services;

namespace TweakPal.Views;

public partial class DiskOptimizeDialog : Window
{
    private readonly VolumeRow _volume;
    private readonly Action? _onFinished;
    private readonly ElevatedToolService _service = new();
    private bool _running;

    public DiskOptimizeDialog(VolumeRow volume, Action? onFinished)
    {
        InitializeComponent();
        _volume = volume;
        _onFinished = onFinished;
        DriveTitle.Text = $"Optimize {volume.Title}";
        DriveSubtitle.Text = $"{volume.FileSystem} · {volume.UsageText}";
    }

    public string DriveLetter => _volume.DriveLetter;

    public static void Show(Window? owner, VolumeRow volume, Action? onFinished)
    {
        var existing = Application.Current?.Windows.OfType<DiskOptimizeDialog>()
            .FirstOrDefault(d => d.DriveLetter.Equals(volume.DriveLetter, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            existing.Activate();
            return;
        }

        var dialog = new DiskOptimizeDialog(volume, onFinished);
        if (owner is not null)
        {
            dialog.Owner = owner;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        dialog.Show();
    }

    private async void Optimize_Click(object sender, RoutedEventArgs e)
    {
        if (_running) return;

        _running = true;
        OptimizeButton.IsEnabled = false;
        ProgressPanel.Visibility = Visibility.Visible;
        ResultText.Text = "Optimizing the volume…";
        ResultText.Foreground = (Brush)FindResource("TextBrush");
        LogBox.Text = "Starting defrag /O. Approve the Windows administrator prompt if it appears.\r\n";

        try
        {
            var progress = new Progress<string>(text =>
            {
                if (!IsVisible) return;
                LogBox.Text = text;
                LogBox.ScrollToEnd();
            });

            var result = await _service.RunAsync(ElevatedTool.Defrag, $"{_volume.DriveLetter}:", progress);

            if (IsVisible)
            {
                ResultText.Text = result.Message;
                ResultText.Foreground = (Brush)FindResource(result.Success ? "TextBrush" : "DangerBrush");
                if (result.Log.Length > 0)
                {
                    LogBox.Text = result.Log;
                    LogBox.ScrollToEnd();
                }
            }

            _onFinished?.Invoke();
        }
        catch (Exception ex)
        {
            if (IsVisible)
            {
                ResultText.Text = ex.Message;
                ResultText.Foreground = (Brush)FindResource("DangerBrush");
            }
        }
        finally
        {
            _running = false;
            if (IsVisible) OptimizeButton.IsEnabled = true;
        }
    }

    private void Log_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (sender is System.Windows.Controls.TextBox box) box.ScrollToEnd();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        try { DragMove(); }
        catch (InvalidOperationException) { /* released mid-drag */ }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        NativeMethods.EnableRoundedCorners(new WindowInteropHelper(this).Handle);
    }
}
