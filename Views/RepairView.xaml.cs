using System.Windows;
using System.Windows.Controls;
using TweakPal.Models;
using TweakPal.ViewModels;

namespace TweakPal.Views;

public partial class RepairView : UserControl
{
    public RepairView()
    {
        InitializeComponent();
    }

    private void Repair_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: VolumeRow volume }) return;

        DriveRepairDialog.Show(Window.GetWindow(this), volume,
            () => (DataContext as HardwareViewModel)?.RefreshCommand.Execute(null));
    }
}
