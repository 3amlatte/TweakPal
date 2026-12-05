using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using TweakPal.Infrastructure;
using TweakPal.Models;
using TweakPal.Services;

namespace TweakPal.ViewModels;

public sealed class NetworkViewModel : ObservableObject, IDisposable
{
    private readonly NetworkService _service = new();
    private readonly ElevatedToolService _tools = new();
    private CancellationTokenSource? _cts;
    private bool _isBusy;
    private bool _isLoaded;
    private bool _isError;
    private string _status = "Reading network adapters…";
    private string _logText = string.Empty;
    private string _resultMessage = string.Empty;
    private DateTime? _lastUpdated;

    public NetworkViewModel()
    {
        RefreshCommand = new RelayCommand(RefreshAsync, () => !IsBusy);
        FlushDnsCommand = new RelayCommand(() => RunRepairAsync(ElevatedTool.FlushDns,
            "Flush the DNS cache?", "This clears cached DNS lookups. It is safe and does not disconnect you."),
            () => !IsBusy);
        RenewDhcpCommand = new RelayCommand(() => RunRepairAsync(ElevatedTool.RenewDhcp,
            "Renew the DHCP lease?", "This asks the router for a fresh IP address and may briefly interrupt the connection."),
            () => !IsBusy);
        ResetWinsockCommand = new RelayCommand(() => RunRepairAsync(ElevatedTool.ResetWinsock,
            "Reset Winsock?", "This resets the Windows networking catalog. Restart Windows afterwards."),
            () => !IsBusy);
        ResetTcpCommand = new RelayCommand(() => RunRepairAsync(ElevatedTool.ResetTcp,
            "Reset TCP/IP?", "This resets the TCP/IP stack. Restart Windows afterwards."),
            () => !IsBusy);
        OpenNetworkSettingsCommand = new RelayCommand(OpenNetworkSettings);
    }

    public ObservableCollection<NetworkAdapter> Adapters { get; } = [];

    public RelayCommand RefreshCommand { get; }
    public RelayCommand FlushDnsCommand { get; }
    public RelayCommand RenewDhcpCommand { get; }
    public RelayCommand ResetWinsockCommand { get; }
    public RelayCommand ResetTcpCommand { get; }
    public RelayCommand OpenNetworkSettingsCommand { get; }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!Set(ref _isBusy, value)) return;
            OnPropertyChanged(nameof(RefreshText));
            OnPropertyChanged(nameof(CanRun));
            RefreshCommand.RaiseCanExecuteChanged();
            FlushDnsCommand.RaiseCanExecuteChanged();
            RenewDhcpCommand.RaiseCanExecuteChanged();
            ResetWinsockCommand.RaiseCanExecuteChanged();
            ResetTcpCommand.RaiseCanExecuteChanged();
        }
    }

    public bool CanRun => !IsBusy;

    public bool IsLoaded
    {
        get => _isLoaded;
        private set => Set(ref _isLoaded, value);
    }

    public bool IsError
    {
        get => _isError;
        private set => Set(ref _isError, value);
    }

    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public string LogText
    {
        get => _logText;
        private set => Set(ref _logText, value);
    }

    public string ResultMessage
    {
        get => _resultMessage;
        private set => Set(ref _resultMessage, value);
    }

    public DateTime? LastUpdated
    {
        get => _lastUpdated;
        private set
        {
            if (!Set(ref _lastUpdated, value)) return;
            OnPropertyChanged(nameof(LastUpdatedText));
        }
    }

    public string RefreshText => IsBusy ? "Working…" : "Refresh";
    public string LastUpdatedText => LastUpdated is null ? "Not checked yet" : $"Updated {Fmt.Ago(LastUpdated)}";
    public string GatewayText => string.IsNullOrWhiteSpace(_gateway) ? "No default gateway" : _gateway;
    private string _gateway = string.Empty;
    private string _networkName = string.Empty;
    private string _networkType = string.Empty;

    public string NetworkName
    {
        get => _networkName;
        private set
        {
            if (!Set(ref _networkName, value)) return;
            OnPropertyChanged(nameof(NetworkTitle));
        }
    }

    public string NetworkType
    {
        get => _networkType;
        private set => Set(ref _networkType, value);
    }

    public string NetworkTitle => string.IsNullOrWhiteSpace(NetworkName) ? "Network" : NetworkName;

    public int UpCount => Adapters.Count(a => a.IsUp);

    public Task EnsureLoadedAsync()
    {
        if (IsLoaded || IsBusy) return Task.CompletedTask;
        return RefreshAsync();
    }

    public void RefreshIfStale(TimeSpan maxAge)
    {
        if (IsBusy) return;
        if (IsLoaded && LastUpdated is { } last && DateTime.Now - last < maxAge) return;
        _ = RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        if (IsBusy) return;

        IsBusy = true;
        IsError = false;
        Status = "Reading network adapters, addresses and DNS…";
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        try
        {
            var snapshot = await _service.GetSnapshotAsync(ct);
            Adapters.Clear();
            foreach (var adapter in snapshot.Adapters) Adapters.Add(adapter);
            _gateway = snapshot.Gateway;
            NetworkName = snapshot.NetworkName;
            NetworkType = snapshot.NetworkType;
            OnPropertyChanged(nameof(GatewayText));
            OnPropertyChanged(nameof(UpCount));
            IsLoaded = true;
            IsError = snapshot.Error is not null;
            LastUpdated = DateTime.Now;
            Status = snapshot.Error ?? $"{Adapters.Count} adapter{(Adapters.Count == 1 ? "" : "s")} found.";
        }
        catch (OperationCanceledException)
        {
            Status = "Network check cancelled.";
        }
        catch (Exception ex)
        {
            IsError = true;
            IsLoaded = true;
            Status = ex.Message;
            AppLog.Error("Could not read network status", ex);
        }
        finally
        {
            IsBusy = false;
            _cts?.Dispose();
            _cts = null;
        }
    }

    private async Task RunRepairAsync(ElevatedTool tool, string title, string detail)
    {
        if (IsBusy) return;

        var answer = MessageBox.Show($"{detail}\n\nThis needs administrator approval. Continue?",
            title, MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes) return;

        IsBusy = true;
        IsError = false;
        ResultMessage = "Running…";
        LogText = string.Empty;
        Status = $"Running {tool}…";

        try
        {
            var progress = new Progress<string>(text => LogText = text);
            var result = await _tools.RunAsync(tool, null, progress);
            IsError = !result.Success;
            ResultMessage = result.Message;
            Status = result.Message;
            if (!string.IsNullOrEmpty(result.Log)) LogText = result.Log;
            LastUpdated = DateTime.Now;
        }
        catch (Exception ex)
        {
            IsError = true;
            ResultMessage = ex.Message;
            Status = ex.Message;
            AppLog.Error($"Network repair {tool} failed", ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static void OpenNetworkSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:network") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not open network settings: {ex.Message}");
        }
    }

    public void Dispose()
    {
        try { _cts?.Cancel(); } catch (ObjectDisposedException) { /* already finished */ }
        GC.SuppressFinalize(this);
    }
}
