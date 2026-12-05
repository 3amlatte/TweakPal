using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using Microsoft.Win32;
using TweakPal.Infrastructure;
using TweakPal.Models;
using TweakPal.Services;

namespace TweakPal.ViewModels;

public enum StorageMode
{
    Folders,
    LargeFiles,
    Duplicates
}

public enum StorageSection
{
    Analyze,
    Disks,
    Repair
}

public sealed class StorageViewModel : ObservableObject, IDisposable
{
    private readonly StorageService _service = new();
    private CancellationTokenSource? _cts;
    private StorageMode _mode = StorageMode.Folders;
    private StorageSection _section = StorageSection.Analyze;
    private string _rootPath;
    private bool _isBusy;
    private double _progress;
    private string _status = "Choose a drive or folder, then run an analysis.";
    private string _summary = string.Empty;
    private bool _isError;
    private bool _hasResults;

    public StorageViewModel()
    {
        _rootPath = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";

        foreach (var drive in DriveInfo.GetDrives()
                     .Where(d => d.DriveType == DriveType.Fixed && d.IsReady)
                     .OrderBy(d => d.Name))
        {
            Roots.Add(drive.RootDirectory.FullName);
        }

        if (!Roots.Contains(_rootPath)) Roots.Add(_rootPath);

        AnalyzeCommand = new RelayCommand(AnalyzeAsync, () => !IsBusy);
        CancelCommand = new RelayCommand(Cancel, () => IsBusy);
        BrowseCommand = new RelayCommand(Browse);
        OpenFolderCommand = new RelayCommand(OpenFolder);
        OpenFileCommand = new RelayCommand(OpenFile);
        DeleteFileCommand = new RelayCommand(DeleteFile);
        DeleteDuplicateGroupCommand = new RelayCommand(DeleteDuplicateGroup);
        SelectRootCommand = new RelayCommand(SelectRoot);
    }

    public ObservableCollection<string> Roots { get; } = [];
    public ObservableCollection<StorageFolderRow> Folders { get; } = [];
    public ObservableCollection<StorageFileRow> LargeFiles { get; } = [];
    public ObservableCollection<DuplicateGroup> Duplicates { get; } = [];

    /// <summary>Disk health and battery view hosted by the Storage page.</summary>
    public HardwareViewModel? Hardware { get; set; }

    public bool IsAnalyzeMode
    {
        get => _section == StorageSection.Analyze;
        set { if (value) SetSection(StorageSection.Analyze); }
    }

    public bool IsDisksMode
    {
        get => _section == StorageSection.Disks;
        set { if (value) SetSection(StorageSection.Disks); }
    }

    public bool IsRepairMode
    {
        get => _section == StorageSection.Repair;
        set { if (value) SetSection(StorageSection.Repair); }
    }

    public bool ShowAnalyze => _section == StorageSection.Analyze;
    public bool ShowDisks => _section == StorageSection.Disks;
    public bool ShowRepair => _section == StorageSection.Repair;

    public void SetSection(StorageSection section)
    {
        if (_section == section) return;
        _section = section;
        OnPropertyChanged(nameof(IsAnalyzeMode));
        OnPropertyChanged(nameof(IsDisksMode));
        OnPropertyChanged(nameof(IsRepairMode));
        OnPropertyChanged(nameof(ShowAnalyze));
        OnPropertyChanged(nameof(ShowDisks));
        OnPropertyChanged(nameof(ShowRepair));

        if (section == StorageSection.Repair)
            Hardware?.RefreshRepairStatus();
        else if (section != StorageSection.Analyze)
            Hardware?.RefreshIfStale(TimeSpan.FromSeconds(30));
    }

    public RelayCommand AnalyzeCommand { get; }
    public RelayCommand CancelCommand { get; }
    public RelayCommand BrowseCommand { get; }
    public RelayCommand OpenFolderCommand { get; }
    public RelayCommand OpenFileCommand { get; }
    public RelayCommand DeleteFileCommand { get; }
    public RelayCommand DeleteDuplicateGroupCommand { get; }
    public RelayCommand SelectRootCommand { get; }

    public string RootPath
    {
        get => _rootPath;
        set => Set(ref _rootPath, value);
    }

    public bool IsModeFolders
    {
        get => _mode == StorageMode.Folders;
        set { if (value) SetMode(StorageMode.Folders); }
    }

