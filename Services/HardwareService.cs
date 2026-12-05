using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using TweakPal.Infrastructure;
using TweakPal.Models;

namespace TweakPal.Services;

/// <summary>Reads physical disk health (including SMART counters when permitted) and battery details.</summary>
public sealed class HardwareService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<HardwareSnapshot> GetSnapshotAsync(CancellationToken ct = default)
    {
        var json = await QueryJsonDirectAsync(includeSmart: false, ct);
        return await ParseSnapshotAsync(json);
    }

    /// <summary>Reads SMART counters. Elevates when required; this is deliberately separate from the fast basic query.</summary>
    public async Task<HardwareSnapshot> GetSmartSnapshotAsync(CancellationToken ct = default)
    {
        if (ElevationService.IsElevated)
        {
            var directJson = await QueryJsonDirectAsync(includeSmart: true, ct);
            return await ParseSnapshotAsync(directJson);
        }

        var exePath = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exePath)) return Fallback("Could not locate the TweakPal executable.");

        var folder = Path.Combine(Path.GetTempPath(), "TweakPal");
        Directory.CreateDirectory(folder);
        var outputPath = Path.Combine(folder, $"hardware-{Guid.NewGuid():N}.json");

        var psi = new ProcessStartInfo(exePath)
        {
            UseShellExecute = true,
            Verb = "runas",
            Arguments = $"--hardware-json --smart \"{outputPath}\"",
            WorkingDirectory = AppContext.BaseDirectory
        };

        Process? process;
        try
        {
            process = Process.Start(psi);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return Fallback("Administrator permission was denied.");
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not start the hardware helper: {ex.Message}");
            return Fallback(ex.Message);
        }

        if (process is null) return Fallback("The hardware helper could not be started.");

        try
        {
            using (process)
            {
                try
                {
                    await process.WaitForExitAsync(ct).WaitAsync(TimeSpan.FromMinutes(3), ct);
                }
                catch (TimeoutException)
                {
                    TryKill(process);
                    return Fallback("The hardware query timed out.");
                }
                catch (OperationCanceledException)
                {
                    TryKill(process);
                    throw;
                }
            }

            if (!File.Exists(outputPath))
                return Fallback("The hardware helper did not return a result.");

            var json = await File.ReadAllTextAsync(outputPath, ct);
            return await ParseSnapshotAsync(json);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not read the hardware result: {ex.Message}");
            return Fallback(ex.Message);
        }
        finally
        {
            try { if (File.Exists(outputPath)) File.Delete(outputPath); } catch { /* ignore */ }
        }
    }

    public async Task<(bool Success, string Message)> CreateBatteryReportAsync(CancellationToken ct = default)
    {
        var folder = Path.Combine(Path.GetTempPath(), "TweakPal");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "battery-report.html");

        var psi = new ProcessStartInfo("powercfg.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        psi.ArgumentList.Add("/batteryreport");
        psi.ArgumentList.Add("/output");
        psi.ArgumentList.Add(path);

        try
        {
            using var process = Process.Start(psi);
            if (process is null) return (false, "powercfg could not be started.");

            var stdout = process.StandardOutput.ReadToEndAsync(ct);
            var stderr = process.StandardError.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct).WaitAsync(TimeSpan.FromSeconds(60), ct);

            if (!File.Exists(path))
            {
                var detail = PowerShellRunner.CleanError(await stderr, await stdout);
                return (false, detail.Length > 0 ? detail : "Windows could not create a battery report.");
            }

            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            return (true, "Battery report opened in your browser.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not create the battery report: {ex.Message}");
            return (false, ex.Message);
        }
    }

    // ---------------------------------------------------------------- query

    public static async Task<string> QueryJsonDirectAsync(bool includeSmart = false,
        CancellationToken ct = default)
    {
        var script = """
            $includeSmart = __INCLUDE_SMART__
            $disks = @()
            try {
                $disks = @(Get-PhysicalDisk -ErrorAction Stop | ForEach-Object {
                    $disk = $_
                    $letters = @()
                    try {
                        $letters = @(Get-Partition -DiskNumber ([uint32]$disk.DeviceId) -ErrorAction SilentlyContinue |
                                     Where-Object { $_.DriveLetter } |
                                     ForEach-Object { "{0}:" -f $_.DriveLetter })
                    } catch { }
                    $driveLetters = $letters -join ", "

                    $counter = $null
                    if ($includeSmart) {
                        try { $counter = $disk | Get-StorageReliabilityCounter -ErrorAction SilentlyContinue } catch { }
                    }
                    $temp = $null
                    $wear = $null
                    $hours = $null
                    $readErrors = $null
                    $writeErrors = $null
                    if ($null -ne $counter) {
                        $temp = $counter.Temperature
                        $wear = $counter.Wear
                        $hours = $counter.PowerOnHours
                        $readErrors = $counter.ReadErrorsTotal
                        $writeErrors = $counter.WriteErrorsTotal
                    }
                    [pscustomobject]@{
                        Name        = [string]$disk.FriendlyName
                        Media       = [string]$disk.MediaType
                        Bus         = [string]$disk.BusType
                        Health      = [string]$disk.HealthStatus
                        Status      = [string]$disk.OperationalStatus
                        Serial      = [string]$disk.SerialNumber
                        Size        = [long]$disk.Size
                        Letters     = $driveLetters
                        Temp        = $temp
                        Wear        = $wear
                        Hours       = $hours
                        ReadErrors  = $readErrors
                        WriteErrors = $writeErrors
                    }
                })
            } catch { $disks = @() }

            if ($disks.Count -eq 0) {
                $disks = @(Get-CimInstance Win32_DiskDrive -ErrorAction SilentlyContinue | ForEach-Object {
                    [pscustomobject]@{
                        Name        = [string]$_.Model
                        Media       = [string]$_.MediaType
                        Bus         = [string]$_.InterfaceType
                        Health      = [string]$_.Status
                        Status      = [string]$_.Status
                        Serial      = [string]$_.SerialNumber
                        Size        = [long]$_.Size
                        Letters     = ""
                        Temp        = $null
                        Wear        = $null
                        Hours       = $null
                        ReadErrors  = $null
                        WriteErrors = $null
                    }
                })
            }

            $volumes = @(Get-Volume -ErrorAction SilentlyContinue | Where-Object { $_.DriveLetter } | ForEach-Object {
                [pscustomobject]@{
                    Letter     = [string]$_.DriveLetter
                    Label      = [string]$_.FileSystemLabel
                    FileSystem = [string]$_.FileSystem
                    Health     = [string]$_.HealthStatus
                    Status     = [string]$_.OperationalStatus
                    Total      = [long]$_.Size
                    Free       = [long]$_.SizeRemaining
                }
            })

            $battery = [pscustomobject]@{ Present = $false }
            $b = Get-CimInstance Win32_Battery -ErrorAction SilentlyContinue | Select-Object -First 1
            if ($null -ne $b) {
                $static = Get-CimInstance -Namespace root\wmi -ClassName BatteryStaticData -ErrorAction SilentlyContinue |
                          Select-Object -First 1
                $full = Get-CimInstance -Namespace root\wmi -ClassName BatteryFullChargedCapacity -ErrorAction SilentlyContinue |
                        Select-Object -First 1
                $cycles = Get-CimInstance -Namespace root\wmi -ClassName BatteryCycleCount -ErrorAction SilentlyContinue |
                          Select-Object -First 1

                $battery = [pscustomobject]@{
                    Present = $true
                    Name    = [string]$b.Name
                    Charge  = $b.EstimatedChargeRemaining
                    Status  = $b.BatteryStatus
                    Design  = $static.DesignedCapacity
                    Full    = $full.FullChargedCapacity
                    Cycles  = $cycles.CycleCount
                }
            }

            [pscustomobject]@{
                Disks   = $disks
                Volumes = $volumes
                Battery = $battery
            } | ConvertTo-Json -Depth 5 -Compress
            """.Replace("__INCLUDE_SMART__", includeSmart ? "$true" : "$false", StringComparison.Ordinal);

        var result = await PowerShellRunner.RunAsync(script, includeSmart ? 90_000 : 20_000, ct);
        if (result.Code == 0 && !string.IsNullOrWhiteSpace(result.Output)) return result.Output;

        AppLog.Warn($"Hardware query failed: {PowerShellRunner.CleanError(result.Error, result.Output)}");
        return string.Empty;
    }

    private static async Task<HardwareSnapshot> ParseSnapshotAsync(string json)
    {
        // Reuse the public path by writing through the same parser logic.
        if (string.IsNullOrWhiteSpace(json)) return Fallback("The hardware query returned no data.");

        try
        {
            var payload = JsonSerializer.Deserialize<HardwarePayload>(json, JsonOptions);
            if (payload is null) return Fallback("The hardware query could not be read.");

            var disks = (payload.Disks ?? []).Select(d => new PhysicalDiskRow
            {
                Name = d.Name?.Trim() is { Length: > 0 } name ? name : "Physical disk",
                MediaType = d.Media?.Trim() ?? string.Empty,
                BusType = d.Bus?.Trim() ?? string.Empty,
                HealthStatus = d.Health?.Trim() is { Length: > 0 } health ? health : "Unknown",
                OperationalStatus = d.Status?.Trim() ?? string.Empty,
                SerialNumber = d.Serial?.Trim() ?? string.Empty,
                DriveLetters = d.Letters?.Trim() ?? string.Empty,
                SizeBytes = d.Size,
                TemperatureC = d.Temp is > 0 ? d.Temp : null,
                WearPercent = d.Wear is >= 0 ? d.Wear : null,
                PowerOnHours = d.Hours is >= 0 ? d.Hours : null,
                ReadErrors = d.ReadErrors,
                WriteErrors = d.WriteErrors
            }).OrderByDescending(d => d.SizeBytes).ToList();

            var volumes = (payload.Volumes ?? []).Select(v => new VolumeRow
            {
                DriveLetter = v.Letter?.Trim() ?? string.Empty,
                Label = v.Label?.Trim() ?? string.Empty,
                FileSystem = v.FileSystem?.Trim() ?? string.Empty,
                HealthStatus = v.Health?.Trim() ?? string.Empty,
                OperationalStatus = v.Status?.Trim() ?? string.Empty,
                TotalBytes = v.Total,
                FreeBytes = v.Free
            }).Where(v => v.DriveLetter.Length > 0 && v.TotalBytes > 0)
              .OrderBy(v => v.DriveLetter, StringComparer.OrdinalIgnoreCase).ToList();

            if (volumes.Count == 0) volumes = ReadVolumes();

            var battery = payload.Battery is null
                ? new BatteryRow { Present = false }
                : new BatteryRow
                {
                    Present = payload.Battery.Present,
                    Name = payload.Battery.Name?.Trim() ?? string.Empty,
                    ChargePercent = payload.Battery.Charge,
                    BatteryStatus = payload.Battery.Status,
                    DesignCapacityMWh = payload.Battery.Design,
                    FullCapacityMWh = payload.Battery.Full,
                    CycleCount = payload.Battery.Cycles
                };

            return new HardwareSnapshot(disks, volumes, battery, null);
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not parse elevated hardware data: {ex.Message}");
            return Fallback("The hardware query could not be read.");
        }
    }

    private static HardwareSnapshot Fallback(string error)
        => new([], ReadVolumes(), new BatteryRow { Present = false }, error);

    private static List<VolumeRow> ReadVolumes()
    {
        var rows = new List<VolumeRow>();
        try
        {
            foreach (var drive in DriveInfo.GetDrives()
                         .Where(d => d.IsReady && d.DriveType is DriveType.Fixed or DriveType.Removable)
                         .OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
            {
                var letter = drive.Name.TrimEnd('\\', ':');
                rows.Add(new VolumeRow
                {
                    DriveLetter = letter,
                    Label = drive.VolumeLabel,
                    FileSystem = drive.DriveFormat,
                    HealthStatus = "Unknown",
                    TotalBytes = drive.TotalSize,
                    FreeBytes = drive.AvailableFreeSpace
                });
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not enumerate volumes: {ex.Message}");
        }

        return rows;
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch
        {
            // Elevated processes may not be killable by the parent.
        }
    }

    private sealed class HardwarePayload
    {
        public List<DiskPayload>? Disks { get; set; }
        public List<VolumePayload>? Volumes { get; set; }
        public BatteryPayload? Battery { get; set; }
    }

    private sealed class DiskPayload
    {
        public string? Name { get; set; }
        public string? Media { get; set; }
        public string? Bus { get; set; }
        public string? Health { get; set; }
        public string? Status { get; set; }
        public string? Serial { get; set; }
        public long Size { get; set; }
        public string? Letters { get; set; }
        public int? Temp { get; set; }
        public int? Wear { get; set; }
        public int? Hours { get; set; }
        public long? ReadErrors { get; set; }
        public long? WriteErrors { get; set; }
    }

    private sealed class VolumePayload
    {
        public string? Letter { get; set; }
        public string? Label { get; set; }
        public string? FileSystem { get; set; }
        public string? Health { get; set; }
        public string? Status { get; set; }
        public long Total { get; set; }
        public long Free { get; set; }
    }

    private sealed class BatteryPayload
    {
        public bool Present { get; set; }
        public string? Name { get; set; }
        public int? Charge { get; set; }
        public int? Status { get; set; }
        public int? Design { get; set; }
        public int? Full { get; set; }
        public int? Cycles { get; set; }
    }
}

/// <summary>Writes the hardware query result for an elevated TweakPal helper process.</summary>
public static class HardwareRunner
{
    public const string Command = "--hardware-json";

    public static async Task<int> RunAsync(string[] args)
    {
        int index = Array.FindIndex(args, a => a.Equals(Command, StringComparison.OrdinalIgnoreCase));
        if (index < 0 || args.Length <= index + 1) return 2;

        try
        {
            bool smart = args.Any(a => a.Equals("--smart", StringComparison.OrdinalIgnoreCase));
            var json = await HardwareService.QueryJsonDirectAsync(smart);
            if (string.IsNullOrWhiteSpace(json)) return 1;

            var outputPath = args[^1];
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath) ?? ".");
            await File.WriteAllTextAsync(outputPath, json);
            return 0;
        }
        catch (Exception ex)
        {
            AppLog.Error("Hardware helper failed", ex);
            return 1;
        }
    }
}
