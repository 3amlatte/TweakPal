using System.Windows;
using System.Windows.Controls;
using TweakPal.Models;

namespace TweakPal.Views;

public partial class DisksView : UserControl
{
    public DisksView()
    {
        InitializeComponent();
    }

    private void Repair_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: VolumeRow volume }) return;

        DriveRepairDialog.Show(Window.GetWindow(this), volume,
            () => (DataContext as ViewModels.HardwareViewModel)?.RefreshCommand.Execute(null));
    }

    private void Optimize_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: VolumeRow volume }) return;

        DiskOptimizeDialog.Show(Window.GetWindow(this), volume,
            () => (DataContext as ViewModels.HardwareViewModel)?.RefreshCommand.Execute(null));
    }
}
