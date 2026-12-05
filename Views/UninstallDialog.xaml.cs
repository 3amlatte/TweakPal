using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using TweakPal.Interop;
using TweakPal.Models;

namespace TweakPal.Views;

public partial class UninstallDialog : Window
{
    public UninstallDialog(InstalledProgram program, bool automaticAvailable, string automaticDescription)
    {
        InitializeComponent();

        ProgramNameText.Text = program.Name;
        ProgramNameText.ToolTip = program.Name;
        ProgramMetaText.Text = $"{program.VersionText}  ·  {program.PublisherText}  ·  {program.SizeText}";
        AutomaticDescriptionText.Text = automaticDescription;
        AutomaticButton.IsEnabled = automaticAvailable;

        if (!automaticAvailable) AutomaticButton.ToolTip = automaticDescription;
    }

    public UninstallChoice Choice { get; private set; } = UninstallChoice.Cancel;

    public static UninstallChoice Ask(Window? owner, InstalledProgram program, bool automaticAvailable,
        string automaticDescription)
    {
        var dialog = new UninstallDialog(program, automaticAvailable, automaticDescription);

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
        return dialog.Choice;
    }

    private void Automatic_Click(object sender, RoutedEventArgs e)
    {
        Choice = UninstallChoice.Automatic;
        DialogResult = true;
    }

    private void Manual_Click(object sender, RoutedEventArgs e)
    {
        Choice = UninstallChoice.Manual;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        Choice = UninstallChoice.Cancel;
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
