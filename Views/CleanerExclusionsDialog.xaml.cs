using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Microsoft.Win32;
using TweakPal.Interop;
using TweakPal.Services;

namespace TweakPal.Views;

public partial class CleanerExclusionsDialog : Window
{
    private readonly AppSettings _settings;
    private readonly Action _onChanged;
    private readonly ObservableCollection<string> _paths = [];

    public CleanerExclusionsDialog(AppSettings settings, Action onChanged)
    {
        InitializeComponent();
        _settings = settings;
        _onChanged = onChanged;

        foreach (var path in settings.CleanerExclusions ?? [])
            if (!string.IsNullOrWhiteSpace(path)) _paths.Add(path);

        ExclusionsList.ItemsSource = _paths;
    }

    public static void Show(Window? owner, AppSettings settings, Action onChanged)
    {
        var dialog = new CleanerExclusionsDialog(settings, onChanged);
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
    }

    private void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Exclude a folder from the cleaner" };
        if (dialog.ShowDialog() != true) return;

        var path = dialog.FolderName.TrimEnd('\\');
        if (path.Length == 0) return;
        if (_paths.Any(p => p.Equals(path, StringComparison.OrdinalIgnoreCase))) return;

        _paths.Add(path);
        Save();
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: string path }) return;
        _paths.Remove(path);
        Save();
    }

    private void Save()
    {
        _settings.CleanerExclusions = _paths.ToList();
        _settings.Save();
        _onChanged();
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
