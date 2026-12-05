using System.Drawing;
using System.IO;
using System.Windows;
using Forms = System.Windows.Forms;

namespace TweakPal.Services;

/// <summary>Small tray icon with quick actions for the running app.</summary>
public sealed class TrayIconService : IDisposable
{
    private readonly MainWindow _window;
    private readonly Forms.NotifyIcon _icon;
    private bool _disposed;

    public TrayIconService(MainWindow window)
    {
        _window = window;
        _icon = new Forms.NotifyIcon
        {
            Text = "TweakPal",
            Visible = true,
            Icon = LoadIcon()
        };

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open TweakPal", null, (_, _) => ShowWindow());
        menu.Items.Add("Scan drivers", null, (_, _) =>
        {
            ShowWindow();
            window.Dispatcher.Invoke(() => window.ViewModel.ScanCommand.Execute(null));
        });
        menu.Items.Add("Run maintenance", null, (_, _) =>
        {
            ShowWindow();
            window.Dispatcher.Invoke(() => window.ViewModel.SettingsPage.RunMaintenanceCommand.Execute(null));
        });
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) =>
        {
            _icon.Visible = false;
            Application.Current.Shutdown();
        });

        _icon.ContextMenuStrip = menu;
        _icon.DoubleClick += (_, _) => ShowWindow();
    }

    private void ShowWindow()
    {
        _window.Dispatcher.Invoke(() =>
        {
            if (!_window.IsVisible) _window.Show();
            if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
            _window.Activate();
        });
    }

    private static Icon LoadIcon()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
                return Icon.ExtractAssociatedIcon(exe) ?? SystemIcons.Application;
        }
        catch
        {
            // fall back to the system icon
        }

        return SystemIcons.Application;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _icon.Visible = false;
        _icon.Dispose();
    }
}
