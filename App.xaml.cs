using System.Windows;
using TweakPal.Services;

namespace TweakPal;

public partial class App : Application, IDisposable
{
    private static Mutex? _instanceMutex;
    private TrayIconService? _tray;

    public void Dispose()
    {
        _tray?.Dispose();
        _tray = null;
        GC.SuppressFinalize(this);
    }

    public App()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Infrastructure.AppLog.Error("Fatal unhandled exception", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Infrastructure.AppLog.Error("Unobserved task exception", e.Exception);
            e.SetObserved();
        };
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        int packageIndex = Array.FindIndex(e.Args, a => a.Equals("--package-update", StringComparison.OrdinalIgnoreCase));
        if (packageIndex >= 0)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Shutdown(UpdatePackager.Run(e.Args));
            return;
        }

        if (RestoreRunner.IsCommand(e.Args))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            int code = Task.Run(() => RestoreRunner.RunAsync(e.Args)).GetAwaiter().GetResult();
            Shutdown(code);
            return;
        }

        if (ElevatedToolRunner.IsCommand(e.Args))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            int code = Task.Run(() => ElevatedToolRunner.RunAsync(e.Args)).GetAwaiter().GetResult();
            Shutdown(code);
            return;
        }

        if (DiskRepairRunner.IsCommand(e.Args))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            int code = Task.Run(() => DiskRepairRunner.RunAsync(e.Args)).GetAwaiter().GetResult();
            Shutdown(code);
            return;
        }

        if (e.Args.Any(a => a.Equals(HardwareRunner.Command, StringComparison.OrdinalIgnoreCase)))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            int code = Task.Run(() => HardwareRunner.RunAsync(e.Args)).GetAwaiter().GetResult();
            Shutdown(code);
            return;
        }

        if (e.Args.Any(a => a.Equals("--maintenance", StringComparison.OrdinalIgnoreCase)))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            int code = Task.Run(() => MaintenanceRunner.RunAsync()).GetAwaiter().GetResult();
            Shutdown(code);
            return;
        }

        if (e.Args.Any(a => a.Equals("--selftest", StringComparison.OrdinalIgnoreCase)))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Task.Run(() => SelfTest.RunAsync(e.Args)).GetAwaiter().GetResult();
            Shutdown(0);
            return;
        }

        var startupSettings = AppSettings.Load();

        int themeArg = Array.FindIndex(e.Args, a => a.Equals("--set-theme", StringComparison.OrdinalIgnoreCase));
        if (themeArg >= 0 && e.Args.Length > themeArg + 1)
        {
            var theme = ThemeCatalog.Get(e.Args[themeArg + 1]);
            startupSettings.ThemeId = theme.Id;
            startupSettings.Save();
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Shutdown(0);
            return;
        }

        try
        {
            ThemeService.Apply(ThemeCatalog.Get(startupSettings.ThemeId));
        }
        catch (Exception ex)
        {
            Infrastructure.AppLog.Error("Could not apply the saved theme", ex);
            ThemeService.Apply(ThemeCatalog.All[0]);
        }

        if (e.Args.Any(a => a.Equals("--render", StringComparison.OrdinalIgnoreCase)))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Dispatcher.InvokeAsync(async () =>
            {
                try
                {
                    await RenderTool.RunAsync(e.Args);
                }
                catch (Exception ex)
                {
                    Infrastructure.AppLog.Error("Screenshot render failed", ex);
                }
                finally
                {
                    Shutdown();
                }
            });
            return;
        }

        int applyIndex = Array.FindIndex(e.Args, a => a.Equals("--apply-plan", StringComparison.OrdinalIgnoreCase));
        if (applyIndex >= 0)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            int exitCode = 1;
            try
            {
                if (e.Args.Length > applyIndex + 1) exitCode = ApplyPlanRunner.Run(e.Args[applyIndex + 1]);
            }
            catch (Exception ex)
            {
                Infrastructure.AppLog.Error("Apply plan crashed", ex);
            }

            Shutdown(exitCode);
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            Infrastructure.AppLog.Error("Unhandled UI exception", args.Exception);
            MessageBox.Show(args.Exception.Message, "TweakPal", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        _instanceMutex = new Mutex(true, "TweakPal.SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            MessageBox.Show("TweakPal is already running.", "TweakPal",
                MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        var window = new MainWindow(startupSettings);
        if (e.Args.Any(a => a.Equals("--show-tools", StringComparison.OrdinalIgnoreCase)))
            window.ViewModel.SelectedPage = window.ViewModel.ToolsPage;
        MainWindow = window;
        window.Show();
        try
        {
            _tray = new TrayIconService(window);
        }
        catch (Exception ex)
        {
            Infrastructure.AppLog.Warn($"Could not create the tray icon: {ex.Message}");
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Dispose();
        base.OnExit(e);
    }
}
