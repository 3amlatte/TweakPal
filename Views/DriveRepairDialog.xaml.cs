using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using TweakPal.Interop;
using TweakPal.Models;
using TweakPal.Services;

namespace TweakPal.Views;

public partial class DriveRepairDialog : Window
{
    private readonly VolumeRow _volume;
    private readonly Action? _onFinished;
    private readonly DiskRepairService _service = new();
    private readonly bool _isSystemDrive;
    private bool _running;
    private bool _confirming;
    private string _lastCheckLog = string.Empty;
    private int _lastCheckExit = -1;
    private DateTime _lastCheckAt = DateTime.MinValue;

    public DriveRepairDialog(VolumeRow volume, Action? onFinished)
    {
        InitializeComponent();
        _volume = volume;
        _onFinished = onFinished;
        _isSystemDrive = IsSystemDrive(volume.DriveLetter);

        DriveTitle.Text = $"Repair {volume.Title}";
        DriveSubtitle.Text = volume.StatusText.Length > 0
            ? $"Windows reports: {volume.StatusText}"
            : "Windows reports a volume health warning.";
        DriveLetterChip.Text = $"{volume.DriveLetter}:";
        FileSystemChip.Text = volume.FileSystem.Length > 0 ? volume.FileSystem : "Unknown file system";
        UsageChip.Text = volume.UsageText;
        StatusChip.Text = volume.StatusText.Length > 0 ? volume.StatusText : "Health warning";

        if (_isSystemDrive)
        {
            WarningText.Text =
                "This is the Windows system drive. chkdsk cannot repair it while Windows is running, " +
                "so TweakPal will schedule a check for the next restart. Back up important files first.";
            RepairButton.Content = "Schedule repair";
        }
        else
        {
            WarningText.Text =
                "Back up important files before repairing. chkdsk fixes the file system, but it cannot " +
                "recover files that are already lost. This drive will be unavailable while it runs, and " +
                "all open files on it will be closed.";
        }

        RepairButton.IsEnabled = false;
        Loaded += (_, _) => BackupCheck.Focus();
    }

