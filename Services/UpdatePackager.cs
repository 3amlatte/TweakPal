using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using TweakPal.Infrastructure;
using TweakPal.Interop;

namespace TweakPal.Services;

/// <summary>Creates a portable update zip and matching update.json for hosting.</summary>
public static class UpdatePackager
{
    private static readonly JsonSerializerOptions ManifestJson = new() { WriteIndented = true };

    public static int Run(string[] args)
    {
        NativeMethods.AttachToParentConsole();

        int index = Array.FindIndex(args, a => a.Equals("--package-update", StringComparison.OrdinalIgnoreCase));
        if (index < 0) return 2;

        string outputDirectory;
        if (args.Length > index + 1 && !args[index + 1].StartsWith("--", StringComparison.Ordinal))
            outputDirectory = Path.GetFullPath(args[index + 1]);
        else
            outputDirectory = Path.Combine(Path.GetTempPath(), "TweakPal", "update");

        string? baseUrl = ReadOption(args, "--url");
        string notes = ReadOption(args, "--notes") ?? $"TweakPal {AppInfo.VersionText}";
        string version = AppInfo.VersionText;

        try
        {
            Directory.CreateDirectory(outputDirectory);
            string zipName = $"TweakPal-{version}.zip";
            string zipPath = Path.Combine(outputDirectory, zipName);

            if (File.Exists(zipPath)) File.Delete(zipPath);

            using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                foreach (var file in Directory.EnumerateFiles(AppContext.BaseDirectory, "*", SearchOption.AllDirectories))
                {
                    var relative = Path.GetRelativePath(AppContext.BaseDirectory, file);
                    var name = Path.GetFileName(file);

                    if (name.Equals("update.json", StringComparison.OrdinalIgnoreCase)
                        || name.StartsWith("TweakPal-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                        || name.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase)
                        || name.EndsWith(".log", StringComparison.OrdinalIgnoreCase))
                        continue;

                    archive.CreateEntryFromFile(file, relative.Replace('\\', '/'), CompressionLevel.Optimal);
                }
            }

            string hash;
            using (var stream = File.OpenRead(zipPath))
                hash = Convert.ToHexString(SHA256.HashData(stream));

            string url = string.IsNullOrWhiteSpace(baseUrl)
                ? zipName
                : baseUrl.TrimEnd('/') + "/" + zipName;

            var manifest = new
            {
                version,
                url,
                sha256 = hash,
                notes,
                published = DateTime.UtcNow
            };

            var manifestPath = Path.Combine(outputDirectory, "update.json");
            File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest, ManifestJson));

            Console.WriteLine($"Package : {zipPath}");
            Console.WriteLine($"Manifest: {manifestPath}");
            Console.WriteLine($"SHA-256 : {hash}");
            Console.WriteLine($"URL     : {url}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Package failed: {ex.Message}");
            return 1;
        }
    }

    private static string? ReadOption(string[] args, string option)
    {
        int index = Array.FindIndex(args, a => a.Equals(option, StringComparison.OrdinalIgnoreCase));
        return index >= 0 && args.Length > index + 1 ? args[index + 1] : null;
    }
}
