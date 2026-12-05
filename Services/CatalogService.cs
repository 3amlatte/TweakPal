using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using TweakPal.Infrastructure;
using TweakPal.Models;

namespace TweakPal.Services;

/// <summary>
/// Talks to catalog.update.microsoft.com directly: searches by hardware ID, reads package
/// metadata, then resolves and downloads the actual driver CAB.
/// </summary>
public sealed class CatalogService
{
    private const string BaseUrl = "https://www.catalog.update.microsoft.com";

    private static readonly HttpClient Http = CreateClient();
    private static readonly ConcurrentDictionary<string, CatalogDriver?> Cache = new(StringComparer.OrdinalIgnoreCase);

    private static readonly Regex RowRegex = new(
        "<tr id=\"(?<id>[0-9a-fA-F-]{36})_R1\"[^>]*>(?<body>.*?)</tr>",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex TitleRegex = new(
        "<a id=['\"][0-9a-fA-F-]{36}_link['\"][^>]*>(?<title>.*?)</a>",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private static HttpClient CreateClient()
    {
        var client = new HttpClient(new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.All
        })
        {
            Timeout = TimeSpan.FromSeconds(40)
        };

        client.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36");
        client.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-US,en;q=0.9");
        return client;
    }

    public static string? BuildQuery(DeviceDriver device)
    {
        var hwid = device.PrimaryHardwareId;
        if (string.IsNullOrWhiteSpace(hwid)) return null;

        var upper = hwid.ToUpperInvariant();
        if (upper.StartsWith("ROOT\\", StringComparison.Ordinal) ||
            upper.StartsWith("SWD\\", StringComparison.Ordinal) ||
            upper.StartsWith("STORE\\", StringComparison.Ordinal))
            return null;

        var query = hwid;
        int cut = query.IndexOf("&SUBSYS", StringComparison.OrdinalIgnoreCase);
        if (cut > 0) query = query[..cut];
        cut = query.IndexOf("&REV", StringComparison.OrdinalIgnoreCase);
        if (cut > 0) query = query[..cut];
        cut = query.IndexOf("&CC_", StringComparison.OrdinalIgnoreCase);
        if (cut > 0) query = query[..cut];

        return query.Trim();
    }

    /// <summary>Returns the newest catalog driver for a device, or null when nothing is offered.</summary>
    public async Task<CatalogDriver?> FindLatestAsync(DeviceDriver device, CancellationToken ct = default)
    {
        var query = BuildQuery(device);
        if (query is null) return null;

        var cacheKey = $"{query}|{device.Version}";
        if (Cache.TryGetValue(cacheKey, out var cached)) return cached;

        try
        {
            var result = await QueryAsync(query, device, ct);
            Cache[cacheKey] = result;
            return result;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Catalog lookup failed for {device.Name} [{query}]: {ex.Message}");
            return null;
        }
    }

    private static async Task<CatalogDriver?> QueryAsync(string query, DeviceDriver device, CancellationToken ct)
    {
        var url = $"{BaseUrl}/Search.aspx?q={Uri.EscapeDataString(query)}";
        var html = await Http.GetStringAsync(url, ct);
        var rows = ParseRows(html);

        var drivers = rows
            .Where(r => r.Classification.Contains("driver", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (drivers.Count == 0) return null;

        // Prefer packages published for this Windows generation.
        var osToken = Environment.OSVersion.Version.Build >= 22000 ? "Windows 11" : "Windows 10";
        var forThisOs = drivers.Where(r => r.Products.Contains(osToken, StringComparison.OrdinalIgnoreCase)).ToList();
        if (forThisOs.Count > 0) drivers = forThisOs;

        drivers.Sort((a, b) =>
        {
            int byVersion = DriverVersion.Compare(b.Version, a.Version);
            return byVersion != 0 ? byVersion : b.Updated.CompareTo(a.Updated);
        });

        var newest = drivers[0];
        if (!string.IsNullOrEmpty(device.Version) && DriverVersion.Compare(newest.Version, device.Version) <= 0)
            return null;

        var details = await GetDetailsAsync(newest.UpdateId, ct);
        if (details is not null && !ArchitectureMatches(details.Architecture))
        {
            AppLog.Info($"Skipping {newest.Title}: architecture {details.Architecture} does not match this PC.");
            return null;
        }

        return new CatalogDriver
        {
            UpdateId = newest.UpdateId,
            Title = newest.Title,
            Version = newest.Version,
            VersionDate = details?.VersionDate ?? (newest.Updated.Year > 1990 ? newest.Updated : null),
            LastUpdated = newest.Updated,
            SizeBytes = newest.Size,
            Manufacturer = details?.Manufacturer ?? string.Empty,
            DeviceClass = details?.DeviceClass ?? newest.Classification,
            Model = details?.Model ?? string.Empty,
            HardwareIds = details?.HardwareIds ?? []
        };
    }

    // ---------------------------------------------------------------- parsing

    private sealed record SearchRow(
        string UpdateId, string Title, string Products, string Classification,
        DateTime Updated, string Version, long Size);

    private static List<SearchRow> ParseRows(string html)
    {
        var rows = new List<SearchRow>();
        foreach (Match m in RowRegex.Matches(html))
        {
            var id = m.Groups["id"].Value;
            var body = m.Groups["body"].Value;

            var titleMatch = TitleRegex.Match(body);
            if (!titleMatch.Success) continue;
            var title = Clean(titleMatch.Groups["title"].Value);
            if (title.Length == 0) continue;

            var classification = Cell(body, id, 3);
            if (classification.Length == 0) continue;

            var version = Cell(body, id, 5);
            if (version.Length == 0) continue;

            var products = Cell(body, id, 2);
            var updatedText = Cell(body, id, 4);
            DateTime updated = default;
            if (!DateTime.TryParse(updatedText, CultureInfo.InvariantCulture, DateTimeStyles.None, out updated))
                updated = DateTime.MinValue;

            long size = 0;
            var sizeMatch = Regex.Match(body, "originalSize\">(?<size>\\d+)<");
            if (sizeMatch.Success && long.TryParse(sizeMatch.Groups["size"].Value, out var parsedSize))
                size = parsedSize;

            rows.Add(new SearchRow(id, title, products, classification, updated, version, size));
        }

        return rows;
    }

    private static string Cell(string rowHtml, string updateId, int index)
    {
        var pattern = $"id=\"{Regex.Escape(updateId)}_C{index}_R1\"[^>]*>(?<v>.*?)</td>";
        var m = Regex.Match(rowHtml, pattern, RegexOptions.Singleline);
        return m.Success ? Clean(m.Groups["v"].Value) : string.Empty;
    }

    private sealed class CatalogDetails
    {
        public string Manufacturer { get; init; } = "";
        public string DeviceClass { get; init; } = "";
        public string Model { get; init; } = "";
        public string Provider { get; init; } = "";
        public string Architecture { get; init; } = "";
        public DateTime? VersionDate { get; init; }
        public List<string> HardwareIds { get; init; } = [];
    }

    private static async Task<CatalogDetails?> GetDetailsAsync(string updateId, CancellationToken ct)
    {
        try
        {
            var html = await Http.GetStringAsync($"{BaseUrl}/ScopedViewInline.aspx?updateid={updateId}", ct);

            string Field(string id)
            {
                var m = Regex.Match(html, $"id=\"{Regex.Escape(id)}\"[^>]*>(?<v>[^<]*)</span>",
                    RegexOptions.Singleline);
                return m.Success ? WebUtility.HtmlDecode(m.Groups["v"].Value).Trim() : string.Empty;
            }

            var text = Clean(html);
            var archMatch = Regex.Match(text, @"Architecture:\s*(?<a>[A-Za-z0-9_\-]+)");

            DateTime? versionDate = null;
            var dateText = Field("ScopedViewHandler_versionDate");
            if (DateTime.TryParse(dateText, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                versionDate = parsed;

            var hwIds = new List<string>();
            int idx = html.IndexOf("id=\"driverhwIDs\"", StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                var segment = html[idx..Math.Min(html.Length, idx + 40_000)];
                foreach (Match m in Regex.Matches(segment,
                             @"(?:pci|usb|hdaudio|hid|acpi|bth|scsi|wwan|usbprint|swc|root|usbvideo|usbstor|usbccgp|usbhub|usbdevice)\\[^<\s]+",
                             RegexOptions.IgnoreCase))
                {
                    var value = WebUtility.HtmlDecode(m.Value).Trim().ToLowerInvariant();
                    if (value.Length > 4 && !hwIds.Contains(value)) hwIds.Add(value);
                }
            }

            return new CatalogDetails
            {
                Manufacturer = Field("ScopedViewHandler_manufacturer"),
                DeviceClass = Field("ScopedViewHandler_driverClass"),
                Model = Field("ScopedViewHandler_driverModel"),
                Provider = Field("ScopedViewHandler_driverProvider"),
                Architecture = archMatch.Success ? archMatch.Groups["a"].Value : string.Empty,
                VersionDate = versionDate,
                HardwareIds = hwIds
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Catalog detail lookup failed: {ex.Message}");
            return null;
        }
    }

    private static bool ArchitectureMatches(string architecture)
    {
        if (string.IsNullOrWhiteSpace(architecture)) return true;
        return RuntimeInformation.OSArchitecture switch
        {
            Architecture.X64 => architecture.Contains("AMD64", StringComparison.OrdinalIgnoreCase)
                                || architecture.Contains("x64", StringComparison.OrdinalIgnoreCase),
            Architecture.Arm64 => architecture.Contains("ARM64", StringComparison.OrdinalIgnoreCase),
            Architecture.X86 => architecture.Contains("x86", StringComparison.OrdinalIgnoreCase)
                                || architecture.Contains("386", StringComparison.OrdinalIgnoreCase),
            _ => true
        };
    }

    private static string Clean(string html)
    {
        if (string.IsNullOrEmpty(html)) return string.Empty;
        var noTags = Regex.Replace(html, "<[^>]+>", " ");
        var decoded = WebUtility.HtmlDecode(noTags).Replace('\u00a0', ' ');
        return Regex.Replace(decoded, @"\s+", " ").Trim();
    }

    // ---------------------------------------------------------------- download

    public sealed record DownloadInfo(string Url, string FileName, string Sha256Base64);

    public async Task<DownloadInfo> GetDownloadInfoAsync(string updateId, CancellationToken ct = default)
    {
        var payload = "[{\"size\":0,\"languages\":\"\",\"uidInfo\":\"" + updateId +
                      "\",\"updateID\":\"" + updateId + "\",\"url\":\"\"}]";

        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["updateIDs"] = payload
        });

        using var response = await Http.PostAsync($"{BaseUrl}/DownloadDialog.aspx", content, ct);
        response.EnsureSuccessStatusCode();
        var html = await response.Content.ReadAsStringAsync(ct);

        var urlMatches = Regex.Matches(html, @"\.url\s*=\s*'(?<url>https?://[^']+)'");
        if (urlMatches.Count == 0)
            throw new InvalidOperationException("The catalog did not return a download link for this driver.");

        string? chosen = null;
        foreach (Match m in urlMatches)
        {
            var candidate = m.Groups["url"].Value;
            if (candidate.EndsWith(".cab", StringComparison.OrdinalIgnoreCase))
            {
                chosen = candidate;
                break;
            }

            chosen ??= candidate;
        }

        var sha = Regex.Match(html, @"\.sha256\s*=\s*'(?<sha>[^']*)'");
        var name = Regex.Match(html, @"\.fileName\s*=\s*'(?<name>[^']+)'");

        var fileName = name.Success
            ? name.Groups["name"].Value
            : Path.GetFileName(new Uri(chosen!).AbsolutePath);

        return new DownloadInfo(chosen!, fileName, sha.Success ? sha.Groups["sha"].Value : string.Empty);
    }

    public async Task<string> DownloadAsync(DownloadInfo info, string directory, IProgress<double>? progress,
        CancellationToken ct = default)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, SanitizeFileName(info.FileName));

        using var response = await Http.GetAsync(info.Url, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        long total = response.Content.Headers.ContentLength ?? 0;
        await using (var source = await response.Content.ReadAsStreamAsync(ct))
        await using (var target = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
        {
            var buffer = new byte[81920];
            long received = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, ct)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), ct);
                received += read;
                if (total > 0) progress?.Report(Math.Min(1.0, (double)received / total));
            }
        }

        if (!string.IsNullOrWhiteSpace(info.Sha256Base64))
        {
            await using var fs = File.OpenRead(path);
            var hash = await SHA256.HashDataAsync(fs, ct);
            var actual = Convert.ToBase64String(hash);
            if (!string.Equals(actual, info.Sha256Base64, StringComparison.Ordinal))
            {
                try { File.Delete(path); } catch { /* ignore */ }
                throw new InvalidDataException("The downloaded driver package failed SHA-256 verification.");
            }
        }

        progress?.Report(1.0);
        AppLog.Info($"Downloaded driver package {Path.GetFileName(path)} ({Fmt.Bytes(new FileInfo(path).Length)}).");
        return path;
    }

