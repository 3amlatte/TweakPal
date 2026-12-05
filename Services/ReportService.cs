using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text;
using System.Text.Json;
using TweakPal.Models;
using TweakPal.ViewModels;

namespace TweakPal.Services;

/// <summary>Builds a self-contained diagnostic report from the current TweakPal state.</summary>
public static class ReportService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    [SuppressMessage("Globalization", "CA1305:Specify IFormatProvider",
        Justification = "The report is a self-contained HTML document; invariant display is acceptable.")]
    public static string BuildHtml(MainViewModel vm)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<!doctype html><html><head><meta charset=\"utf-8\">");
        sb.AppendLine("<title>TweakPal diagnostic report</title>");
        sb.AppendLine("""
            <style>
            body{background:#0b1220;color:#e7eefc;font-family:Segoe UI,Arial,sans-serif;margin:32px;line-height:1.45}
            h1{font-size:26px;margin:0 0 4px} h2{font-size:16px;margin:26px 0 8px;color:#38bdf8}
            .muted{color:#8ea0bd;font-size:12px} table{width:100%;border-collapse:collapse;margin-top:6px}
            th,td{text-align:left;padding:7px 9px;border-bottom:1px solid #22314a;font-size:12px;vertical-align:top}
            th{color:#9fb2d0;font-weight:600} .ok{color:#22c55e}.warn{color:#f5a524}.bad{color:#ef4444}
            .card{background:#111c2e;border:1px solid #22314a;border-radius:10px;padding:14px 16px;margin-top:10px}
            </style>
            """);
        sb.AppendLine("</head><body>");
        sb.AppendLine($"<h1>TweakPal diagnostic report</h1>");
        sb.AppendLine($"<div class=\"muted\">Generated {E(DateTime.Now.ToString("yyyy-MM-dd HH:mm"))} · {E(vm.AppVersion)} · {E(Environment.MachineName)}</div>");

        sb.AppendLine("<div class=\"card\"><h2>Health</h2>");
        sb.AppendLine($"<div><b>{vm.HealthScore}/100</b> · {E(vm.HealthLabel)}</div>");
        sb.AppendLine($"<div class=\"muted\">{E(vm.HealthDetail)}</div></div>");

        sb.AppendLine("<h2>System</h2><table>");
        Row(sb, "Computer", vm.PcInfo.ComputerName);
        Row(sb, "System", vm.PcInfo.Os);
        Row(sb, "Processor", vm.PcInfo.Cpu);
        Row(sb, "Graphics", vm.PcInfo.Gpu);
        Row(sb, "Memory", vm.PcInfo.Memory);
        Row(sb, "Mainboard", vm.PcInfo.Board);
        Row(sb, "Model", vm.PcInfo.Model);
        Row(sb, "Uptime", vm.PcInfo.Uptime);
        Row(sb, "Storage", vm.PcInfo.Disk);
        sb.AppendLine("</table>");

        sb.AppendLine("<h2>Drivers</h2>");
        if (vm.Devices.Count == 0)
        {
            sb.AppendLine("<div class=\"muted\">No driver scan data in this session.</div>");
        }
        else
        {
            sb.AppendLine("<table><tr><th>Device</th><th>Class</th><th>Version</th><th>Provider</th><th>Status</th></tr>");
            foreach (var d in vm.Devices)
            {
                var status = d.HasUpdate ? $"Update → {E(d.NewVersionText)}" : d.IsUnknown ? "Driver missing" : "Up to date";
                sb.AppendLine($"<tr><td>{E(d.Name)}</td><td>{E(d.ClassDisplay)}</td><td>{E(d.VersionText)}</td>" +
                              $"<td>{E(d.ProviderDisplay)}</td><td>{status}</td></tr>");
            }
            sb.AppendLine("</table>");
        }

        sb.AppendLine("<h2>Software updates</h2>");
        if (vm.Tools.Updates.Updates.Count == 0)
        {
            sb.AppendLine("<div class=\"muted\">No winget update data in this session.</div>");
        }
        else
        {
            sb.AppendLine("<table><tr><th>Package</th><th>Current</th><th>Available</th><th>Source</th></tr>");
            foreach (var u in vm.Tools.Updates.Updates)
                sb.AppendLine($"<tr><td>{E(u.Name)} <span class=\"muted\">{E(u.Id)}</span></td>" +
                              $"<td>{E(u.CurrentVersion)}</td><td>{E(u.AvailableVersion)}</td><td>{E(u.SourceText)}</td></tr>");
            sb.AppendLine("</table>");
        }

        sb.AppendLine("<h2>Installed programs</h2>");
        if (vm.Tools.Programs.Programs.Count == 0)
        {
            sb.AppendLine("<div class=\"muted\">No program inventory in this session.</div>");
        }
        else
        {
            sb.AppendLine("<table><tr><th>Program</th><th>Version</th><th>Publisher</th><th>Scope</th><th>Size</th></tr>");
            foreach (var p in vm.Tools.Programs.Programs.Take(300))
                sb.AppendLine($"<tr><td>{E(p.Name)}</td><td>{E(p.VersionText)}</td><td>{E(p.PublisherText)}</td>" +
                              $"<td>{E(p.ScopeText)}</td><td>{E(p.SizeText)}</td></tr>");
            sb.AppendLine("</table>");
        }

        sb.AppendLine("<h2>Volumes</h2>");
        if (vm.Tools.Hardware.Volumes.Count == 0)
        {
            sb.AppendLine("<div class=\"muted\">No volume data in this session.</div>");
        }
        else
        {
            sb.AppendLine("<table><tr><th>Volume</th><th>File system</th><th>Used</th><th>Free</th><th>Status</th></tr>");
            foreach (var v in vm.Tools.Hardware.Volumes)
                sb.AppendLine($"<tr><td>{E(v.Title)}</td><td>{E(v.FileSystem)}</td><td>{E(v.UsageText)}</td>" +
                              $"<td>{E(v.FreeText)}</td><td>{E(v.StatusText.Length > 0 ? v.StatusText : "Healthy")}</td></tr>");
            sb.AppendLine("</table>");
        }

        sb.AppendLine("<h2>Security</h2>");
        if (vm.Tools.Security.Items.Count == 0)
        {
            sb.AppendLine("<div class=\"muted\">No security data in this session.</div>");
        }
        else
        {
            sb.AppendLine("<table><tr><th>Check</th><th>Result</th><th>Detail</th></tr>");
            foreach (var item in vm.Tools.Security.Items)
            {
                var css = item.Severity == SecuritySeverity.Danger ? "bad"
                    : item.Severity == SecuritySeverity.Warning ? "warn"
                    : item.Severity == SecuritySeverity.Good ? "ok" : "muted";
                sb.AppendLine($"<tr><td>{E(item.Title)}</td><td class=\"{css}\">{E(item.StatusText)}</td>" +
                              $"<td>{E(item.Detail)}</td></tr>");
            }
            sb.AppendLine("</table>");
        }

        sb.AppendLine($"<h2>Driver backups</h2><div class=\"muted\">{E(vm.Backup.BackupCountText)} · {E(vm.Backup.HistoryCountText)}</div>");
        sb.AppendLine("</body></html>");
        return sb.ToString();
    }

    public static string BuildJson(MainViewModel vm)
    {
        var payload = new
        {
            generated = DateTime.Now,
            app = vm.AppVersion,
            computer = vm.PcInfo.ComputerName,
            system = new
            {
                os = vm.PcInfo.Os,
                cpu = vm.PcInfo.Cpu,
                gpu = vm.PcInfo.Gpu,
                memory = vm.PcInfo.Memory,
                board = vm.PcInfo.Board,
                model = vm.PcInfo.Model,
                uptime = vm.PcInfo.Uptime,
                storage = vm.PcInfo.Disk
            },
            health = new { score = vm.HealthScore, label = vm.HealthLabel, detail = vm.HealthDetail },
            drivers = vm.Devices.Select(d => new
            {
                d.Name,
                @class = d.ClassDisplay,
                version = d.VersionText,
                provider = d.ProviderDisplay,
                status = d.HasUpdate ? $"Update {d.NewVersionText}" : d.IsUnknown ? "Missing" : "Up to date"
            }),
            programs = vm.Tools.Programs.Programs.Select(p => new
            {
                p.Name,
                version = p.VersionText,
                publisher = p.PublisherText,
                scope = p.ScopeText,
                size = p.SizeText
            }),
            updates = vm.Tools.Updates.Updates.Select(u => new
            {
                u.Name,
                u.Id,
                current = u.CurrentVersion,
                available = u.AvailableVersion,
                source = u.SourceText
            }),
            volumes = vm.Tools.Hardware.Volumes.Select(v => new
            {
                title = v.Title,
                fileSystem = v.FileSystem,
                used = v.UsageText,
                free = v.FreeText,
                status = v.StatusText
            }),
            security = vm.Tools.Security.Items.Select(i => new
            {
                i.Title,
                status = i.StatusText,
                severity = i.Severity.ToString(),
                i.Detail
            }),
            backups = vm.Backup.BackupCountText,
            history = vm.Backup.HistoryCountText
        };

        return JsonSerializer.Serialize(payload, JsonOptions);
    }

    [SuppressMessage("Globalization", "CA1305:Specify IFormatProvider",
        Justification = "The report is a self-contained HTML document; invariant display is acceptable.")]
    private static void Row(StringBuilder sb, string label, string value)
        => sb.AppendLine($"<tr><th>{E(label)}</th><td>{E(value)}</td></tr>");

    private static string E(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);
}
