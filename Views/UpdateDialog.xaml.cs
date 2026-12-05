using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using TweakPal.Interop;
using TweakPal.Services;

namespace TweakPal.Views;

public partial class UpdateDialog : Window
{
    public UpdateDialog(AppUpdateInfo update)
    {
        InitializeComponent();

        VersionText.Text = $"TweakPal {update.VersionText}  ·  you have {Infrastructure.AppInfo.VersionText}";
        NotesText.Text = string.IsNullOrWhiteSpace(update.Notes)
            ? "A newer version of TweakPal is ready to install."
            : update.Notes;
    }

    public static bool Ask(Window? owner, AppUpdateInfo update)
    {
        var dialog = new UpdateDialog(update);

        if (owner is not null)
        {
            dialog.Owner = owner;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        return dialog.ShowDialog() == true;
    }

    private void Install_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private void Later_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;

        try { DragMove(); }
        catch (InvalidOperationException) { /* the mouse was released mid-drag */ }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        NativeMethods.EnableRoundedCorners(new WindowInteropHelper(this).Handle);
    }
}