    public sealed record ExtractedPackage(string InfPath, string Directory, string PackagePath);

    /// <summary>Expands a CAB/MSU driver package and returns the INF inside it.</summary>
    public static ExtractedPackage Extract(string packagePath, string workingDirectory,
        IReadOnlyList<string>? hardwareIds = null)
    {
        var root = Path.Combine(workingDirectory, "expanded");
        Directory.CreateDirectory(root);

        var current = packagePath;
        for (int depth = 0; depth < 4; depth++)
        {
            var target = depth == 0 ? root : Path.Combine(root, $"stage{depth}");
            Directory.CreateDirectory(target);

            var (code, output) = ToolRunner.Run(ToolRunner.Expand, $"-F:* \"{current}\" \"{target}\"", 300_000);
            if (code != 0 && !output.Contains("expansion", StringComparison.OrdinalIgnoreCase))
                AppLog.Warn($"expand.exe returned {code}: {output}");

            var infFiles = Directory.EnumerateFiles(root, "*.inf", SearchOption.AllDirectories).ToList();
            if (infFiles.Count > 0)
            {
                var chosen = PickInfForDevice(infFiles, hardwareIds);
                return new ExtractedPackage(chosen, Path.GetDirectoryName(chosen)!, packagePath);
            }

            var nested = Directory.EnumerateFiles(root, "*.cab", SearchOption.AllDirectories).FirstOrDefault();
            if (nested is null) break;
            current = nested;
        }

        throw new InvalidOperationException("The driver package did not contain an .inf file.");
    }

