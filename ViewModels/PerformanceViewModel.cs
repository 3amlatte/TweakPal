using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using TweakPal.Infrastructure;
using TweakPal.Models;
using TweakPal.Services;

namespace TweakPal.ViewModels;

public sealed class PerformanceViewModel : ObservableObject
{
    private readonly PerformanceService _service = new();
    private readonly DispatcherTimer _timer;
    private bool _refreshing;
    private bool _isRunning;
    private double _cpuPercent;
    private double _memoryPercent;
    private double _diskPercent;
    private string _cpuDetail = "Sampling…";
    private string _memoryDetail = "Sampling…";
    private string _diskDetail = "Sampling…";
    private string _networkDown = "0 B/s";
    private string _networkUp = "0 B/s";
    private string _status = "Starting counters…";

    public PerformanceViewModel()
    {
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => _ = RefreshAsync();

        ToggleCommand = new RelayCommand(Toggle);
        RefreshCommand = new RelayCommand(() => _ = RefreshAsync());
        EndTaskCommand = new RelayCommand(EndTask);
        OpenLocationCommand = new RelayCommand(OpenLocation);
    }

    public ObservableCollection<ProcessUsage> Processes { get; } = [];
    public RelayCommand ToggleCommand { get; }
    public RelayCommand RefreshCommand { get; }
    public RelayCommand EndTaskCommand { get; }
    public RelayCommand OpenLocationCommand { get; }

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (!Set(ref _isRunning, value)) return;
            OnPropertyChanged(nameof(ToggleText));
        }
    }

    public string ToggleText => IsRunning ? "Pause" : "Resume";

    public double CpuPercent
    {
        get => _cpuPercent;
        private set => Set(ref _cpuPercent, value);
    }

    public double MemoryPercent
    {
        get => _memoryPercent;
        private set => Set(ref _memoryPercent, value);
    }

    public double DiskPercent
    {
        get => _diskPercent;
        private set => Set(ref _diskPercent, value);
    }

    public string CpuDetail
    {
        get => _cpuDetail;
        private set => Set(ref _cpuDetail, value);
    }

    public string MemoryDetail
    {
        get => _memoryDetail;
        private set => Set(ref _memoryDetail, value);
    }

    public string DiskDetail
    {
        get => _diskDetail;
        private set => Set(ref _diskDetail, value);
    }

    public string NetworkDown
    {
        get => _networkDown;
        private set => Set(ref _networkDown, value);
    }

    public string NetworkUp
    {
        get => _networkUp;
        private set => Set(ref _networkUp, value);
    }

    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public void Start()
    {
        if (!_timer.IsEnabled) _timer.Start();
        IsRunning = true;
        _ = RefreshAsync();
    }

    public void Stop()
    {
        _timer.Stop();
        IsRunning = false;
    }

    private void Toggle()
    {
        if (IsRunning) Stop();
        else Start();
    }

    private void EndTask(object? parameter)
    {
        if (parameter is not ProcessUsage usage) return;
        if (usage.Pid == Environment.ProcessId)
        {
            MessageBox.Show("TweakPal cannot end its own process from here.", "TweakPal",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var answer = MessageBox.Show(
            $"End {usage.Name} (PID {usage.Pid})?\n\nUnsaved work in that process will be lost.",
            "End task", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes) return;

        try
        {
            using var process = Process.GetProcessById(usage.Pid);
            process.Kill(entireProcessTree: true);
            _ = RefreshAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not end {usage.Name}: {ex.Message}", "TweakPal",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OpenLocation(object? parameter)
    {
        if (parameter is not ProcessUsage usage || !usage.HasPath) return;

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{usage.Path}\"")
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not open {usage.Path}: {ex.Message}");
        }
    }

    private async Task RefreshAsync()
    {
        if (_refreshing) return;
        _refreshing = true;

        try
        {
            var snapshot = await Task.Run(_service.GetSnapshot);

            CpuPercent = snapshot.CpuPercent;
            MemoryPercent = snapshot.MemoryPercent;
            DiskPercent = snapshot.DiskFreePercent;

            CpuDetail = $"{snapshot.CpuPercent:0}% busy";
            MemoryDetail = $"{Fmt.Bytes((long)snapshot.MemoryUsedBytes)} / {Fmt.Bytes((long)snapshot.MemoryTotalBytes)}";
            DiskDetail = $"{Fmt.Bytes((long)snapshot.DiskFreeBytes)} free of {Fmt.Bytes((long)snapshot.DiskTotalBytes)}";
            NetworkDown = $"{Fmt.Bytes((long)snapshot.NetworkDownBps)}/s";
            NetworkUp = $"{Fmt.Bytes((long)snapshot.NetworkUpBps)}/s";

            Processes.Clear();
            foreach (var process in snapshot.Processes) Processes.Add(process);

            Status = $"Updated {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex)
        {
            Status = $"Sampling failed: {ex.Message}";
            AppLog.Warn($"Performance sampling failed: {ex.Message}");
        }
        finally
        {
            _refreshing = false;
        }
    }
}
