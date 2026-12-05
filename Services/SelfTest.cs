using Microsoft.Win32;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using TweakPal.Infrastructure;
using TweakPal.Interop;
using TweakPal.Models;

namespace TweakPal.Services;

/// <summary>Headless diagnostics: TweakPal.exe --selftest [--deep] [--download &lt;hardware-id&gt;]</summary>
public static class SelfTest
{
    private static readonly JsonSerializerOptions CaseInsensitiveJson = new()
    {
        PropertyNameCaseInsensitive = true
    };
    public static async Task<int> RunAsync(string[] args)
    {
        NativeMethods.AttachToParentConsole();
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { /* ignore */ }
        var log = new System.Text.StringBuilder();

        void Line(string text = "")
        {
            Console.WriteLine(text);
            log.AppendLine(text);
        }

        Line("TweakPal self-test");
        Line("=====================");
        Line($"Time      : {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        Line($"Elevated  : {ElevationService.IsElevated}");

        var info = SystemInfo.Collect();
        Line($"OS        : {info.Os}");
        Line($"CPU       : {info.Cpu}");
        Line($"GPU       : {info.Gpu}");
        Line($"Memory    : {info.Memory}");
        Line($"Board     : {info.Board}");
        Line($"Model     : {(info.Model.Length == 0 ? "—" : info.Model)}");
        Line($"Disk      : {info.Disk}");
        Line();

        Line("Enumerating PnP devices…");
        var scanner = new DeviceScanner();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var devices = scanner.Scan(null, CancellationToken.None);
        sw.Stop();

        Line($"Devices   : {devices.Count} in {sw.ElapsedMilliseconds} ms");
        foreach (var group in devices.GroupBy(d => d.ClassName).OrderByDescending(g => g.Count()))
            Line($"  {DeviceVisuals.DisplayName(group.Key),-22} {group.Count(),3}");

        Line();
        Line("Devices:");
        foreach (var d in devices)
        {
            Line($"  - {d.Name}  [{d.ClassName}]  v{(d.Version.Length == 0 ? "(none)" : d.Version)}  " +
                 $"({d.DateText})  inf={d.InfPath}  count={d.DeviceCount}");
            if (d.PrimaryHardwareId.Length > 0) Line($"      {d.PrimaryHardwareId}");
        }

        Line();
        Line("Windows Update driver search…");
        var wua = await WindowsUpdateService.SearchDriverUpdatesAsync();
        Line($"  {wua.Count} driver update(s)");
        foreach (var u in wua)
        {
            Line($"  - {u.Title}  hwid={u.HardwareId}  size={Fmt.Bytes(u.Size)}");
        }

        bool deep = args.Any(a => a.Equals("--deep", StringComparison.OrdinalIgnoreCase));
        if (deep)
        {
            Line();
            Line("Deep scan (Catalog lookups for the first 10 eligible devices)…");
            var service = new ScanService();
            var progress = new Progress<ScanProgress>(p =>
            {
                if (!Console.IsOutputRedirected)
                {
                    Console.Write($"\r  {p.Percent,3}%  {p.Message,-60}");
                }
            });

            var result = await service.ScanAsync(
                new ScanOptions { MaxCatalogDevices = 10, CheckCatalog = true, CheckWindowsUpdate = true },
                progress, CancellationToken.None);

            Line();
            Line($"  Duration        : {result.Duration.TotalSeconds:0.0}s");
            Line($"  Catalog queried : {result.CatalogChecked}");
            Line($"  Outdated        : {result.OutdatedCount}");
            Line($"  Up to date      : {result.UpToDateCount}");
            Line($"  Unknown         : {result.UnknownCount}");
            if (result.Warning is not null) Line($"  Warning         : {result.Warning}");

            foreach (var d in result.Devices.Where(d => d.HasUpdate))
            {
                Line($"  * {d.Name}  {d.VersionText} → {d.NewVersionText}  ({d.SizeText})  [{d.Source}]");
                Line($"      {d.UpdateTitle}");
            }
        }

        string? downloadQuery = null;
        int downloadIndex = Array.FindIndex(args, a => a.Equals("--download", StringComparison.OrdinalIgnoreCase));
        if (downloadIndex >= 0 && args.Length > downloadIndex + 1)
            downloadQuery = args[downloadIndex + 1];

        if (downloadQuery is not null)
        {
            Line();
            Line($"Catalog download test for {downloadQuery}");
            var catalog = new CatalogService();
            var fake = new DeviceDriver
            {
                Name = downloadQuery,
                HardwareIds = [downloadQuery],
                Version = string.Empty
            };

            var found = await catalog.FindLatestAsync(fake);
            if (found is null)
            {
                Line("  No catalog package found.");
            }
            else
            {
                Line($"  Found    : {found.Title}");
                Line($"  Version  : {found.Version}  ({found.VersionDate:yyyy-MM-dd})");
                Line($"  Size     : {Fmt.Bytes(found.SizeBytes)}");
                Line($"  Class    : {found.DeviceClass}  Manufacturer: {found.Manufacturer}");

                var dir = Path.Combine(Path.GetTempPath(), "TweakPal", "selftest-download");
                var download = await catalog.GetDownloadInfoAsync(found.UpdateId);
                Line($"  File     : {download.FileName}");
                Line($"  URL      : {download.Url}");
                Line("  Downloading…");

                var packagePath = await catalog.DownloadAsync(download, dir,
                    new Progress<double>(p =>
                    {
                        if (!Console.IsOutputRedirected) Console.Write($"\r  Downloading {p:P0}     ");
                    }));

                Line();
                Line($"  Saved    : {packagePath} ({Fmt.Bytes(new FileInfo(packagePath).Length)})");

                var extracted = CatalogService.Extract(packagePath, dir);
                Line($"  INF      : {extracted.InfPath}");
            }
        }

        bool runCleanerTest = args.Any(a => a.Equals("--cleantest", StringComparison.OrdinalIgnoreCase));
        if (runCleanerTest) await RunCleanerTestAsync(Line);

        bool runToolsTest = args.Any(a => a.Equals("--toolstest", StringComparison.OrdinalIgnoreCase));
        if (runToolsTest) await RunToolsTestAsync(Line);

        bool runUpdateTest = args.Any(a => a.Equals("--updatetest", StringComparison.OrdinalIgnoreCase));
        if (runUpdateTest) await RunUpdateTestAsync(Line);

        var reportPath = Path.Combine(Path.GetTempPath(), "tweakpal-selftest.txt");
        try { File.WriteAllText(reportPath, log.ToString()); } catch { /* ignore */ }
        Line();
        Line($"Report written to {reportPath}");

        return 0;
    }

    private static async Task RunCleanerTestAsync(Action<string> line)
    {
        line(string.Empty);
        line("Cleaner categories (read-only scan):");
        var service = new CleanerService();
        var categories = service.CreateCategories().ToList();
        var scan = await service.ScanAsync(categories, null, CancellationToken.None);

        foreach (var category in categories)
        {
            if (scan.Measurements.TryGetValue(category.Id, out var measurement))
                category.Measure(measurement.Bytes, measurement.Files);
        }

        foreach (var category in categories)
            line($"  {category.Name,-28} {category.SizeText,10}  {category.CountText}");

        line($"  TOTAL: {Fmt.Bytes(scan.TotalBytes)} in {scan.TotalItems:N0} items ({scan.Duration.TotalSeconds:0.0}s)");

        line(string.Empty);
        line("Cleaner synthetic deletion test:");
        var root = Path.Combine(Path.GetTempPath(), $"wh-clean-selftest-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "sub", "nested"));
            File.WriteAllBytes(Path.Combine(root, "a.tmp"), new byte[100]);
            File.WriteAllBytes(Path.Combine(root, "sub", "b.log"), new byte[200]);
            File.WriteAllBytes(Path.Combine(root, "sub", "nested", "c.bin"), new byte[300]);

            var category = new CleanCategory("test", "Synthetic test", "Self-test", "Test", "\uE74D",
                CleanKind.Files, root);

            var testScan = await service.ScanAsync([category], null, CancellationToken.None);
            var report = await service.CleanAsync([category], null, CancellationToken.None);

            bool ok = testScan.TotalItems == 3 && testScan.TotalBytes == 600
                      && report.DeletedItems == 3 && report.FreedBytes == 600
                      && !File.Exists(Path.Combine(root, "a.tmp"))
                      && !Directory.Exists(Path.Combine(root, "sub", "nested"));

            line($"  scanned: {testScan.TotalItems} files / {testScan.TotalBytes} B");
            line($"  deleted: {report.DeletedItems} files / {report.FreedBytes} B");
            line($"  result : {(ok ? "PASS" : "FAIL")}");
        }
        catch (Exception ex)
        {
            line($"  FAIL: {ex.Message}");
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { /* ignore */ }
        }

        var excludeRoot = Path.Combine(Path.GetTempPath(), $"tweakpal-exclude-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(excludeRoot);
            File.WriteAllBytes(Path.Combine(excludeRoot, "keep.tmp"), new byte[123]);
            var category = new CleanCategory("exclude", "Excluded test", "Self-test", "Test", "\uE74D",
                CleanKind.Files, excludeRoot);
            var excludedService = new CleanerService([excludeRoot]);
            var excludedScan = await excludedService.ScanAsync([category], null, CancellationToken.None);
            line($"  exclusions      : {Fmt.Bytes(excludedScan.TotalBytes)} / {excludedScan.TotalItems} => " +
                 $"{(excludedScan.TotalBytes == 0 && excludedScan.TotalItems == 0 ? "PASS" : "FAIL")}");        }
        catch (Exception ex)
        {
            line($"  exclusions      : FAIL ({ex.Message})");
        }
        finally
        {
            try { Directory.Delete(excludeRoot, recursive: true); } catch { /* ignore */ }
        }
    }

    private static async Task RunToolsTestAsync(Action<string> line)
    {
        line(string.Empty);
        line("Tools self-test:");

        try
        {
            var startup = new StartupService();
            var entries = startup.Enumerate();
            line($"  startup entries : {entries.Count} ({entries.Count(e => e.IsEnabled)} enabled)");

            string testName = "TweakPal SelfTest " + Guid.NewGuid().ToString("N")[..6];
            bool toggleOk = false;

            using (var run = Registry.CurrentUser.CreateSubKey(
                       @"Software\Microsoft\Windows\CurrentVersion\Run", writable: true))
            {
                run.SetValue(testName, "notepad.exe");
            }

            try
            {
                var created = startup.Enumerate().FirstOrDefault(e =>
                    e.Kind == StartupKind.HkcuRun && e.Name == testName);

                if (created is not null)
                {
                    toggleOk = startup.SetEnabled(created, false, out var disableError) && !created.IsEnabled;

                    var disabled = startup.Enumerate().FirstOrDefault(e =>
                        e.Kind == StartupKind.HkcuRun && e.Name == testName && !e.IsEnabled);

                    if (disabled is not null)
                        toggleOk &= startup.SetEnabled(disabled, true, out var enableError);

                    using var check = Registry.CurrentUser.OpenSubKey(
                        @"Software\Microsoft\Windows\CurrentVersion\Run");
                    toggleOk &= check?.GetValue(testName) as string == "notepad.exe";
                }
            }
            finally
            {
                using var cleanup = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
                cleanup?.DeleteValue(testName, throwOnMissingValue: false);

                using var store = Registry.CurrentUser.OpenSubKey(
                    @"Software\TweakPal\DisabledStartup", writable: true);
                store?.DeleteValue($"Run|{testName}", throwOnMissingValue: false);
            }

            line($"  startup toggle  : {(toggleOk ? "PASS" : "FAIL")}");

            var programs = new UninstallService().Enumerate();
            var uninstallService = new UninstallService();
            int silentApps = programs.Count(p => uninstallService.GetSilentUninstall(p).Supported);
            line($"  installed apps  : {programs.Count} (sample: {(programs.Count > 0 ? programs[0].Name : "none")}), " +
                 $"{silentApps} support silent uninstall");

            var fakeProgram = new InstalledProgram
            {
                Name = "TweakPal Silent Test",
                UninstallString = "exit 0",
                QuietUninstallString = "exit 0"
            };
            var silentRun = await uninstallService.RunSilentAsync(fakeProgram);
            line($"  silent runner   : {(silentRun.Success ? "PASS" : $"FAIL ({silentRun.Message})")}");

            var performance = new PerformanceService();
            performance.GetSnapshot();
            await Task.Delay(1100);
            var snapshot = performance.GetSnapshot();
            line($"  performance     : CPU {snapshot.CpuPercent:0.0}% · RAM {snapshot.MemoryPercent:0.0}% · " +
                 $"disk free {snapshot.DiskFreePercent:0.0}% · {snapshot.Processes.Count} processes");

            var pinDevice = new DeviceDriver
            {
                Name = "TweakPal pin test",
                HardwareIds = ["TEST\\PIN"],
                Version = "1.0"
            };
            pinDevice.ApplyUpdate("2.0", null, UpdateSource.Catalog, "test", "test", "", "", "", 0);
            bool pinOk = pinDevice.HasUpdate;
            pinDevice.SetPinned(true);
            pinOk &= !pinDevice.HasUpdate && pinDevice.IsPinned;
            pinDevice.SetPinned(false);
            pinOk &= pinDevice.HasUpdate;
            line($"  driver pin      : {(pinOk ? "PASS" : "FAIL")}");

            var storageRoot = Path.Combine(Path.GetTempPath(), $"tweakpal-tools-{Guid.NewGuid():N}");
            try
            {
                Directory.CreateDirectory(Path.Combine(storageRoot, "alpha"));
                Directory.CreateDirectory(Path.Combine(storageRoot, "beta"));
                var payload = new byte[1_500_000];
                Random.Shared.NextBytes(payload);

                File.WriteAllBytes(Path.Combine(storageRoot, "alpha", "one.bin"), payload);
                File.WriteAllBytes(Path.Combine(storageRoot, "beta", "one-copy.bin"), payload);
                File.WriteAllBytes(Path.Combine(storageRoot, "alpha", "small.txt"), new byte[1000]);

                var storage = new StorageService();
                var folders = await storage.AnalyzeFoldersAsync(storageRoot, null, CancellationToken.None);
                var large = await storage.FindLargeFilesAsync(storageRoot, 1024, 10, null);
                var duplicates = await storage.FindDuplicatesAsync(storageRoot, 1024, 10, null);

                bool storageOk = folders.Folders.Count == 2
                                 && large.Count == 2
                                 && duplicates.Count == 1
                                 && duplicates[0].Files.Count == 2;

                line($"  storage scan    : {Fmt.Bytes(folders.TotalBytes)} · large {large.Count} · " +
                     $"duplicate groups {duplicates.Count} => {(storageOk ? "PASS" : "FAIL")}");
            }
            finally
            {
                try { Directory.Delete(storageRoot, recursive: true); } catch { /* ignore */ }
            }

            var health = new HealthService().Compute(59, 4, 5_000_000_000, 10,
                1_200_000_000_000, 2_000_000_000_000);
            line($"  health score    : {health.Score}/100 ({health.Label})");

            var winget = new WingetService();
            string sampleHeader = "Name" + new string(' ', 57) + "Id" + new string(' ', 33) +
                                  "Version" + new string(' ', 17) + "Available" + new string(' ', 15) + "Source";
            string sampleRow(string name, string id, string version, string available, string source)
                => name.PadRight(61) + id.PadRight(35) + version.PadRight(24) + available.PadRight(24) + source;

            string sampleTable = sampleHeader + "\n" +
                                 new string('-', 150) + "\n" +
                                 sampleRow("Git", "Git.Git", "2.54.0", "2.56.1", "winget") + "\n" +
                                 sampleRow("Example App", "Example.App", "1.0", "2.0", "msstore") + "\n" +
                                 "2 upgrades available.\n";

            var parsed = WingetService.ParseUpdates(sampleTable);
            bool parserOk = parsed.Count == 2
                            && parsed[0].Id == "Git.Git"
                            && parsed[0].AvailableVersion == "2.56.1"
                            && parsed[0].Source == "winget"
                            && parsed[1].Id == "Example.App"
                            && parsed[1].Source == "msstore";
            line($"  winget parser   : {parsed.Count} rows => {(parserOk ? "PASS" : "FAIL")}");

            var wingetScan = await winget.GetUpdatesAsync();
            bool wingetOk = !wingetScan.Available
                            || wingetScan.Updates.All(u => u.Id.Length > 0 && u.AvailableVersion.Length > 0);
            line($"  winget updates  : available={wingetScan.Available}, version={wingetScan.Version}, " +
                 $"count={wingetScan.Updates.Count} => {(wingetOk ? "PASS" : "FAIL")} ({wingetScan.Message})");

            var restore = new RestoreService();
            const string restoreSample = """
                {"Points":[{"SequenceNumber":42,"Description":"TweakPal test","CreationTime":"2026-11-28T13:24:00.0000000+00:00","RestorePointType":12}],"ShadowUsedBytes":1000,"ShadowMaxBytes":2000}
                """;
            var parsedRestore = RestoreService.ParseSnapshot(restoreSample);
            bool restoreParserOk = parsedRestore.Points.Count == 1
                                   && parsedRestore.Points[0].SequenceNumber == 42
                                   && parsedRestore.Points[0].RestorePointType == 12
                                   && parsedRestore.Points[0].Description == "TweakPal test"
                                   && parsedRestore.ShadowUsedBytes == 1000;
            line($"  restore parser  : {parsedRestore.Points.Count} row(s) => " +
                 $"{(restoreParserOk ? "PASS" : "FAIL")}");

            var helperJson = JsonSerializer.Serialize(new RestoreHelperResult(true, "ok", parsedRestore));
            var helperBack = JsonSerializer.Deserialize<RestoreHelperResult>(helperJson, CaseInsensitiveJson);
            bool helperOk = helperBack is { Success: true, Snapshot.Points.Count: 1 }
                            && helperBack.Snapshot.Points[0].SequenceNumber == 42;
            line($"  restore envelope: {(helperOk ? "PASS" : "FAIL")}");

            var restoreSnapshot = await restore.QueryAsync(allowElevation: false);
            bool restoreOk = restoreSnapshot.NeedsElevation || restoreSnapshot.Error is null;
            line($"  restore query   : points={restoreSnapshot.Points.Count}, " +
                 $"needsElevation={restoreSnapshot.NeedsElevation}, " +
                 $"error={restoreSnapshot.Error ?? "none"} => {(restoreOk ? "PASS" : "FAIL")}");

            var hardware = await new HardwareService().GetSnapshotAsync();
            bool hardwareOk = hardware.Error is null && hardware.Disks.Count > 0 && hardware.Volumes.Count > 0;
            var warningVolumes = hardware.Volumes.Where(v => v.IsWarning)
                .Select(v => $"{v.DriveLetter}:{(v.StatusText.Length > 0 ? v.StatusText : "Warning")}")
                .ToList();
            line($"  hardware        : disks={hardware.Disks.Count}, volumes={hardware.Volumes.Count}, " +
                 $"warnings={(warningVolumes.Count > 0 ? string.Join(", ", warningVolumes) : "none")}, " +
                 $"battery={hardware.Battery.Present}, error={hardware.Error ?? "none"} => " +
                 $"{(hardwareOk ? "PASS" : "FAIL")}");

            var leftovers = await new LeftoversService().ScanAsync("TweakPalLeftoverTest");
            var autoruns = await new AutorunsService().GetItemsAsync();
            line($"  leftovers       : {leftovers.Count} matches => {(leftovers.Count == 0 ? "PASS" : "FAIL")}");
            line($"  autoruns        : {autoruns.Count} items => {(autoruns.Count > 0 ? "PASS" : "FAIL")}");

            var testTaskName = "TweakPal SelfTest " + Guid.NewGuid().ToString("N")[..6];
            var scheduler = new ScheduledTaskService(testTaskName);
            var executable = Environment.ProcessPath ?? Path.Combine(Environment.SystemDirectory, "notepad.exe");
            var taskCreated = scheduler.Create(executable);
            bool taskOk = taskCreated.Ok && scheduler.IsInstalled();
            var removed = scheduler.Delete();
            line($"  scheduled task  : " +
                 $"{(taskOk && removed.Ok ? "PASS" : $"FAIL ({taskCreated.Message} / {removed.Message})")}");
        }
        catch (Exception ex)
        {
            line($"  Tools self-test failed: {ex.Message}");
        }
    }

    private static async Task RunUpdateTestAsync(Action<string> line)
    {
        line(string.Empty);
        line("Self-updater test:");

        var root = Path.Combine(Path.GetTempPath(), $"tweakpal-update-{Guid.NewGuid():N}");
        try
        {
            bool versionOk = Environment.ProcessPath is { } exePath
                             && UpdateService.TryReadFileVersion(exePath, out var exeVersion)
                             && exeVersion == UpdateService.NormalizeVersion(AppInfo.Version);
            line($"  version read    : {(versionOk ? "PASS" : "FAIL")}");

            var payload = Path.Combine(root, "payload");
            var downloads = Path.Combine(root, "downloads");
            Directory.CreateDirectory(payload);
            Directory.CreateDirectory(downloads);
            await File.WriteAllTextAsync(Path.Combine(payload, "TweakPal.exe"), "synthetic update payload");

            var zipPath = Path.Combine(root, "package.zip");
            ZipFile.CreateFromDirectory(payload, zipPath);

            string hash;
            await using (var stream = File.OpenRead(zipPath))
                hash = Convert.ToHexString(await SHA256.HashDataAsync(stream));

            var manifestPath = Path.Combine(root, "update.json");
            await File.WriteAllTextAsync(manifestPath, JsonSerializer.Serialize(new
            {
                version = "999.0.0",
                url = "package.zip",
                sha256 = hash,
                notes = "Self-test update"
            }));

            var service = new UpdateService();
            var check = await service.CheckAsync(manifestPath);
            bool checkOk = check.Success && check.Update is not null &&
                           check.Update.VersionText == "999.0.0";
            line($"  check           : {(checkOk ? "PASS" : $"FAIL ({check.Message})")}");

            if (check.Update is null) return;

            var download = await service.DownloadAsync(check.Update, downloads);
            bool downloadOk = download.Success && download.PackagePath is not null &&
                              File.Exists(download.PackagePath);
            line($"  download+sha256 : {(downloadOk ? "PASS" : $"FAIL ({download.Message})")}");

            if (download.PackagePath is null) return;

            var staged = await service.StageAsync(download.PackagePath);
            bool stageOk = staged is not null && File.Exists(staged.ExecutablePath);
            line($"  extract+stage   : {(stageOk ? "PASS" : "FAIL")}");

            await File.WriteAllTextAsync(Path.Combine(root, "old.json"), JsonSerializer.Serialize(new
            {
                version = "0.0.1",
                url = "package.zip",
                sha256 = hash,
                notes = "Older"
            }));

            var old = await service.CheckAsync(Path.Combine(root, "old.json"));
            line($"  up-to-date      : {(old.Success && old.Update is null ? "PASS" : "FAIL")}");
        }
        catch (Exception ex)
        {
            line($"  FAIL: {ex.Message}");
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { /* ignore */ }
        }
    }
}
