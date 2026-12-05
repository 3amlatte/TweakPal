using System.Globalization;
using System.Text.Json;
using TweakPal.Infrastructure;
using TweakPal.Models;

namespace TweakPal.Services;

/// <summary>Read-only security and update posture checks.</summary>
public sealed class SecurityService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<SecuritySnapshot> GetSnapshotAsync(CancellationToken ct = default)
    {
        const string script = """
            $isAdmin = ([Security.Principal.WindowsPrincipal] [Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
            $def = $null
            try { $def = Get-MpComputerStatus -ErrorAction Stop } catch { }
            $fw = @()
            try { $fw = @(Get-NetFirewallProfile -ErrorAction Stop) } catch { }
            $bl = $null
            if ($isAdmin) {
                try { $bl = Get-BitLockerVolume -MountPoint $env:SystemDrive -ErrorAction Stop } catch { }
            }
            $tpm = $null
            try { $tpm = Get-Tpm -ErrorAction Stop } catch { }
            $sb = $null
            try { $sb = [bool](Confirm-SecureBootUEFI -ErrorAction Stop) } catch { }
            $hf = $null
            try {
                $hf = Get-CimInstance Win32_QuickFixEngineering -ErrorAction Stop |
                      Sort-Object InstalledOn -Descending | Select-Object -First 1
            } catch { }
            $wu = $null
            try { $wu = Get-Service wuauserv -ErrorAction Stop } catch { }

            [pscustomobject]@{
                IsAdmin = [bool]$isAdmin
                Defender = if ($null -ne $def) { [pscustomobject]@{
                    Enabled       = [bool]$def.AntivirusEnabled
                    RealTime      = [bool]$def.RealTimeProtectionEnabled
                    SignatureAge  = [int]$def.AntivirusSignatureAge
                    Signature     = [string]$def.AntivirusSignatureVersion
                } } else { $null }
                FirewallTotal   = [int]$fw.Count
                FirewallEnabled = [int]@($fw | Where-Object { $_.Enabled }).Count
                FirewallOff     = [string](($fw | Where-Object { -not $_.Enabled } | ForEach-Object { $_.Name }) -join ', ')
                BitLocker = if ($null -ne $bl) { [pscustomobject]@{
                    Status    = [string]$bl.ProtectionStatus
                    Volume    = [string]$bl.VolumeStatus
                    Percent   = [int]$bl.EncryptionPercentage
                } } else { $null }
                Tpm = if ($null -ne $tpm) { [pscustomobject]@{
                    Present = [bool]$tpm.TpmPresent
                    Ready   = [bool]$tpm.TpmReady
                    Enabled = [bool]$tpm.TpmEnabled
                } } else { $null }
                SecureBoot = $sb
                HotfixId = if ($null -ne $hf) { [string]$hf.HotFixID } else { "" }
                HotfixDate = if ($null -ne $hf -and $null -ne $hf.InstalledOn) { $hf.InstalledOn.ToString("yyyy-MM-dd") } else { "" }
                UpdateStatus = if ($null -ne $wu) { [string]$wu.Status } else { "" }
                UpdateStart = if ($null -ne $wu) { [string]$wu.StartType } else { "" }
            } | ConvertTo-Json -Depth 5 -Compress
            """;

        var result = await PowerShellRunner.RunAsync(script, 40_000, ct);
        if (result.Code != 0 || string.IsNullOrWhiteSpace(result.Output))
        {
            var error = PowerShellRunner.CleanError(result.Error, result.Output);
            return new SecuritySnapshot([], "Not available", "Not available",
                error.Length > 0 ? error : "The security query returned no data.");
        }

        try
        {
            var payload = JsonSerializer.Deserialize<Payload>(result.Output, JsonOptions);
            if (payload is null)
                return new SecuritySnapshot([], "Not available", "Not available",
                    "The security query could not be read.");

            return Build(payload);
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not parse security status: {ex.Message}");
            return new SecuritySnapshot([], "Not available", "Not available",
                "The security query could not be read.");
        }
    }

    private static SecuritySnapshot Build(Payload p)
    {
        var items = new List<SecurityItem>();

        // Defender
        if (p.Defender is null)
        {
            items.Add(Item("Microsoft Defender", "Status could not be read. Another antivirus may be managing protection, or the service is disabled.",
                "\uEA18", SecuritySeverity.Unknown));
        }
        else if (!p.Defender.Enabled)
        {
            items.Add(Item("Microsoft Defender", "Antivirus protection is turned off.",
                "\uEA18", SecuritySeverity.Danger));
        }
        else if (!p.Defender.RealTime)
        {
            items.Add(Item("Microsoft Defender", "Real-time protection is turned off.",
                "\uEA18", SecuritySeverity.Danger));
        }
        else if (p.Defender.SignatureAge > 7)
        {
            items.Add(Item("Microsoft Defender", $"Real-time protection is on, but signatures are {p.Defender.SignatureAge} days old.",
                "\uEA18", SecuritySeverity.Warning));
        }
        else
        {
            items.Add(Item("Microsoft Defender", $"Real-time protection is on. Signatures are {p.Defender.SignatureAge} day(s) old.",
                "\uEA18", SecuritySeverity.Good));
        }

        // Firewall
        if (p.FirewallTotal <= 0)
        {
            items.Add(Item("Firewall", "Firewall profiles could not be read.",
                "\uE83D", SecuritySeverity.Unknown));
        }
        else if (p.FirewallEnabled == p.FirewallTotal)
        {
            items.Add(Item("Firewall", $"All {p.FirewallTotal} Windows Firewall profiles are enabled.",
                "\uE83D", SecuritySeverity.Good));
        }
        else
        {
            var off = string.IsNullOrWhiteSpace(p.FirewallOff) ? "some profiles" : p.FirewallOff;
            items.Add(Item("Firewall", $"{p.FirewallTotal - p.FirewallEnabled} of {p.FirewallTotal} profiles are off: {off}.",
                "\uE83D", SecuritySeverity.Danger));
        }

        // BitLocker
        if (p.BitLocker is null)
        {
            items.Add(Item("BitLocker", p.IsAdmin
                    ? "Encryption status is not available on this edition."
                    : "BitLocker status needs administrator access.",
                "\uE72E", SecuritySeverity.Unknown));
        }
        else if (string.Equals(p.BitLocker.Status, "On", StringComparison.OrdinalIgnoreCase))
        {
            items.Add(Item("BitLocker", $"System drive encryption is on ({p.BitLocker.Percent}% encrypted).",
                "\uE72E", SecuritySeverity.Good));
        }
        else
        {
            items.Add(Item("BitLocker", "System drive encryption is off.",
                "\uE72E", SecuritySeverity.Warning));
        }

        // TPM
        if (p.Tpm is null)
        {
            items.Add(Item("TPM", "TPM status is not available.",
                "\uE950", SecuritySeverity.Unknown));
        }
        else if (p.Tpm.Present && p.Tpm.Ready)
        {
            items.Add(Item("TPM", "The trusted platform module is present and ready.",
                "\uE950", SecuritySeverity.Good));
        }
        else
        {
            items.Add(Item("TPM", "The TPM is not present or not ready.",
                "\uE950", SecuritySeverity.Warning));
        }

        // Secure Boot
        if (p.SecureBoot is null)
        {
            items.Add(Item("Secure Boot", "Secure Boot is not available (legacy BIOS or unsupported firmware).",
                "\uE72E", SecuritySeverity.Unknown));
        }
        else if (p.SecureBoot == true)
        {
            items.Add(Item("Secure Boot", "Secure Boot is enabled.",
                "\uE72E", SecuritySeverity.Good));
        }
        else
        {
            items.Add(Item("Secure Boot", "Secure Boot is turned off.",
                "\uE72E", SecuritySeverity.Warning));
        }

        // Windows Update service + latest hotfix
        var hotfix = string.IsNullOrWhiteSpace(p.HotfixId)
            ? "No recent hotfix reported"
            : $"{p.HotfixId}" + (string.IsNullOrWhiteSpace(p.HotfixDate) ? string.Empty : $" · {p.HotfixDate}");
        var updateDetail = string.IsNullOrWhiteSpace(p.UpdateStatus)
            ? "Windows Update service status is not available."
            : $"Service is {p.UpdateStatus.ToLowerInvariant()} ({p.UpdateStart}). Latest hotfix: {hotfix}.";
        var updateSeverity = string.Equals(p.UpdateStatus, "Running", StringComparison.OrdinalIgnoreCase)
            ? SecuritySeverity.Good
            : string.IsNullOrEmpty(p.UpdateStatus) ? SecuritySeverity.Unknown : SecuritySeverity.Warning;
        items.Add(Item("Windows Update", updateDetail, "\uE895", updateSeverity));

        var updateService = string.IsNullOrWhiteSpace(p.UpdateStatus)
            ? "Not available"
            : $"{p.UpdateStatus} · {p.UpdateStart}";
        return new SecuritySnapshot(items, hotfix, updateService, null);
    }

    private static SecurityItem Item(string title, string detail, string glyph, SecuritySeverity severity)
        => new() { Title = title, Detail = detail, Glyph = glyph, Severity = severity };

    private sealed class Payload
    {
        public bool IsAdmin { get; set; }
        public DefenderPayload? Defender { get; set; }
        public int FirewallTotal { get; set; }
        public int FirewallEnabled { get; set; }
        public string? FirewallOff { get; set; }
        public BitLockerPayload? BitLocker { get; set; }
        public TpmPayload? Tpm { get; set; }
        public bool? SecureBoot { get; set; }
        public string? HotfixId { get; set; }
        public string? HotfixDate { get; set; }
        public string? UpdateStatus { get; set; }
        public string? UpdateStart { get; set; }
    }

    private sealed class DefenderPayload
    {
        public bool Enabled { get; set; }
        public bool RealTime { get; set; }
        public int SignatureAge { get; set; }
        public string? Signature { get; set; }
    }

    private sealed class BitLockerPayload
    {
        public string? Status { get; set; }
        public string? Volume { get; set; }
        public int Percent { get; set; }
    }

    private sealed class TpmPayload
    {
        public bool Present { get; set; }
        public bool Ready { get; set; }
        public bool Enabled { get; set; }
    }
}
