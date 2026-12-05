using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using TweakPal.Infrastructure;

namespace TweakPal.Services;

public sealed record AppUpdateInfo(
    Version Version,
    string VersionText,
    string DownloadUrl,
    string Sha256,
    string Notes,
    DateTime? Published);

public sealed record UpdateCheckResult(bool Success, AppUpdateInfo? Update, string Message);
public sealed record UpdateDownloadResult(bool Success, string? PackagePath, string Message);
public sealed record StagedUpdate(string Root, string ExecutablePath);

/// <summary>Checks a JSON feed, downloads a signed update zip, verifies it and stages the files.</summary>
public sealed class UpdateService
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromMinutes(10)
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public string LocalFeedPath => Path.Combine(AppContext.BaseDirectory, "update.json");

    public async Task<UpdateCheckResult> CheckAsync(string? feed, CancellationToken ct = default)
    {
        var source = string.IsNullOrWhiteSpace(feed) ? LocalFeedPath : feed.Trim();
        string json;
        Uri? baseUri = null;
        string? baseDirectory = null;

        try
        {
            if (Uri.TryCreate(source, UriKind.Absolute, out var uri))
            {
                if (uri.IsFile)
                {
                    json = await File.ReadAllTextAsync(uri.LocalPath, ct);
                    baseDirectory = Path.GetDirectoryName(uri.LocalPath);
                }
                else if (uri.Scheme is "http" or "https")
                {
                    json = await Http.GetStringAsync(uri, ct);
                    baseUri = uri;
                }
                else
                {
                    return new UpdateCheckResult(false, null, "The update feed must be an HTTP, HTTPS or file URL.");
                }
            }
            else
            {
                var path = Path.GetFullPath(source);
                if (!File.Exists(path))
                {
                    return new UpdateCheckResult(false, null,
                        "No update feed configured. Paste a feed URL in Settings or place update.json next to TweakPal.exe.");
                }

                json = await File.ReadAllTextAsync(path, ct);
                baseDirectory = Path.GetDirectoryName(path);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not read the update feed: {ex.Message}");
            return new UpdateCheckResult(false, null, $"Could not read the update feed: {ex.Message}");
        }

        UpdateManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<UpdateManifest>(json, JsonOptions);
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(false, null, $"The update feed is not valid JSON: {ex.Message}");
        }

        if (manifest is null || string.IsNullOrWhiteSpace(manifest.Version))
            return new UpdateCheckResult(false, null, "The update feed is missing a version.");

        if (!Version.TryParse(manifest.Version, out var version))
            return new UpdateCheckResult(false, null, $"The update feed has an invalid version: {manifest.Version}");

        if (version <= AppInfo.Version)
        {
            return new UpdateCheckResult(true, null, $"TweakPal {AppInfo.VersionText} is up to date.");
        }

        var sha = (manifest.Sha256 ?? string.Empty)
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal)
            .Trim();

        if (sha.Length != 64 || !sha.All(Uri.IsHexDigit))
            return new UpdateCheckResult(false, null, "The update feed is missing a valid SHA-256 checksum.");

        var downloadUrl = ResolveDownloadUrl(manifest.Url, baseUri, baseDirectory);
        if (downloadUrl.Length == 0)
            return new UpdateCheckResult(false, null, "The update feed is missing a download URL.");

        var update = new AppUpdateInfo(
            version,
            version.ToString(3),
            downloadUrl,
            sha.ToUpperInvariant(),
            manifest.Notes?.Trim() ?? string.Empty,
            manifest.Published);

        return new UpdateCheckResult(true, update, $"TweakPal {update.VersionText} is available.");
    }

    public async Task<UpdateDownloadResult> DownloadAsync(AppUpdateInfo update, string destinationDirectory,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        Directory.CreateDirectory(destinationDirectory);

        string fileName;
        try
        {
            fileName = Uri.TryCreate(update.DownloadUrl, UriKind.Absolute, out var uri)
                ? Path.GetFileName(uri.LocalPath)
                : Path.GetFileName(update.DownloadUrl);
        }
        catch
        {
            fileName = string.Empty;
        }

        if (string.IsNullOrWhiteSpace(fileName)) fileName = $"TweakPal-{update.VersionText}.zip";
        foreach (var invalid in Path.GetInvalidFileNameChars())
            fileName = fileName.Replace(invalid, '_');

        var packagePath = Path.Combine(destinationDirectory, fileName);

        try
        {
            if (TryGetLocalPath(update.DownloadUrl, out var localPath))
            {
                var source = new FileInfo(localPath);
                if (!source.Exists) return new UpdateDownloadResult(false, null, "The update package does not exist.");

                await using var input = source.OpenRead();
                await using var output = File.Create(packagePath);
                await CopyWithProgressAsync(input, output, source.Length, progress, ct);
            }
            else if (Uri.TryCreate(update.DownloadUrl, UriKind.Absolute, out var uri) &&
                     uri.Scheme is "http" or "https")
            {
                using var response = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
                response.EnsureSuccessStatusCode();

                var total = response.Content.Headers.ContentLength ?? 0;
                await using var input = await response.Content.ReadAsStreamAsync(ct);
                await using var output = File.Create(packagePath);
                await CopyWithProgressAsync(input, output, total, progress, ct);
            }
            else
            {
                return new UpdateDownloadResult(false, null, "The update download URL is not supported.");
            }

            progress?.Report(0.97);
            string actualHash;
            await using (var stream = File.OpenRead(packagePath))
                actualHash = Convert.ToHexString(await SHA256.HashDataAsync(stream, ct));

            if (!actualHash.Equals(update.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                TryDelete(packagePath);
                return new UpdateDownloadResult(false, null,
                    "The update package failed its SHA-256 check. Nothing was installed.");
            }

            progress?.Report(1);
            return new UpdateDownloadResult(true, packagePath, "Update downloaded and verified.");
        }
        catch (OperationCanceledException)
        {
            TryDelete(packagePath);
            throw;
        }
        catch (Exception ex)
        {
            TryDelete(packagePath);
            AppLog.Warn($"Could not download the update: {ex.Message}");
            return new UpdateDownloadResult(false, null, $"Could not download the update: {ex.Message}");
        }
    }

    public Task<StagedUpdate?> StageAsync(string packagePath, CancellationToken ct = default)
        => Task.Run(() => Stage(packagePath, ct), ct);

    private static StagedUpdate? Stage(string packagePath, CancellationToken ct)
    {
        try
        {
            var root = Path.Combine(Path.GetTempPath(), "TweakPal", "staging-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            ZipFile.ExtractToDirectory(packagePath, root, overwriteFiles: true);

            var direct = Path.Combine(root, "TweakPal.exe");
            if (File.Exists(direct)) return new StagedUpdate(root, direct);

            var matches = Directory.GetFiles(root, "TweakPal.exe", SearchOption.AllDirectories);
            if (matches.Length == 0)
            {
                AppLog.Warn("The update package does not contain TweakPal.exe.");
                return null;
            }

            var selected = matches.OrderBy(m => m.Length).First();
            return new StagedUpdate(Path.GetDirectoryName(selected)!, selected);
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not extract the update package: {ex.Message}");
            return null;
        }
    }

    public static bool TryReadFileVersion(string executablePath, out Version version)
    {
        version = new Version(0, 0, 0);
        try
        {
            var info = FileVersionInfo.GetVersionInfo(executablePath);
            if (!Version.TryParse(info.FileVersion, out var parsed)) return false;
            version = new Version(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build));
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static Version NormalizeVersion(Version version)
        => new(version.Major, version.Minor, Math.Max(0, version.Build));

    public bool LaunchInstaller(StagedUpdate staged, string targetDirectory)
    {        try
        {
            var folder = Path.Combine(Path.GetTempPath(), "TweakPal");
            Directory.CreateDirectory(folder);
            var scriptPath = Path.Combine(folder, $"apply-update-{Guid.NewGuid():N}.ps1");

            const string script = """
                param([int]$AppPid, [string]$Source, [string]$Target)
                $log = Join-Path $env:TEMP 'TweakPal\update.log'
                try {
                    while (Get-Process -Id $AppPid -ErrorAction SilentlyContinue) {
                        Start-Sleep -Milliseconds 500
                    }
                    Start-Sleep -Milliseconds 800
                    Copy-Item -Path (Join-Path $Source '*') -Destination $Target -Recurse -Force
                    Add-Content -Path $log -Value "$(Get-Date -Format o) Copied update files to $Target"
                    Start-Process -FilePath (Join-Path $Target 'TweakPal.exe') -WorkingDirectory $Target
                }
                catch {
                    Add-Content -Path $log -Value "$(Get-Date -Format o) Update failed: $_"
                }
                finally {
                    Remove-Item -LiteralPath $PSCommandPath -Force -ErrorAction SilentlyContinue
                }
                """;

            File.WriteAllText(scriptPath, script);

            var psi = new ProcessStartInfo("powershell.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = folder
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-NonInteractive");
            psi.ArgumentList.Add("-ExecutionPolicy");
            psi.ArgumentList.Add("Bypass");
            psi.ArgumentList.Add("-File");
            psi.ArgumentList.Add(scriptPath);
            psi.ArgumentList.Add("-AppPid");
            psi.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            psi.ArgumentList.Add("-Source");
            psi.ArgumentList.Add(staged.Root);
            psi.ArgumentList.Add("-Target");
            psi.ArgumentList.Add(targetDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

            return Process.Start(psi) is not null;
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not start the update helper: {ex.Message}");
            return false;
        }
    }

    private static string ResolveDownloadUrl(string? url, Uri? baseUri, string? baseDirectory)
    {
        if (string.IsNullOrWhiteSpace(url)) return string.Empty;
        url = url.Trim();

        if (Uri.TryCreate(url, UriKind.Absolute, out var absolute) &&
            absolute.Scheme is "http" or "https" or "file")
            return absolute.ToString();

        if (baseUri is not null)
            return new Uri(baseUri, url).ToString();

        if (!string.IsNullOrWhiteSpace(baseDirectory))
            return Path.GetFullPath(Path.Combine(baseDirectory, url));

        return string.Empty;
    }

    private static bool TryGetLocalPath(string url, out string path)
    {
        path = string.Empty;
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.IsFile)
        {
            path = uri.LocalPath;
            return true;
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out _) && File.Exists(url))
        {
            path = url;
            return true;
        }

        return false;
    }

    private static async Task CopyWithProgressAsync(Stream input, Stream output, long total,
        IProgress<double>? progress, CancellationToken ct)
    {
        var buffer = new byte[81920];
        long copied = 0;
        int read;
        int lastPercent = -1;

        while ((read = await input.ReadAsync(buffer, ct)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), ct);
            copied += read;

            if (total > 0)
            {
                int percent = (int)Math.Clamp(100.0 * copied / total, 0, 100);
                if (percent != lastPercent)
                {
                    lastPercent = percent;
                    progress?.Report(percent / 100.0 * 0.95);
                }
            }
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* ignore */ }
    }

    private sealed class UpdateManifest
    {
        public string? Version { get; set; }
        public string? Url { get; set; }
        public string? Sha256 { get; set; }
        public string? Notes { get; set; }
        public DateTime? Published { get; set; }
    }
}
