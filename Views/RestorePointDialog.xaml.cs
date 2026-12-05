using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using TweakPal.Interop;

namespace TweakPal.Views;

public partial class RestorePointDialog : Window
{
    private const string DefaultDescription = "TweakPal manual restore point";

    public RestorePointDialog(string defaultDescription = DefaultDescription)
    {
        InitializeComponent();
        DescriptionBox.Text = defaultDescription;
        Loaded += (_, _) =>
        {
            DescriptionBox.Focus();
            DescriptionBox.SelectAll();
        };
    }

    public string? Description { get; private set; }

    /// <summary>Leaves the caret at the end so screenshots do not capture the full selection highlight.</summary>
    public void PrepareForScreenshot()
    {
        DescriptionBox.Select(DescriptionBox.Text.Length, 0);
    }

    public static string? Ask(Window? owner)
    {
        var dialog = new RestorePointDialog();

        if (owner is not null)
        {
            dialog.Owner = owner;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        dialog.ShowDialog();
        return dialog.Description;
    }

    private void Create_Click(object sender, RoutedEventArgs e)
    {
        var text = DescriptionBox.Text.Trim();
        Description = text.Length == 0 ? DefaultDescription : text;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        Description = null;
        DialogResult = false;
    }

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
