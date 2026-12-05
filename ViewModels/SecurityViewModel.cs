using System.Collections.ObjectModel;
using System.Diagnostics;
using TweakPal.Infrastructure;
using TweakPal.Models;
using TweakPal.Services;

namespace TweakPal.ViewModels;

public sealed class SecurityViewModel : ObservableObject, IDisposable
{
    private readonly SecurityService _service = new();
    private CancellationTokenSource? _cts;
    private bool _isBusy;
    private bool _isLoaded;
    private bool _isError;
    private string _status = "Reading Windows security status…";
    private DateTime? _lastUpdated;
    private string _latestHotfix = "Not available";
    private string _updateService = "Not available";

    public SecurityViewModel()
    {
        RefreshCommand = new RelayCommand(RefreshAsync, () => !IsBusy);
        OpenSecurityCommand = new RelayCommand(() => OpenSettings("windowsdefender://"));
        OpenUpdateCommand = new RelayCommand(() => OpenSettings("ms-settings:windowsupdate"));
    }

    public ObservableCollection<SecurityItem> Items { get; } = [];
    public RelayCommand RefreshCommand { get; }
    public RelayCommand OpenSecurityCommand { get; }
    public RelayCommand OpenUpdateCommand { get; }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!Set(ref _isBusy, value)) return;
            OnPropertyChanged(nameof(RefreshText));
            RefreshCommand.RaiseCanExecuteChanged();
        }
    }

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

    public DateTime? LastUpdated
    {
        get => _lastUpdated;
        private set
        {
            if (!Set(ref _lastUpdated, value)) return;
            OnPropertyChanged(nameof(LastUpdatedText));
        }
    }

    public string LastUpdatedText => LastUpdated is null ? "Not checked yet" : $"Updated {Fmt.Ago(LastUpdated)}";
    public string RefreshText => IsBusy ? "Checking…" : "Refresh";

    public string LatestHotfix
    {
        get => _latestHotfix;
        private set => Set(ref _latestHotfix, value);
    }

    public string UpdateService
    {
        get => _updateService;
        private set => Set(ref _updateService, value);
    }

    public int ProtectedCount => Items.Count(i => i.Severity == SecuritySeverity.Good);
    public int WarningCount => Items.Count(i => i.Severity == SecuritySeverity.Warning);
    public int AtRiskCount => Items.Count(i => i.Severity == SecuritySeverity.Danger);
    public int IssueCount => WarningCount + AtRiskCount;
    public bool HasIssues => IssueCount > 0;
    public bool ShowNoIssues => IsLoaded && !IsBusy && !IsError && IssueCount == 0;
    public bool ShowIssueSummary => IsLoaded && IssueCount > 0;
    public bool ShowError => IsError;

    public string SummaryTitle => !IsLoaded
        ? "Checking security…"
        : IsError
            ? "Could not read security status"
            : AtRiskCount > 0
                ? $"{AtRiskCount} security risk{(AtRiskCount == 1 ? "" : "s")} found"
                : WarningCount > 0
                    ? $"{WarningCount} item{(WarningCount == 1 ? "" : "s")} " +
                      $"{(WarningCount == 1 ? "needs" : "need")} attention"
                    : "Windows security looks good";

    public string SummaryDetail => !IsLoaded
        ? "Checking Defender, firewall, encryption and updates."
        : IsError
            ? Status
            : $"Defender, firewall, encryption and updates · {ProtectedCount} checks passed.";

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
        Status = "Reading Defender, firewall, encryption and update status…";
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        try
        {
            var snapshot = await _service.GetSnapshotAsync(ct);
            Items.Clear();
            foreach (var item in snapshot.Items) Items.Add(item);

            LatestHotfix = snapshot.LatestHotfix;
            UpdateService = snapshot.UpdateService;
            IsLoaded = true;
            IsError = snapshot.Error is not null;
            LastUpdated = DateTime.Now;
            Status = snapshot.Error ?? "Security status refreshed.";
            NotifySummary();
        }
        catch (OperationCanceledException)
        {
            Status = "Security check cancelled.";
        }
        catch (Exception ex)
        {
            IsError = true;
            IsLoaded = true;
            Status = ex.Message;
            AppLog.Error("Could not read security status", ex);
        }
        finally
        {
            IsBusy = false;
            _cts?.Dispose();
            _cts = null;
            NotifySummary();
        }
    }

    private void NotifySummary()
    {
        OnPropertyChanged(nameof(ProtectedCount));
        OnPropertyChanged(nameof(WarningCount));
        OnPropertyChanged(nameof(AtRiskCount));
        OnPropertyChanged(nameof(IssueCount));
        OnPropertyChanged(nameof(HasIssues));
        OnPropertyChanged(nameof(ShowNoIssues));
        OnPropertyChanged(nameof(ShowIssueSummary));
        OnPropertyChanged(nameof(ShowError));
        OnPropertyChanged(nameof(SummaryTitle));
        OnPropertyChanged(nameof(SummaryDetail));
    }

    private static void OpenSettings(string uri)
    {
        try
        {
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not open {uri}: {ex.Message}");
        }
    }

    public void Dispose()
    {
        try { _cts?.Cancel(); } catch (ObjectDisposedException) { /* already finished */ }
        GC.SuppressFinalize(this);
    }
}
