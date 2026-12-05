using System.Text.Json;
using TweakPal.Infrastructure;
using TweakPal.Models;

namespace TweakPal.Services;

/// <summary>Read-only audit of services, scheduled tasks, drivers and shell context-menu handlers.</summary>
public sealed class AutorunsService
{
    public async Task<List<AutorunItem>> GetItemsAsync(CancellationToken ct = default)
    {
        const string script = """
            $services = @(Get-CimInstance Win32_Service -ErrorAction SilentlyContinue |
                Where-Object { $_.StartMode -ne 'Disabled' } |
                ForEach-Object {
                    [pscustomobject]@{
                        Category = 'Service'
                        Name     = [string]$_.Name
                        Detail   = ('{0} · {1}' -f $_.DisplayName, $_.StartMode)
                        State    = [string]$_.State
                        Source   = [string]$_.PathName
                    }
                })
            $tasks = @(Get-ScheduledTask -ErrorAction SilentlyContinue |
                Where-Object { $_.TaskPath -notlike '\Microsoft\*' -and $_.State -ne 'Disabled' } |
                ForEach-Object {
                    [pscustomobject]@{
                        Category = 'Task'
                        Name     = [string]$_.TaskName
                        Detail   = ('{0} · {1}' -f $_.TaskPath, $_.Author)
                        State    = [string]$_.State
                        Source   = [string]$_.TaskPath
                    }
                })
            $drivers = @(Get-CimInstance Win32_SystemDriver -ErrorAction SilentlyContinue |
                Where-Object { $_.StartMode -eq 'Auto' } |
                ForEach-Object {
                    [pscustomobject]@{
                        Category = 'Driver'
                        Name     = [string]$_.Name
                        Detail   = [string]$_.DisplayName
                        State    = [string]$_.State
                        Source   = [string]$_.PathName
                    }
                })
            $shell = @()
            $roots = @(
                'HKLM:\SOFTWARE\Classes\Directory\shellex\ContextMenuHandlers',
                'HKLM:\SOFTWARE\Classes\Directory\Background\shellex\ContextMenuHandlers',
                'HKLM:\SOFTWARE\Classes\Folder\shellex\ContextMenuHandlers',
                'HKCU:\SOFTWARE\Classes\Directory\shellex\ContextMenuHandlers',
                'HKCU:\SOFTWARE\Classes\Directory\Background\shellex\ContextMenuHandlers'
            )
            foreach ($root in $roots) {
                if (-not (Test-Path $root)) { continue }
                Get-ChildItem $root -ErrorAction SilentlyContinue | ForEach-Object {
                    $shell += [pscustomobject]@{
                        Category = 'Shell'
                        Name     = [string]$_.PSChildName
                        Detail   = 'Explorer context-menu handler'
                        State    = 'Registered'
                        Source   = [string]$root
                    }
                }
            }
            [pscustomobject]@{
                Items = @($services + $tasks + $drivers + $shell)
            } | ConvertTo-Json -Depth 6 -Compress
            """;

        var result = await PowerShellRunner.RunAsync(script, 45_000, ct);
        if (result.Code != 0 || string.IsNullOrWhiteSpace(result.Output))
        {
            AppLog.Warn($"Autoruns query failed: {PowerShellRunner.CleanError(result.Error, result.Output)}");
            return [];
        }

        try
        {
            using var doc = JsonDocument.Parse(result.Output);
            if (!doc.RootElement.TryGetProperty("Items", out var items)) return [];

            var list = new List<AutorunItem>();
            if (items.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in items.EnumerateArray()) Add(list, item);
            }
            else if (items.ValueKind == JsonValueKind.Object)
            {
                Add(list, items);
            }

            return list
                .OrderBy(i => i.Category)
                .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
                .Take(500)
                .ToList();
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not parse autoruns: {ex.Message}");
            return [];
        }
    }

    private static void Add(List<AutorunItem> list, JsonElement item)
    {
        var category = Get(item, "Category");
        var name = Get(item, "Name");
        if (string.IsNullOrWhiteSpace(name)) return;

        list.Add(new AutorunItem
        {
            Category = category,
            Name = name,
            Detail = Get(item, "Detail"),
            State = Get(item, "State"),
            Source = Get(item, "Source")
        });
    }

    private static string Get(JsonElement item, string name)
        => item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}
