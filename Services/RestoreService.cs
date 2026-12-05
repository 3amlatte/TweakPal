using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using TweakPal.Infrastructure;
using TweakPal.Interop;
using TweakPal.Models;

namespace TweakPal.Services;

/// <summary>Lists, creates, deletes and applies Windows System Restore points.</summary>
public sealed class RestoreService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public bool IsElevated => ElevationService.IsElevated;

    public async Task<RestoreSnapshot> QueryAsync(bool allowElevation, CancellationToken ct = default)
    {
        if (IsElevated || !allowElevation)
            return await QueryDirectAsync(ct);

        var result = await RunElevatedAsync(["--restore-list"], ct);
        return result.Snapshot ?? RestoreSnapshot.Empty(result.Message, true);
    }

    public async Task<RestoreActionResult> CreateAsync(string description, CancellationToken ct = default)
    {
        description = string.IsNullOrWhiteSpace(description)
            ? "TweakPal manual restore point"
            : description.Trim();

        if (!IsElevated)
            return Unpack(await RunElevatedAsync(["--restore-create", ToBase64(description)], ct));

        bool created = await Task.Run(() => NativeMethods.TryCreateRestorePoint(description), ct);
        var snapshot = await QueryDirectAsync(ct);

        return new RestoreActionResult(
            created,
            created
                ? "Restore point created."
                : "Windows did not create the restore point. System Protection may be disabled, or Windows may limit " +
                  "restore points to one per 24 hours.",
            snapshot);
    }

    public async Task<RestoreActionResult> DeleteAsync(int sequenceNumber, CancellationToken ct = default)
    {
        if (!IsElevated)
            return Unpack(await RunElevatedAsync(["--restore-delete", sequenceNumber.ToString(CultureInfo.InvariantCulture)], ct));

        var (deleted, error) = await Task.Run(() =>
        {
            bool ok = NativeMethods.TryRemoveRestorePoint((uint)sequenceNumber, out var code);
            return (ok, code);
        }, ct);
        var snapshot = await QueryDirectAsync(ct);

        return new RestoreActionResult(
            deleted,
            deleted
                ? $"Restore point #{sequenceNumber} deleted."
                : $"Windows could not delete restore point #{sequenceNumber} (error {error}).",
            snapshot);
    }

    public async Task<RestoreActionResult> EnableAsync(CancellationToken ct = default)
    {
        if (!IsElevated)
            return Unpack(await RunElevatedAsync(["--restore-enable"], ct));

        const string script = """
            $ErrorActionPreference = 'Stop'
            Enable-ComputerRestore -Drive "$env:SystemDrive\"
            """;
        var result = await PowerShellRunner.RunAsync(script, ct: ct);
        var snapshot = await QueryDirectAsync(ct);

        if (result.Code == 0)
            return new RestoreActionResult(true, "System Protection is now enabled for the system drive.", snapshot);

        var error = PowerShellRunner.CleanError(result.Error, result.Output);
        return new RestoreActionResult(false,
            error.Length > 0 ? error : "System Protection could not be enabled.", snapshot);
    }

    /// <summary>Starts a system restore to the selected point. The PC restarts automatically.</summary>
    public async Task<RestoreActionResult> RestoreAsync(int sequenceNumber, CancellationToken ct = default)
    {
        if (!IsElevated)
            return Unpack(await RunElevatedAsync(["--restore-apply", sequenceNumber.ToString(CultureInfo.InvariantCulture)], ct));

        var script = """
            $ErrorActionPreference = 'Stop'
            $sr = Get-WmiObject -Class SystemRestore -Namespace root\default | Select-Object -First 1
            if ($null -eq $sr) { throw 'The System Restore provider is unavailable.' }
            $result = $sr.Restore(__SEQUENCE__)
            if ($result.ReturnValue -ne 0) { throw "System Restore returned $($result.ReturnValue)." }
            """.Replace("__SEQUENCE__", sequenceNumber.ToString(CultureInfo.InvariantCulture),
            StringComparison.Ordinal);

        var result = await PowerShellRunner.RunAsync(script, 120_000, ct);
        if (result.Code == 0)
            return new RestoreActionResult(true,
                "System Restore has started. Windows will restart the PC to finish.", null);

        var error = PowerShellRunner.CleanError(result.Error, result.Output);
        return new RestoreActionResult(false,
            error.Length > 0 ? error : "System Restore could not be started.", null);
    }

    // ---------------------------------------------------------------- direct query

    public async Task<RestoreSnapshot> QueryDirectAsync(CancellationToken ct = default)
    {
        const string script = """
            $ErrorActionPreference = 'Stop'
            $points = @(Get-ComputerRestorePoint -ErrorAction Stop | ForEach-Object {
                $created = $_.CreationTime
                if ($created -is [datetime]) { $created = $created.ToUniversalTime().ToString('o') }
                [pscustomobject]@{
                    SequenceNumber   = [int]$_.SequenceNumber
                    Description      = [string]$_.Description
                    CreationTime     = [string]$created
                    RestorePointType = [int]$_.RestorePointType
                }
            })

            $used = 0
            $max = 0
            try {
                $shadow = @(Get-CimInstance -ClassName Win32_ShadowStorage -ErrorAction SilentlyContinue) |
                          Select-Object -First 1
                if ($null -ne $shadow) {
                    $used = [long]$shadow.UsedSpace
                    $max  = [long]$shadow.MaxSpace
                }
            } catch { }

            [pscustomobject]@{
                Points           = $points
                ShadowUsedBytes  = $used
                ShadowMaxBytes   = $max
            } | ConvertTo-Json -Depth 5 -Compress
            """;

        var result = await PowerShellRunner.RunAsync(script, 60_000, ct);
        if (result.Code != 0)
        {
            var combined = $"{result.Error} {result.Output}";
            bool needsElevation = LooksLikeElevationProblem(combined);
            return RestoreSnapshot.Empty(
                needsElevation
                    ? "Administrator access is required to read System Restore points."
                    : PowerShellRunner.CleanError(result.Error, result.Output),
                needsElevation);
        }

        if (string.IsNullOrWhiteSpace(result.Output))
            return new RestoreSnapshot([], 0, 0, null, false);

        return ParseSnapshot(result.Output);
    }

    public static RestoreSnapshot ParseSnapshot(string json)
    {
        try
        {
            var payload = JsonSerializer.Deserialize<RestoreListPayload>(json, JsonOptions);
            if (payload is null) return RestoreSnapshot.Empty("The System Restore response was empty.", false);

            var points = (payload.Points ?? [])
                .Select(p => new RestorePointRow
                {
                    SequenceNumber = p.SequenceNumber,
                    Description = p.Description ?? string.Empty,
                    CreationTimeUtc = ParseCreationTime(p.CreationTime),
                    RestorePointType = p.RestorePointType
                })
                .OrderByDescending(p => p.SequenceNumber)
                .ToList();

            return new RestoreSnapshot(points, payload.ShadowUsedBytes, payload.ShadowMaxBytes, null, false);
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not parse System Restore data: {ex.Message}");
            return RestoreSnapshot.Empty("The System Restore response could not be read.", false);
        }
    }

    private static bool LooksLikeElevationProblem(string text)
        => text.Contains("Access denied", StringComparison.OrdinalIgnoreCase)
           || text.Contains("Access is denied", StringComparison.OrdinalIgnoreCase)
           || text.Contains("requires elevation", StringComparison.OrdinalIgnoreCase)
           || text.Contains("requires administrator", StringComparison.OrdinalIgnoreCase)
           || text.Contains("privilege", StringComparison.OrdinalIgnoreCase)
           || text.Contains("0x80070005", StringComparison.OrdinalIgnoreCase);

    private static DateTime ParseCreationTime(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return DateTime.UtcNow;

        if (DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind | DateTimeStyles.AssumeUniversal, out var offset))
            return offset.UtcDateTime;

        if (raw.Length >= 14
            && raw[..14].All(char.IsAsciiDigit)
            && DateTime.TryParseExact(raw[..14], "yyyyMMddHHmmss", CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var wmi))
            return wmi;

        if (DateTime.TryParse(raw, CultureInfo.CurrentCulture,
                DateTimeStyles.AssumeLocal, out var local))
            return local.ToUniversalTime();

        return DateTime.UtcNow;
    }

    // ---------------------------------------------------------------- elevated helper

    private static async Task<RestoreHelperResult> RunElevatedAsync(IReadOnlyList<string> arguments,
        CancellationToken ct)
    {
        var exePath = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exePath))
            return new RestoreHelperResult(false, "Could not locate the TweakPal executable.", null);

        var folder = Path.Combine(Path.GetTempPath(), "TweakPal");
        Directory.CreateDirectory(folder);
        var resultPath = Path.Combine(folder, $"restore-{Guid.NewGuid():N}.json");

        var command = string.Join(' ', arguments.Select(QuoteArgument));
        command += " " + QuoteArgument(resultPath);

        var psi = new ProcessStartInfo(exePath)
        {
            UseShellExecute = true,
            Verb = "runas",
            Arguments = command,
            WorkingDirectory = AppContext.BaseDirectory
        };

        Process? process;
        try
        {
            process = Process.Start(psi);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return new RestoreHelperResult(false, "Administrator permission was denied.", null);
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not start the System Restore helper: {ex.Message}");
            return new RestoreHelperResult(false, ex.Message, null);
        }

        if (process is null)
            return new RestoreHelperResult(false, "The System Restore helper could not be started.", null);

        try
        {
            using (process)
            {
                try
                {
                    await process.WaitForExitAsync(ct).WaitAsync(TimeSpan.FromMinutes(10), ct);
                }
                catch (TimeoutException)
                {
                    TryKill(process);
                    return new RestoreHelperResult(false, "The System Restore operation timed out.", null);
                }
                catch (OperationCanceledException)
                {
                    TryKill(process);
                    throw;
                }
            }

            if (!File.Exists(resultPath))
                return new RestoreHelperResult(false,
                    "System Restore did not return a result. Check the application log for details.", null);

            var json = await File.ReadAllTextAsync(resultPath, ct);
            return JsonSerializer.Deserialize<RestoreHelperResult>(json, JsonOptions)
                   ?? new RestoreHelperResult(false, "The System Restore result could not be read.", null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not read the System Restore result: {ex.Message}");
            return new RestoreHelperResult(false, ex.Message, null);
        }
        finally
        {
            try { if (File.Exists(resultPath)) File.Delete(resultPath); } catch { /* ignore */ }
        }
    }

    private static RestoreActionResult Unpack(RestoreHelperResult result)
        => new(result.Success, result.Message, result.Snapshot);

    private static string ToBase64(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text));

    private static string QuoteArgument(string argument)
        => argument.Contains(' ') || argument.Contains('"')
            ? "\"" + argument.Replace("\"", "\\\"") + "\""
            : argument;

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

    private sealed class RestoreListPayload
    {
        public List<RestorePointPayload>? Points { get; set; }
        public long ShadowUsedBytes { get; set; }
        public long ShadowMaxBytes { get; set; }
    }

    private sealed class RestorePointPayload
    {
        public int SequenceNumber { get; set; }
        public string? Description { get; set; }
        public string? CreationTime { get; set; }
        public int RestorePointType { get; set; }
    }
}

