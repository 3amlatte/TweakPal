using System.Windows;
using System.Windows.Interop;
using TweakPal.Interop;

namespace TweakPal.Views;

public partial class UpdateProgressDialog : Window
{
    public UpdateProgressDialog(string subtitle)
    {
        InitializeComponent();
        SubtitleText.Text = subtitle;
    }

    public void Report(double percent, string message)
    {
        Progress.Value = Math.Clamp(percent, 0, 100);
        if (!string.IsNullOrWhiteSpace(message)) StatusText.Text = message;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        NativeMethods.EnableRoundedCorners(new WindowInteropHelper(this).Handle);
    }
}