    public static void Show(Window? owner, VolumeRow volume, Action? onFinished)
    {
        var existing = Application.Current?.Windows.OfType<DriveRepairDialog>()
            .FirstOrDefault(d => d.DriveLetter.Equals(volume.DriveLetter, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            existing.Activate();
            return;
        }

        var dialog = new DriveRepairDialog(volume, onFinished);

        if (owner is not null)
        {
            dialog.Owner = owner;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        dialog.Show();
    }

    public string DriveLetter => _volume.DriveLetter;

    /// <summary>Populates the confirmation state for documentation screenshots.</summary>
    public void PrepareConfirmationForScreenshot()
    {
        BeginConfirmation(true,
            "Corrupt file record segment 42.\r\n" +
            "Cross-linked file records detected.\r\n" +
            "Deleting corrupt file record segment 42.");
    }

    private void BackupCheck_Changed(object sender, RoutedEventArgs e)
        => RepairButton.IsEnabled = !_running && BackupCheck.IsChecked == true;

    private async void Check_Click(object sender, RoutedEventArgs e)
        => await RunCheckAsync();

    private async void Repair_Click(object sender, RoutedEventArgs e)
    {
        if (_running || _confirming) return;
        if (BackupCheck.IsChecked != true) return;

        ConfirmOverlay.Visibility = Visibility.Collapsed;

        // Reuse a check the user just ran so a 20 TB volume does not get scanned twice.
        if (DateTime.UtcNow - _lastCheckAt < TimeSpan.FromMinutes(10) &&
            _lastCheckExit is 0 or 1 or 2)
        {
            BeginConfirmation(IndicatesProblems(_lastCheckLog, _lastCheckExit), _lastCheckLog);
            return;
        }

        await RunCheckAsync(beforeRepair: true);
    }

    private async Task RunCheckAsync(bool beforeRepair = false)
    {
        if (_running || _confirming) return;
        if (beforeRepair && BackupCheck.IsChecked != true) return;

        _running = true;
        SetRunning(true);
        ProgressPanel.Visibility = Visibility.Visible;
        ConfirmOverlay.Visibility = Visibility.Collapsed;
        ResultText.Text = beforeRepair
            ? "Checking the file system before repairing…"
            : "Checking the file system…";
        ResultText.Foreground = (Brush)FindResource("TextBrush");
        LogBox.Text = "Starting chkdsk. Approve the Windows administrator prompt if it appears.\r\n";

        try
        {
            var progress = new Progress<string>(text =>
            {
                if (!IsVisible) return;
                LogBox.Text = text;
                LogBox.ScrollToEnd();
            });

            var result = await _service.RunAsync(_volume.DriveLetter, DriveRepairMode.Check,
                rescanBadSectors: false, progress);

            _lastCheckLog = result.Log;
            _lastCheckExit = result.ExitCode;
            _lastCheckAt = result.Success ? DateTime.UtcNow : DateTime.MinValue;

            if (IsVisible)
            {
                ResultText.Text = result.Message;
                ResultText.Foreground = (Brush)FindResource(result.Success ? "TextBrush" : "DangerBrush");
                if (result.Log.Length > 0)
                {
                    LogBox.Text = result.Log;
                    LogBox.ScrollToEnd();
                }
            }

            if (beforeRepair)
            {
                if (!result.Success || result.ExitCode == 3)
                    return;

                BeginConfirmation(IndicatesProblems(result.Log, result.ExitCode), result.Log);
            }
        }
        catch (Exception ex)
        {
            _lastCheckAt = DateTime.MinValue;
            if (IsVisible)
            {
                ResultText.Text = ex.Message;
                ResultText.Foreground = (Brush)FindResource("DangerBrush");
            }
        }
        finally
        {
            _running = false;
            if (IsVisible) SetRunning(false);
        }
    }

    private void BeginConfirmation(bool problems, string log)
    {
        _confirming = true;
        ConfirmTitle.Text = problems ? "Repair may delete damaged files" : "Start the repair?";

        ConfirmText.Text = problems
            ? "The read-only check found file-system problems. Repairing can remove, truncate or move " +
              "damaged files into FOUND.000. Back up anything important before you accept.\r\n\r\n" +
              BuildFindings(log)
            : "The read-only check found no file-system errors. Windows still flags this volume, so the " +
              "repair will update file-system metadata. It is unlikely to delete files, but continue only " +
              "if you have a backup.";

        if (_isSystemDrive)
            ConfirmText.Text += "\r\n\r\nThe repair will be scheduled for the next restart.";

        ConfirmAcceptButton.Content = problems ? "Accept and repair" : "Repair anyway";
        ConfirmOverlay.Visibility = Visibility.Visible;
    }

    private async void ConfirmAccept_Click(object sender, RoutedEventArgs e)
    {
        ConfirmOverlay.Visibility = Visibility.Collapsed;
        _confirming = false;
        await RunRepairAsync();
    }

    private void ConfirmDecline_Click(object sender, RoutedEventArgs e)
    {
        ConfirmOverlay.Visibility = Visibility.Collapsed;
        _confirming = false;
        ResultText.Text = "Repair declined. No changes were made.";
        ResultText.Foreground = (Brush)FindResource("TextBrush");
    }

    private async Task RunRepairAsync()
    {
        if (_running || _confirming) return;

        _running = true;
        SetRunning(true);
        ProgressPanel.Visibility = Visibility.Visible;
        ConfirmOverlay.Visibility = Visibility.Collapsed;
        ResultText.Text = _isSystemDrive ? "Scheduling the repair…" : "Repairing the file system…";
        ResultText.Foreground = (Brush)FindResource("TextBrush");
        LogBox.Text = "Starting chkdsk. Approve the Windows administrator prompt if it appears.\r\n";

        try
        {
            var progress = new Progress<string>(text =>
            {
                if (!IsVisible) return;
                LogBox.Text = text;
                LogBox.ScrollToEnd();
            });

            var result = await _service.RunAsync(_volume.DriveLetter, DriveRepairMode.Repair,
                RescanCheck.IsChecked == true, progress);

            // Force a fresh check before any later repair attempt.
            _lastCheckAt = DateTime.MinValue;
            _lastCheckLog = string.Empty;
            _lastCheckExit = -1;

            if (IsVisible)
            {
                ResultText.Text = result.Message;
                ResultText.Foreground = (Brush)FindResource(result.Success ? "TextBrush" : "DangerBrush");
                if (result.Log.Length > 0)
                {
                    LogBox.Text = result.Log;
                    LogBox.ScrollToEnd();
                }
            }

            _onFinished?.Invoke();
        }
        catch (Exception ex)
        {
            if (IsVisible)
            {
                ResultText.Text = ex.Message;
                ResultText.Foreground = (Brush)FindResource("DangerBrush");
            }
        }
        finally
        {
            _running = false;
            if (IsVisible) SetRunning(false);
        }
    }

    private static bool IndicatesProblems(string log, int exitCode)
    {
        if (exitCode is 1 or 2) return true;
        if (exitCode != 0) return false;
        if (log.Contains("found no problems", StringComparison.OrdinalIgnoreCase) ||
            log.Contains("No further action is required", StringComparison.OrdinalIgnoreCase))
            return false;

        return log.Contains("found problems", StringComparison.OrdinalIgnoreCase) ||
               log.Contains("errors found", StringComparison.OrdinalIgnoreCase) ||
               log.Contains("corrupt", StringComparison.OrdinalIgnoreCase) ||
               log.Contains("cross-link", StringComparison.OrdinalIgnoreCase) ||
               log.Contains("crosslinked", StringComparison.OrdinalIgnoreCase) ||
               log.Contains("deleting", StringComparison.OrdinalIgnoreCase) ||
               log.Contains("truncat", StringComparison.OrdinalIgnoreCase) ||
               log.Contains("unreadable", StringComparison.OrdinalIgnoreCase);
    }

    private static string BuildFindings(string log)
    {
        string[] markers =
        [
            "error", "corrupt", "invalid", "cross-link", "crosslinked",
            "deleting", "truncat", "unreadable"
        ];

        var lines = log.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0)
            .Where(line => markers.Any(marker => line.Contains(marker, StringComparison.OrdinalIgnoreCase)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(8)
            .Select(line => line.Length > 180 ? line[..180] + "…" : line)
            .ToList();

        return lines.Count > 0
            ? "The check reported:\r\n• " + string.Join("\r\n• ", lines)
            : "The check reported errors but did not list individual files. Windows does not provide a per-file preview.";
    }

    private void SetRunning(bool running)
    {
        CheckButton.IsEnabled = !running;
        RepairButton.IsEnabled = !running && BackupCheck.IsChecked == true;
        BackupCheck.IsEnabled = !running;
        RescanCheck.IsEnabled = !running;
        RunNote.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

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

    private static bool IsSystemDrive(string letter)
    {
        var root = Path.GetPathRoot(Environment.SystemDirectory);
        return root is not null &&
               string.Equals(root.TrimEnd('\\', ':'), letter.TrimEnd('\\', ':'),
                   StringComparison.OrdinalIgnoreCase);
    }
}
