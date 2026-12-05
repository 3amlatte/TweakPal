using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TweakPal.Infrastructure;
using TweakPal.Models;
using TweakPal.ViewModels;
using TweakPal.Views;

namespace TweakPal.Services;

/// <summary>Dev-only screenshot mode: TweakPal.exe --render [output-directory]</summary>
public static class RenderTool
{
    public static async Task RunAsync(string[] args)
    {
        int index = Array.FindIndex(args, a => a.Equals("--render", StringComparison.OrdinalIgnoreCase));
        var output = index >= 0 && args.Length > index + 1
            ? args[index + 1]
            : Path.Combine(Path.GetTempPath(), "tweakpal-render");

        Directory.CreateDirectory(output);
        RenderGlyphSheet(output);

        var window = new MainWindow
        {
            AutoStart = false,
            Width = 1280,
            Height = 820,
            Left = 40,
            Top = 40,
            WindowStartupLocation = WindowStartupLocation.Manual
        };

        window.Show();
        await Task.Delay(400);
        AppLog.Info("Render: window shown.");

        var scanTask = window.ViewModel.ScanForRenderAsync();
        await Task.Delay(1600);
        Save(window, Path.Combine(output, "scanning.png"));

        await scanTask;
        AppLog.Info("Render: scan finished.");

        try
        {
            await window.ViewModel.Cleaner.AnalyzeForRenderAsync();
            AppLog.Info("Render: cleaner analysis finished.");
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Render: cleaner analysis failed: {ex.Message}");
        }

        try
        {
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (Directory.Exists(programFiles))
            {
                window.ViewModel.Tools.Storage.RootPath = programFiles;
                await window.ViewModel.Tools.Storage.AnalyzeForRenderAsync();
                AppLog.Info("Render: storage analysis finished.");
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Render: storage analysis failed: {ex.Message}");
        }

        try
        {
            await window.ViewModel.Tools.Updates.RefreshForRenderAsync();
            AppLog.Info("Render: winget update list finished.");
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Render: winget update list failed: {ex.Message}");
        }

        try
        {
            await window.ViewModel.Tools.Hardware.RefreshForRenderAsync();
            AppLog.Info("Render: hardware health finished.");
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Render: hardware health failed: {ex.Message}");
        }

        window.ViewModel.Tools.Restore.PrepareDemo();

        await Task.Delay(500);

        foreach (var page in window.ViewModel.NavPages.Where(p => p.Title != "Tools"))
        {
            window.ViewModel.SelectedPage = page;
            await Task.Delay(420);
            AppLog.Info($"Render: saving {page.Title}.");
            Save(window, Path.Combine(output, $"{page.Title.ToLowerInvariant().Replace(' ', '-')}.png"));
        }

        try
        {
            window.ViewModel.SelectedPage = window.ViewModel.StoragePage;
            window.ViewModel.Tools.Storage.SetSection(StorageSection.Disks);
            await Task.Delay(2500);
            Save(window, Path.Combine(output, "storage-disks.png"));

            window.ViewModel.Tools.Storage.SetSection(StorageSection.Repair);
            await Task.Delay(1800);
            Save(window, Path.Combine(output, "storage-repair.png"));

            window.ViewModel.Tools.Storage.SetSection(StorageSection.Analyze);
            AppLog.Info("Render: storage disks and repair saved.");
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Render: storage disks and repair failed: {ex.Message}");
        }

        try
        {
            var volume = window.ViewModel.Tools.Hardware.Volumes.FirstOrDefault(v => v.IsWarning);
            if (volume is not null)
            {
                var dialog = new DriveRepairDialog(volume, null)
                {
                    Owner = window,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner
                };
                dialog.Show();
                await Task.Delay(450);
                Save(dialog, Path.Combine(output, "drive-repair.png"));

                dialog.PrepareConfirmationForScreenshot();
                await Task.Delay(350);
                Save(dialog, Path.Combine(output, "drive-repair-confirm.png"));

                dialog.Close();
                AppLog.Info("Render: drive repair dialog saved.");
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Render: drive repair dialog failed: {ex.Message}");
        }

        try
        {
            window.ViewModel.SelectedPage = window.ViewModel.NavPages.First(p => p.Title == "Settings");
            await Task.Delay(250);
            var card = FindVisual<FrameworkElement>(window, e => e.Name == "AppUpdatesCard");
            if (card is not null)
            {
                card.BringIntoView();
                await Task.Delay(350);
                Save(window, Path.Combine(output, "settings-updates.png"));
                AppLog.Info("Render: app update settings saved.");
            }

            var diagnostics = FindVisual<FrameworkElement>(window, e => e.Name == "DiagnosticsCard");
            if (diagnostics is not null)
            {
                diagnostics.BringIntoView();
                await Task.Delay(350);
                Save(window, Path.Combine(output, "settings-diagnostics.png"));
                AppLog.Info("Render: diagnostics settings saved.");
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Render: app update settings failed: {ex.Message}");
        }

        window.ViewModel.SelectedPage = window.ViewModel.ToolsPage;

        foreach (var tab in window.ViewModel.Tools.Tabs)
        {
            window.ViewModel.Tools.SelectedTab = tab;
            var delay = tab.Content switch
            {
                PerformanceViewModel => 2200,
                SecurityViewModel => 6000,
                NetworkViewModel => 3500,
                AutorunsViewModel => 6000,
                HardwareViewModel => 1800,
                _ => 550
            };
            await Task.Delay(delay);
            AppLog.Info($"Render: saving tools/{tab.Title}.");
            Save(window, Path.Combine(output,
                $"tools-{tab.Title.ToLowerInvariant().Replace(' ', '-')}.png"));
        }

        window.ViewModel.SelectedPage = window.ViewModel.NavPages[1];

        try
        {
            window.ViewModel.SelectedPage = window.ViewModel.DriversPage;
            window.ViewModel.Drivers.SetSection(DriversSection.Backup);
            await Task.Delay(500);
            Save(window, Path.Combine(output, "drivers-backup.png"));

            window.ViewModel.Backup.PrepareDemoHistory();
            window.ViewModel.Backup.IsHistoryTab = true;
            await Task.Delay(450);
            Save(window, Path.Combine(output, "backup-history.png"));

            window.ViewModel.Backup.IsBackupsTab = true;
            window.ViewModel.Drivers.SetSection(DriversSection.Drivers);
            AppLog.Info("Render: driver backup screenshots saved.");
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Render: backup screenshots failed: {ex.Message}");
        }

        try
        {
            var sample = new InstalledProgram
            {
                Name = "Example Application",
                Version = "4.2.1",
                Publisher = "Example Software Ltd.",
                SizeBytes = 184_000_000
            };

            var dialog = new UninstallDialog(sample, true,
                "Windows Installer (MSI) silent uninstall. Windows may still ask for administrator approval.")
            {
                Owner = window,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = 80,
                Top = 80
            };

            dialog.Show();
            await Task.Delay(400);
            Save(dialog, Path.Combine(output, "uninstall-dialog.png"));
            dialog.Close();
            AppLog.Info("Render: uninstall dialog saved.");
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Render: uninstall dialog failed: {ex.Message}");
        }

        try
        {
            var dialog = new RestorePointDialog
            {
                Owner = window,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = 80,
                Top = 80
            };

            dialog.Show();
            await Task.Delay(300);
            dialog.PrepareForScreenshot();
            await Task.Delay(120);
            Save(dialog, Path.Combine(output, "restore-point-dialog.png"));
            dialog.Close();
            AppLog.Info("Render: restore point dialog saved.");
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Render: restore point dialog failed: {ex.Message}");
        }

        try
        {
            var update = new AppUpdateInfo(
                new Version(2, 0, 1),
                "2.0.1",
                "https://example.com/TweakPal-1.5.1.zip",
                new string('A', 64),
                "• Faster driver scanning\n• Cleaner memory use\n• Fixed white text in Tools tabs\n• Improved update checks",
                DateTime.UtcNow.AddDays(-1));

            var dialog = new UpdateDialog(update)
            {
                Owner = window,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = 80,
                Top = 80
            };

            dialog.Show();
            await Task.Delay(350);
            Save(dialog, Path.Combine(output, "update-dialog.png"));
            dialog.Close();
            AppLog.Info("Render: update dialog saved.");
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Render: update dialog failed: {ex.Message}");
        }

        try
        {
            ThemeService.Apply(ThemeCatalog.Get("violet"));
            window.ViewModel.SelectedPage = window.ViewModel.NavPages[0];
            await Task.Delay(450);
            Save(window, Path.Combine(output, "theme-violet.png"));
            AppLog.Info("Render: theme violet saved.");

            ThemeService.Apply(ThemeCatalog.Get("midnight"));
            window.ViewModel.SelectedPage = window.ViewModel.NavPages[0];
            await Task.Delay(500);
            Save(window, Path.Combine(output, "theme-midnight.png"));
            ThemeService.Apply(ThemeCatalog.Get("ocean"));
            await Task.Delay(250);
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Render: live theme switch failed: {ex.Message}");
        }

        window.ViewModel.SelectedPage = window.ViewModel.NavPages[1];
        await Task.Delay(250);
        window.ViewModel.PrepareDemoOverlay();
        await Task.Delay(420);
        AppLog.Info("Render: saving overlay.");
        Save(window, Path.Combine(output, "update-overlay.png"));

        window.Close();
        AppLog.Info("Render: done.");
    }

    private static void RenderGlyphSheet(string output)
    {
        var codes = new (string Code, string Name)[]
        {
            ("E80F", "Home"), ("E7F4", "Monitor"), ("E8B7", "Folder"), ("E713", "Settings"),
            ("E81C", "History"), ("E950", "Chip"), ("E774", "Globe"), ("E896", "Download"),
            ("E73E", "Check"), ("E921", "Minimize"), ("E922", "Maximize"), ("E923", "Restore"),
            ("E8BB", "Close"), ("E72E", "Lock"), ("E7BA", "Warning"), ("E8D6", "Headphone"),
            ("E702", "Bluetooth"), ("E88E", "USB"), ("E962", "Mouse"), ("E765", "Keyboard"),
            ("E7FC", "Game"), ("E722", "Camera"), ("E83F", "Battery"), ("E749", "Print"),
            ("E7F2", "Phone"), ("E721", "Search"), ("E9D9", "Diagnostic"),
            ("EDA2", "Drive?"), ("E850", "Battery2"), ("E7F8", "Alt?"), ("E88E", "USB2")
        };

        var grid = new UniformGrid
        {
            Columns = 6,
            Background = new SolidColorBrush(Color.FromRgb(0x10, 0x19, 0x27))
        };

        foreach (var (code, name) in codes)
        {
            var panel = new StackPanel
            {
                Margin = new Thickness(6),
                HorizontalAlignment = HorizontalAlignment.Center
            };

            panel.Children.Add(new TextBlock
            {
                Text = char.ConvertFromUtf32(Convert.ToInt32(code, 16)),
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 26,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center
            });

            panel.Children.Add(new TextBlock
            {
                Text = $"{code} {name}",
                FontSize = 9.5,
                Foreground = new SolidColorBrush(Color.FromRgb(0x96, 0xA7, 0xBE)),
                HorizontalAlignment = HorizontalAlignment.Center
            });

            grid.Children.Add(panel);
        }

        var window = new Window
        {
            Width = 860,
            Height = 430,
            WindowStyle = WindowStyle.None,
            Content = grid,
            Background = new SolidColorBrush(Color.FromRgb(0x08, 0x0D, 0x15)),
            Left = 80,
            Top = 80,
            WindowStartupLocation = WindowStartupLocation.Manual
        };

        window.Show();
        window.UpdateLayout();
        Save(window, Path.Combine(output, "glyphs.png"));
        window.Close();
    }

    private static T? FindVisual<T>(DependencyObject parent, Func<T, bool> predicate) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match && predicate(match)) return match;

            var result = FindVisual(child, predicate);
            if (result is not null) return result;
        }

        return null;
    }

    private static void Save(Window window, string path)
    {
        var visual = window.Content as Visual ?? window;
        var size = window.Content as FrameworkElement;

        var bitmap = new RenderTargetBitmap(
            Math.Max(1, (int)(size?.ActualWidth ?? window.ActualWidth)),
            Math.Max(1, (int)(size?.ActualHeight ?? window.ActualHeight)),
            96, 96, PixelFormats.Pbgra32);

        bitmap.Render(visual);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));

        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