    public bool IsModeLargeFiles
    {
        get => _mode == StorageMode.LargeFiles;
        set { if (value) SetMode(StorageMode.LargeFiles); }
    }

    public bool IsModeDuplicates
    {
        get => _mode == StorageMode.Duplicates;
        set { if (value) SetMode(StorageMode.Duplicates); }
    }

    public bool ShowFolders => _mode == StorageMode.Folders;
    public bool ShowLargeFiles => _mode == StorageMode.LargeFiles;
    public bool ShowDuplicates => _mode == StorageMode.Duplicates;

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!Set(ref _isBusy, value)) return;
            OnPropertyChanged(nameof(AnalyzeText));
            OnPropertyChanged(nameof(ShowEmptyState));
            AnalyzeCommand.RaiseCanExecuteChanged();
            CancelCommand.RaiseCanExecuteChanged();
        }
    }

    public double Progress
    {
        get => _progress;
        private set => Set(ref _progress, value);
    }

    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public string Summary
    {
        get => _summary;
        private set => Set(ref _summary, value);
    }

    public bool IsError
    {
        get => _isError;
        private set => Set(ref _isError, value);
    }

    public bool HasResults
    {
        get => _hasResults;
        private set
        {
            if (!Set(ref _hasResults, value)) return;
            OnPropertyChanged(nameof(ShowEmptyState));
        }
    }

    public bool ShowEmptyState => !IsBusy && !HasResults;

    /// <summary>Used by the screenshot tool to populate the page.</summary>
    public Task AnalyzeForRenderAsync() => AnalyzeAsync();

    public string AnalyzeText => IsBusy ? "Analyzing…" : "Analyze";

    public string EmptyText => _mode switch
    {
        StorageMode.Folders => "No folders to show. Pick a drive or folder and run an analysis.",
        StorageMode.LargeFiles => "No files larger than 100 MB were found.",
        _ => "No duplicate files of 1 MB or more were found."
    };

    public void SetMode(StorageMode mode)
    {
        _mode = mode;
        OnPropertyChanged(nameof(IsModeFolders));
        OnPropertyChanged(nameof(IsModeLargeFiles));
        OnPropertyChanged(nameof(IsModeDuplicates));
        OnPropertyChanged(nameof(ShowFolders));
        OnPropertyChanged(nameof(ShowLargeFiles));
        OnPropertyChanged(nameof(ShowDuplicates));
        OnPropertyChanged(nameof(EmptyText));
        HasResults = mode switch
        {
            StorageMode.Folders => Folders.Count > 0,
            StorageMode.LargeFiles => LargeFiles.Count > 0,
            _ => Duplicates.Count > 0
        };
    }

    private async Task AnalyzeAsync()
    {
        if (IsBusy) return;

        if (!Directory.Exists(RootPath))
        {
            IsError = true;
            Status = "That folder does not exist.";
            return;
        }

        IsBusy = true;
        IsError = false;
        HasResults = false;
        Progress = 0;
        Summary = string.Empty;
        Folders.Clear();
        LargeFiles.Clear();
        Duplicates.Clear();

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        try
        {
            var progress = new Progress<StorageProgress>(update =>
            {
                Progress = update.Percent;
                Status = update.Message;
            });

            switch (_mode)
            {
                case StorageMode.Folders:
                {
                    var result = await _service.AnalyzeFoldersAsync(RootPath, progress, ct);
                    foreach (var folder in result.Folders) Folders.Add(folder);
                    Summary = $"{Fmt.Bytes(result.TotalBytes)} across {result.Folders.Count} folders";
                    Status = $"Scan complete in {result.Duration.TotalSeconds:0.0}s";
                    break;
                }

                case StorageMode.LargeFiles:
                {
                    var files = await _service.FindLargeFilesAsync(RootPath, 100L * 1024 * 1024, 100, progress, ct);
                    foreach (var file in files) LargeFiles.Add(file);
                    Summary = $"{files.Count} files over 100 MB";
                    Status = "Scan complete";
                    break;
                }

                default:
                {
                    var groups = await _service.FindDuplicatesAsync(RootPath, 1L * 1024 * 1024, 50, progress, ct);
                    foreach (var group in groups) Duplicates.Add(group);
                    Summary = $"{groups.Count} duplicate groups · {Fmt.Bytes(groups.Sum(g => g.WastedBytes))} recoverable";
                    Status = "Scan complete";
                    break;
                }
            }

            HasResults = _mode switch
            {
                StorageMode.Folders => Folders.Count > 0,
                StorageMode.LargeFiles => LargeFiles.Count > 0,
                _ => Duplicates.Count > 0
            };

            Progress = 100;
        }
        catch (OperationCanceledException)
        {
            Status = "Analysis cancelled";
        }
        catch (Exception ex)
        {
            IsError = true;
            Status = ex.Message;
            AppLog.Error("Storage analysis failed", ex);
        }
        finally
        {
            IsBusy = false;
            _cts?.Dispose();
            _cts = null;
        }
    }

    private void Cancel()
    {
        _cts?.Cancel();
        Status = "Cancelling…";
    }

    private void SelectRoot(object? parameter)
    {
        if (parameter is string root && Directory.Exists(root)) RootPath = root;
    }

    private void Browse()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Choose a folder to analyze",
            InitialDirectory = Directory.Exists(RootPath) ? RootPath : null
        };

        if (dialog.ShowDialog() == true) RootPath = dialog.FolderName;
    }

    private void OpenFolder(object? parameter)
    {
        var path = parameter switch
        {
            StorageFolderRow folder => folder.FullPath,
            string value => value,
            _ => null
        };

        if (string.IsNullOrWhiteSpace(path)) return;

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not open {path}: {ex.Message}");
        }
    }

    private void OpenFile(object? parameter)
    {
        if (parameter is not StorageFileRow file) return;

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file.FullPath}\"")
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not open {file.FullPath}: {ex.Message}");
        }
    }

    private void DeleteFile(object? parameter)
    {
        if (parameter is not StorageFileRow file) return;

        var answer = MessageBox.Show(
            $"Move this file to the Recycle Bin?\n\n{file.FullPath}\n\n{file.SizeText}",
            "Delete file", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes) return;

        var result = FileOperationsService.RecycleFile(file.FullPath);
        Status = result.Message;
        IsError = !result.Success;
        if (!result.Success) return;

        LargeFiles.Remove(file);
        foreach (var group in Duplicates.ToList())
        {
            group.Files.Remove(file);
            if (group.Files.Count < 2) Duplicates.Remove(group);
        }

        if (_mode == StorageMode.LargeFiles) Summary = $"{LargeFiles.Count} files over 100 MB";
        if (_mode == StorageMode.Duplicates)
            Summary = $"{Duplicates.Count} duplicate groups · {Fmt.Bytes(Duplicates.Sum(g => g.WastedBytes))} recoverable";

        RefreshResultState();
    }

    private void DeleteDuplicateGroup(object? parameter)
    {
        if (parameter is not DuplicateGroup group || group.Files.Count < 2) return;

        var keep = group.Files.OrderByDescending(f => f.Modified ?? DateTime.MinValue).First();
        var duplicates = group.Files.Where(f => !ReferenceEquals(f, keep)).ToList();

        var answer = MessageBox.Show(
            $"Keep the newest copy and move {duplicates.Count} other " +
            $"{(duplicates.Count == 1 ? "copy" : "copies")} to the Recycle Bin?\n\n" +
            $"Keep: {keep.FullPath}\n\nThis can be undone from the Recycle Bin.",
            "Remove duplicate copies", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes) return;

        var removed = 0;
        foreach (var file in duplicates)
        {
            if (FileOperationsService.RecycleFile(file.FullPath).Success) removed++;
        }

        if (removed == 0)
        {
            IsError = true;
            Status = "No copies could be moved to the Recycle Bin.";
            return;
        }

        Duplicates.Remove(group);
        Summary = $"{Duplicates.Count} duplicate groups · {Fmt.Bytes(Duplicates.Sum(g => g.WastedBytes))} recoverable";
        Status = $"Kept {keep.Name} and moved {removed} " +
                 $"{(removed == 1 ? "copy" : "copies")} to the Recycle Bin.";
        RefreshResultState();
    }

    private void RefreshResultState()
    {
        HasResults = _mode switch
        {
            StorageMode.Folders => Folders.Count > 0,
            StorageMode.LargeFiles => LargeFiles.Count > 0,
            _ => Duplicates.Count > 0
        };
    }

    public void Dispose()
    {
        try { _cts?.Cancel(); } catch (ObjectDisposedException) { /* already finished */ }
        GC.SuppressFinalize(this);
    }
}
