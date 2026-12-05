using System.Text.Json;
using TweakPal.Infrastructure;
using TweakPal.Models;

namespace TweakPal.Services;

/// <summary>Read-only network inventory plus whitelisted repair commands.</summary>
public sealed class NetworkService
{
    public async Task<NetworkSnapshot> GetSnapshotAsync(CancellationToken ct = default)
    {
        const string script = """
            $adapters = @(Get-NetAdapter -ErrorAction SilentlyContinue | Where-Object { $_.Status -ne 'Disabled' } | ForEach-Object {
                $idx = $_.ifIndex
                $ips = @(Get-NetIPAddress -InterfaceIndex $idx -AddressFamily IPv4 -ErrorAction SilentlyContinue |
                         Where-Object { $_.IPAddress -notlike '169.254*' } | ForEach-Object { $_.IPAddress })
                $dns = @(Get-DnsClientServerAddress -InterfaceIndex $idx -AddressFamily IPv4 -ErrorAction SilentlyContinue |
                         Select-Object -ExpandProperty ServerAddresses)
                [pscustomobject]@{
                    Name        = [string]$_.Name
                    Description = [string]$_.InterfaceDescription
                    Status      = [string]$_.Status
                    Speed       = [string]$_.LinkSpeed
                    Mac         = [string]$_.MacAddress
                    Type        = [string]$_.MediaType
                    Ip          = ($ips -join ', ')
                    Dns         = ($dns -join ', ')
                }
            })
            $gateway = @(Get-NetRoute -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue |
                         Sort-Object RouteMetric | Select-Object -First 1 -ExpandProperty NextHop)
            $profile = $null
            try { $profile = Get-NetConnectionProfile -ErrorAction SilentlyContinue | Select-Object -First 1 } catch { }
            [pscustomobject]@{
                Adapters    = $adapters
                Gateway     = ($gateway -join ', ')
                NetworkName = if ($null -ne $profile) { [string]$profile.Name } else { '' }
                NetworkType = if ($null -ne $profile) { [string]$profile.NetworkCategory } else { '' }
            } | ConvertTo-Json -Depth 5 -Compress
            """;

        var result = await PowerShellRunner.RunAsync(script, 30_000, ct);
        if (result.Code != 0 || string.IsNullOrWhiteSpace(result.Output))
        {
            var error = PowerShellRunner.CleanError(result.Error, result.Output);
            return new NetworkSnapshot([], string.Empty, string.Empty, string.Empty,
                error.Length > 0 ? error : "The network query returned no data.");
        }

        try
        {
            using var doc = JsonDocument.Parse(result.Output);
            var root = doc.RootElement;
            var adapters = new List<NetworkAdapter>();
            if (root.TryGetProperty("Adapters", out var array))
            {
                if (array.ValueKind == JsonValueKind.Array)
                {
                    foreach (var element in array.EnumerateArray()) adapters.Add(ParseAdapter(element));
                }
                else if (array.ValueKind == JsonValueKind.Object)
                {
                    adapters.Add(ParseAdapter(array));
                }
            }

            return new NetworkSnapshot(
                adapters,
                GetString(root, "Gateway"),
                GetString(root, "NetworkName"),
                GetString(root, "NetworkType"),
                null);
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not parse network status: {ex.Message}");
            return new NetworkSnapshot([], string.Empty, string.Empty, string.Empty,
                "The network query could not be read.");
        }
    }

    private static NetworkAdapter ParseAdapter(JsonElement element) => new()
    {
        Name = GetString(element, "Name"),
        Description = GetString(element, "Description"),
        Status = GetString(element, "Status"),
        Speed = GetString(element, "Speed"),
        Mac = GetString(element, "Mac"),
        Type = GetString(element, "Type"),
        Ip = GetString(element, "Ip"),
        Dns = GetString(element, "Dns")
    };

    private static string GetString(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}