    /// <summary>Picks the INF whose models section references the target hardware ID.</summary>
    private static string PickInfForDevice(List<string> infFiles, IReadOnlyList<string>? hardwareIds)
    {
        if (infFiles.Count == 1 || hardwareIds is null || hardwareIds.Count == 0) return infFiles[0];

        var keys = hardwareIds
            .Select(NormalizeHardwareId)
            .Where(k => k.Length >= 8)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (keys.Count == 0) return infFiles[0];

        string best = infFiles[0];
        int bestScore = 0;

        foreach (var inf in infFiles)
        {
            string text;
            try { text = File.ReadAllText(inf).ToLowerInvariant(); }
            catch { continue; }

            int score = keys.Sum(key => CountOccurrences(text, key));
            if (score > bestScore)
            {
                bestScore = score;
                best = inf;
            }
        }

        AppLog.Info(bestScore > 0
            ? $"Selected {Path.GetFileName(best)} ({bestScore} hardware matches)."
            : $"No hardware match in {infFiles.Count} INF files; using {Path.GetFileName(best)}.");

        return best;
    }

    private static string NormalizeHardwareId(string id)
    {
        var value = id.Trim().ToLowerInvariant();
        int cut = value.IndexOf("&subsys", StringComparison.Ordinal);
        if (cut > 0) value = value[..cut];
        cut = value.IndexOf("&rev", StringComparison.Ordinal);
        if (cut > 0) value = value[..cut];
        return value;
    }

    private static int CountOccurrences(string haystack, string needle)
    {
        int count = 0;
        int index = 0;
        while ((index = haystack.IndexOf(needle, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += needle.Length;
        }

        return count;
    }

    private static string SanitizeFileName(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name.Length == 0 ? $"driver-{Guid.NewGuid():N}.cab" : name;
    }
}