/// <summary>Runs the short-lived elevated operations requested by <see cref="RestoreService"/>.</summary>
public static class RestoreRunner
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static bool IsCommand(string[] args)
        => args.Any(a => a is "--restore-list" or "--restore-create" or "--restore-delete"
            or "--restore-apply" or "--restore-enable");

    public static async Task<int> RunAsync(string[] args)
    {
        int index = Array.FindIndex(args, a => a is "--restore-list" or "--restore-create"
            or "--restore-delete" or "--restore-apply" or "--restore-enable");
        if (index < 0 || args.Length <= index + 1) return 2;

        var command = args[index];
        var service = new RestoreService();
        RestoreHelperResult result;

        try
        {
            switch (command)
            {
                case "--restore-list":
                {
                    var snapshot = await service.QueryDirectAsync();
                    result = new RestoreHelperResult(snapshot.Error is null,
                        snapshot.Error ?? $"{snapshot.Points.Count} restore points loaded.", snapshot);
                    break;
                }

                case "--restore-create":
                {
                    if (args.Length <= index + 2) return 2;
                    var description = Encoding.UTF8.GetString(Convert.FromBase64String(args[index + 1]));
                    var action = await service.CreateAsync(description);
                    result = new RestoreHelperResult(action.Success, action.Message, action.Snapshot);
                    break;
                }

                case "--restore-delete":
                {
                    if (args.Length <= index + 2) return 2;
                    int sequence = int.Parse(args[index + 1], CultureInfo.InvariantCulture);
                    var action = await service.DeleteAsync(sequence);
                    result = new RestoreHelperResult(action.Success, action.Message, action.Snapshot);
                    break;
                }

                case "--restore-apply":
                {
                    if (args.Length <= index + 2) return 2;
                    int sequence = int.Parse(args[index + 1], CultureInfo.InvariantCulture);
                    var action = await service.RestoreAsync(sequence);
                    result = new RestoreHelperResult(action.Success, action.Message, action.Snapshot);
                    break;
                }

                case "--restore-enable":
                {
                    var action = await service.EnableAsync();
                    result = new RestoreHelperResult(action.Success, action.Message, action.Snapshot);
                    break;
                }

                default:
                    return 2;
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("System Restore operation failed", ex);
            result = new RestoreHelperResult(false, ex.Message, null);
        }

        var outputPath = args[^1];
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath) ?? ".");
            await File.WriteAllTextAsync(outputPath, JsonSerializer.Serialize(result, JsonOptions));
        }
        catch (Exception ex)
        {
            AppLog.Error("Could not write the System Restore result", ex);
            return 3;
        }

        return result.Success ? 0 : 1;
    }
}
