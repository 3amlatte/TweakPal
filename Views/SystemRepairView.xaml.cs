using System.Windows.Controls;

namespace TweakPal.Views;

public partial class SystemRepairView : UserControl
{
    public SystemRepairView()
    {
        InitializeComponent();
    }

    private void Log_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is TextBox box) box.ScrollToEnd();
    }
}
