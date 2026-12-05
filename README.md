# TweakPal

TweakPal is a Windows maintenance suite: **driver updates and pinning**, **software updates via winget**, **self-updates**, **system inventory**, **junk cleaning with exclusions**, **startup control**, **program management**, **uninstall leftovers**, **storage analysis**, **physical disk health**, **volume repair**, **disk optimization**, **battery health**, **security posture**, **system file repair**, **autoruns audit**, **network repair**, **live performance with process actions**, **System Restore points**, **driver backups/history**, **diagnostic reports** and **scheduled maintenance** — with **13 built-in color themes** and a tray icon — in one desktop app built with C# / WPF on .NET 10.

[Changelog](CHANGELOG.md) · [Privacy](PRIVACY.md) · [License](LICENSE.txt) · [Publishing checklist](docs/PUBLISHING.md)

![Overview](docs/screenshots/overview.png)

## Themes

TweakPal ships with 13 palettes: **Ocean, Midnight, Graphite, Forest, Ember, Violet, Crimson, Nord, Solar, Rose, Cyber, Slate and High Contrast**. Pick one in **Settings → Appearance**; it applies instantly and is saved to `settings.json`. The saved theme is applied **before the main window is created**, so relaunches open directly in your theme with no default-color flash.

All interface body and status text is rendered in **white** for maximum contrast. Primary action buttons keep dark labels because they sit on the bright accent gradient. Themes still change the surfaces, accent colours, icons, progress bars and status-chip backgrounds.

![Violet theme](docs/screenshots/theme-violet.png)

## What's inside

### Health dashboard
- **PC Health** score (0–100) combines outstanding driver updates, measured junk, enabled startup entries, free disk space, volume health and security warnings.
- Drives that Windows flags for repair (for example, **Full Repair Needed** or an unhealthy volume) appear directly in PC Health with a red alert that opens the repair dialog for that drive.
- Security warnings from Defender, firewall, encryption, TPM, Secure Boot and Windows Update also lower the score and appear in **Tools → Security**.
- Overview is a full dashboard: PC Health, driver/software/junk/startup/storage stats, System information, and shortcuts to every tool.

### Driver updates
- Enumerates the live PnP device tree via `CfgMgr32` (driver version, date, provider, INF, hardware IDs).
- Checks **Windows Update** and the **Microsoft Update Catalog** by hardware ID.
- Compares dotted versions numerically; downloads the CAT/ CAB, verifies **SHA-256**, expands it, selects the INF matching the target hardware, and installs through one UAC prompt with `pnputil`.
- **Pin** any update to ignore that exact version on future scans. **Unpin** restores it without rescanning.
- Optional **System Restore point** and **driver store backup**; the **Backup & history** tab keeps full-store backups and a rollback trail.

### Cleaner
- Real scan of temp files, Windows temp, thumbnails, error reports, crash dumps and recent shortcuts, plus Chrome, Edge, Brave, Firefox, Discord, Teams, Slack and VS Code caches.
- Per-category sizes/counts before deleting; **Recycle Bin is never pre-selected** because emptying it is permanent.
- **Exclusions** lets you protect specific folders (and their subfolders) from every scan and cleanup.
- Locked files are skipped and reported. Documents, downloads, browser history, logins and bookmarks are untouched.

### Storage
- **Analyze** — folder-size breakdown, files over 100 MB, and duplicate detection (size + SHA-256) for a chosen drive or folder. Top-level folders are measured in parallel, so large drives finish several times faster. Large files can be deleted to the **Recycle Bin**; duplicate groups offer **Keep newest**.
- **Disks** — physical disk health from the Storage stack (media, bus, size, health/operational status) and volume usage. Each physical disk shows the drive letters of its mounted volumes (for example **M:**), so you can tell which volume lives on it. Healthy volumes have **Optimize** (TRIM on SSD / defrag on HDD); SMART temperature/wear/power-on-hours/error counters are read only when you press **Read SMART (admin)**.
- **Repair** — its own Storage section lists every volume Windows has flagged for repair, with the reason (such as **Full Repair Needed**). **Repair drive** runs a read-only check first and asks you to **Accept** or **Decline** before `chkdsk /f /x` changes anything (optional `/r` bad-sector scan). The system drive is scheduled for the next restart instead of being dismounted. The section rechecks volume status when opened and has a **Refresh** button.
- Volume bars are teal when healthy, amber at 90% used, and red at 95% used or when Windows reports a health/repair warning (shown as text such as **Full Repair Needed**).
- Storage has its own sidebar page with **Analyze**, **Disks** and **Repair** sections.

| Analyze | Disks |
| --- | --- |
| ![Storage](docs/screenshots/storage.png) | ![Disks](docs/screenshots/storage-disks.png) |

| Repair | Repair confirmation |
| --- | --- |
| ![Repair](docs/screenshots/storage-repair.png) | ![Repair confirmation](docs/screenshots/drive-repair-confirm.png) |

![Repair dialog](docs/screenshots/drive-repair.png)

### Tools

| Startup | Programs |
| --- | --- |
| ![Startup](docs/screenshots/tools-startup.png) | ![Programs](docs/screenshots/tools-programs.png) |

- **Startup** — manage `HKCU` Run/RunOnce values and the per-user Startup folder. Disabled entries are moved to a TweakPal store and can be re-enabled. All-users entries are shown read-only with an **Admin** badge.
- **Programs** — installed software from the 32/64-bit and per-user uninstall registry, with search and an uninstall chooser: **Automatic** (vendor quiet command, MSI, Inno Setup or NSIS silent uninstall) or **Manual** (the vendor's own uninstaller window).

  ![Uninstall chooser](docs/screenshots/uninstall-dialog.png)

| Updates | Restore |
| --- | --- |
| ![Updates](docs/screenshots/tools-updates.png) | ![Restore](docs/screenshots/tools-restore.png) |

- **Updates** — reads `winget upgrade --include-unknown`, shows current → available versions, and updates selected or all packages. A separate **Update all (admin)** path runs winget elevated for installers that need machine-wide rights.
- **Restore** — lists Windows System Restore points, creates one on demand, deletes individual points, enables System Protection, and starts a selected restore. The list needs administrator approval because Windows hides it from standard users.

  ![Create restore point](docs/screenshots/restore-point-dialog.png)

| Performance | Battery |
| --- | --- |
| ![Performance](docs/screenshots/tools-performance.png) | ![Battery](docs/screenshots/tools-battery.png) |

- **Performance** — live CPU, memory, disk-free and network counters plus the top processes, sampled once per second. No kernel driver. Each process has **End** and **Open** actions with confirmation.
- **Battery** — laptop battery design/full capacity, health, charge and cycle count, plus **Battery report** (Windows `powercfg`) and power settings. Desktops show a clear “no battery detected” state.

| Security | Network |
| --- | --- |
| ![Security](docs/screenshots/tools-security.png) | ![Network](docs/screenshots/tools-network.png) |

- **Security** — reads Defender real-time protection, firewall profiles, BitLocker, TPM, Secure Boot and Windows Update service state. Warnings feed the PC Health score. Buttons open Windows Security and Windows Update.
- **Network** — adapter names, status, speed, MAC, IPv4 and DNS, plus the default gateway and active network profile. Whitelisted repairs: flush DNS, renew DHCP, reset Winsock and reset TCP/IP.

| System repair | Leftovers |
| --- | --- |
| ![System repair](docs/screenshots/tools-system-repair.png) | ![Leftovers](docs/screenshots/tools-leftovers.png) |

- **System repair** — guided `sfc /scannow` and `DISM /Online /Cleanup-Image /RestoreHealth` with administrator approval and a live log.
- **Leftovers** — searches Program Files, AppData, ProgramData and registry roots for a program/publisher name after uninstall. Folder matches can be opened or moved to the Recycle Bin; registry matches are read-only.

| Autoruns |
| --- |
| ![Autoruns](docs/screenshots/tools-autoruns.png) |

- **Autoruns** — read-only audit of services, scheduled tasks, auto-start drivers and Explorer context-menu handlers, with filters and shortcuts to Services / Task Scheduler.

### Tray icon and reports
- TweakPal adds a tray icon with **Open**, **Scan drivers**, **Run maintenance** and **Exit**.
- **Settings → Diagnostic report** exports an HTML or JSON snapshot of system info, health, drivers, updates, programs, volumes, security and backups.

![Diagnostic report](docs/screenshots/settings-diagnostics.png)

### Keyboard and accessibility
- **F5** scans drivers.
- **Ctrl+1…6** jumps to Overview, Drivers, Cleaner, Storage, Tools and Settings.
- Navigation items expose accessible names; the **High Contrast** theme uses black surfaces, white text and a yellow accent.

### Driver backup and history
- Open **Drivers → Backup & history**.
- Export the driver store with `pnputil /export-driver`, restore it, or delete old backups.
- Every driver install attempt is recorded in **History** (device, old → new version, result, message). Use a driver backup to roll back.

| Backups | History |
| --- | --- |
| ![Backup](docs/screenshots/drivers-backup.png) | ![History](docs/screenshots/backup-history.png) |

### Scheduled maintenance
- Settings can create a per-user **weekly task** (Sundays at 12:00) that runs `TweakPal.exe --maintenance`.
- The headless scan checks drivers and junk and writes `maintenance-report.txt` to the log folder. **It does not install or delete anything.**
- “Scan now” runs the same scan immediately.

### TweakPal self-updates
- **Settings → App updates** accepts a JSON feed URL. The default feed is:
  `https://github.com/3amlatte/TweakPal/releases/latest/download/update.json`
- **Check for TweakPal updates on startup** is off by default. **Install updates automatically** is also off; otherwise TweakPal shows a prompt first.
- The updater downloads a portable update zip, verifies its **SHA-256**, extracts it, then a small PowerShell helper closes TweakPal, copies the new files and restarts it.
- The app folder must be writable by the current user; the per-user installer satisfies this. Otherwise apply the update manually.
- Every tagged release publishes `update.json`, `TweakPal-update.zip`, the portable zip, the installer and `SHA256SUMS.txt`. The feed uses a relative `TweakPal-update.zip` URL so existing installs always follow the latest release.
- Releases are built by `.github/workflows/release.yml` when a `v*` tag is pushed. The workflow verifies the tag matches `TweakPal.csproj`, builds both artifacts, generates the feed/checksums and publishes the GitHub release.
- Feed format: `docs/update-feed.example.json`. Build a local package with `TweakPal.exe --package-update <folder>`.

  ![Update available](docs/screenshots/update-dialog.png)

  ![App update settings](docs/screenshots/settings-updates.png)

| Cleaner | Settings |
| --- | --- |
| ![Cleaner](docs/screenshots/cleaner.png) | ![Settings](docs/screenshots/settings.png) |

## Requirements

- Windows 10 or 11 (x64 or ARM64). Tested on Windows 11 25H2.
- [.NET 10 SDK](https://dotnet.microsoft.com/) to build; .NET 10 Desktop Runtime to run.
- **App Installer / winget** for the Updates tab (included with current Windows 11; update it from the Microsoft Store if `winget` is missing).
- Internet for Windows Update, Update Catalog and winget lookups.
- Administrator approval for driver installs, driver backups, System Restore changes and SMART counters.

## Build and run

```powershell
cd D:\Documents\Projects\TweakPal

dotnet build -c Release

.\bin\Release\net10.0-windows\TweakPal.exe
```

Driver scanning is **off by default** and only starts when you press **Scan now** (or F5). Enable **Scan for updates on startup** in **Settings** if you want TweakPal to check automatically on launch.

### Portable release

A self-contained single-file build needs no .NET runtime on the target PC:

```powershell
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -o publish\win-x64
```

Or publish framework-dependent (about 1 MB, requires the .NET 10 Desktop Runtime):

```powershell
dotnet publish -c Release -r win-x64 --self-contained false -o publish\win-x64-framework
```

### Installer

The Inno Setup script produces a **per-user** installer that needs no administrator rights:

```powershell
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" installer\TweakPal.iss
```

It installs to `%LOCALAPPDATA%\Programs\TweakPal`, creates Start Menu/optional desktop shortcuts and includes an uninstaller. Settings, backups, logs and driver history stay in `%APPDATA%`/`%LOCALAPPDATA%` if you uninstall.

Release artifacts are written under `publish\`:

- `TweakPal-2.0.0-portable-win-x64.zip`
- `installer\TweakPal-2.0.0-setup.exe`
- `SHA256SUMS.txt`
- `win-x64\TweakPal.exe`

See [docs/PUBLISHING.md](docs/PUBLISHING.md) for signing, installer, runtime and safety checks.

## Command line

| Command | Purpose |
| --- | --- |
| `TweakPal.exe` | Normal UI. |
| `TweakPal.exe --selftest` | Headless report: OS, devices, drivers, Windows Update. |
| `TweakPal.exe --selftest --deep` | Adds catalog lookups and detected updates. |
| `TweakPal.exe --selftest --cleantest` | Read-only cleaner scan + synthetic delete test. |
| `TweakPal.exe --selftest --toolstest` | Tests startup toggling, program enumeration, performance, storage/duplicates, winget parsing/listing, restore access handling, hardware health, and scheduled-task create/delete. |
| `TweakPal.exe --selftest --download "PCI\VEN_10EC&DEV_8125"` | Catalog download/extract test; never installs. |
| `TweakPal.exe --maintenance` | Headless driver + junk scan used by the scheduled task. |
| `TweakPal.exe --restore-list <file>` | Internal elevated helper: writes the System Restore snapshot as JSON. |
| `TweakPal.exe --restore-create <base64> <file>` | Internal elevated helper: creates a restore point and returns the updated list. |
| `TweakPal.exe --restore-delete <seq> <file>` | Internal elevated helper: deletes one restore point. |
| `TweakPal.exe --restore-apply <seq> <file>` | Internal elevated helper: starts System Restore to a point. |
| `TweakPal.exe --restore-enable <file>` | Internal elevated helper: enables System Protection for the system drive. |
| `TweakPal.exe --hardware-json <file>` | Internal elevated helper: writes disk/volume/battery JSON for SMART counters. |
| `TweakPal.exe --repair-volume <letter> <check\|repair> <log> <root>` | Internal elevated helper: runs `chkdsk` for the Repair section. |
| `TweakPal.exe --run-tool <tool> <arg> <log> <root>` | Internal elevated helper: SFC, DISM, defrag, DNS/Winsock/TCP repairs. |
| `TweakPal.exe --package-update <folder> [--url <base>] [--notes <text>]` | Builds `TweakPal-<version>.zip` and `update.json` for the self-updater. |
| `TweakPal.exe --set-theme <id>` | Saves a theme id (`ocean`, `midnight`, `graphite`, `forest`, `ember`, `violet`, `crimson`, `nord`, `solar`, `rose`, `cyber`, `slate`, `contrast`). |
| `TweakPal.exe --render <folder>` | Dev-only screenshots. |
| `TweakPal.exe --apply-plan <plan.json>` | Internal elevated helper; launched automatically. |

## How it works

1. `DeviceScanner` reads live devices and driver properties; `WindowsUpdateService` and `CatalogService` find newer packages.
2. On **Update**, TweakPal downloads and verifies CABs, writes an elevation plan and installs with `pnputil`; status streams back through a JSON file.
3. `CleanerService` measures explicit temp/cache roots, skips its own temp folder, and deletes only after confirmation.
4. `StartupService` moves HKCU entries between the Run keys and a TweakPal store; `UninstallService` reads uninstall registry entries; `StorageService` walks folders for sizes, large files and duplicate hashes.
5. `WingetService` parses the fixed-width `winget upgrade` table and runs silent per-package upgrades or an elevated `winget upgrade --all`; `HardwareService` reads the Storage stack and battery WMI classes; `RestoreService` uses `srclient` and WMI for restore points.
6. `HealthService` scores the four maintenance areas; `ScheduledTaskService` manages the weekly scan task via `schtasks`.

## Project layout

```
TweakPal/
├─ App.xaml(.cs)             Resources, CLI modes, error logging
├─ MainWindow.xaml(.cs)      Custom chrome, sidebar, update overlay
├─ Controls/ScanGauge.cs
├─ Infrastructure/           MVVM base, commands, logging, formatting
├─ Interop/                  CfgMgr32, native memory/OS/restore-point APIs
├─ Models/                   Devices, cleaner, tools, plans, health
├─ Services/
│  ├─ DeviceScanner / HardwareInfo
│  ├─ WindowsUpdateService / CatalogService / ScanService
│  ├─ CleanerService
│  ├─ StartupService / UninstallService
│  ├─ WingetService / HardwareService / RestoreService
│  ├─ StorageService / PerformanceService
│  ├─ SecurityService / ElevatedToolService
│  ├─ AutorunsService / LeftoversService / NetworkService
│  ├─ FileOperationsService / ReportService / TrayIconService
│  ├─ HealthService / DriverHistoryService
│  ├─ ScheduledTaskService / MaintenanceRunner
│  ├─ UpdateService / UpdatePackager
│  ├─ ThemeService / ThemeCatalog
│  ├─ ApplyPlanRunner / ElevationService / DriverInstaller / BackupService
│  └─ SelfTest / RenderTool
├─ Themes/                   Colors and control styles
├─ ViewModels/               Overview, Drivers, Cleaner, Tools, Backup, Settings and tool pages
└─ Views/                    One view per page, tool tab and dialog
```

## Data locations

- Logs and maintenance reports: `%LOCALAPPDATA%\TweakPal\logs`
- Driver backups: `%LOCALAPPDATA%\TweakPal\Backups`
- Driver history: `%LOCALAPPDATA%\TweakPal\driver-history.json`
- Disabled startup items: `%APPDATA%\TweakPal\StartupDisabled` and `HKCU\Software\TweakPal\DisabledStartup`
- Preferences: `%APPDATA%\TweakPal\settings.json` (includes the saved `ThemeId`)
- Temporary update packages: `%TEMP%\TweakPal` (deleted after use)

## Safety and limitations

- **Driver installs are real** and can break hardware. Keep the restore-point option enabled and back up drivers first.
- Only Microsoft-hosted driver packages are used; SHA-256 is verified and `pnputil` enforces signature checks.
- **Cleaning is permanent.** The Recycle Bin is opt-in. Only temp/cache roots are targeted; files in use are skipped. Use **Exclusions** to protect custom folders. A quarantine/undo store is not included in this release.
- Startup changes are limited to the current user and are reversible through the same screen. All-user entries, **Autoruns** services/tasks/drivers and shell handlers are read-only.
- Program removal asks every time whether to run a supported **silent** uninstall (vendor quiet command, MSI, Inno Setup or NSIS) or open the **manual** vendor uninstaller. Automatic removal is irreversible; choose Manual to review each step. Windows may still ask for administrator approval.
- Storage analysis can now **delete** large files and duplicate copies to the Recycle Bin after confirmation. **Optimize** is offered only on healthy volumes and runs TRIM or defrag. **Repair** never starts without a read-only check and an explicit **Accept**.
- **Security** and **System repair** are real Windows operations. Security checks are read-only; SFC/DISM require administrator approval and can take a long time. Do not close the PC while they run.
- **Leftovers** can move matching folders to the Recycle Bin after confirmation. Registry matches are informational only and are never deleted by TweakPal.
- **Driver pinning** stores a hardware-ID/version pair in `settings.json`; it only hides that exact version from future scans. It does not block Windows Update outside TweakPal.
- **Network repair** commands (flush DNS, renew DHCP, reset Winsock/TCP) require administrator approval; the resets ask for a restart.
- **Software updates use winget.** TweakPal runs the same silent installers winget would; review the list before updating. Automatic updates are irreversible, and some packages still prompt for administrator approval or a reboot.
- **System Restore is real.** Creating, deleting or applying a restore point needs administrator approval. Applying a restore restarts Windows and can undo changes made after that point. Deleting a point cannot be undone.
- Disk health and battery figures are advisory. SMART counters are hidden by Windows for standard users on many PCs; **Read SMART (admin)** re-queries them. `Get-Volume` warnings are shown as-is and may indicate a dirty file system.
- **TweakPal self-updates** download a zip, verify its SHA-256, copy the new files after the app exits, and restart it. The app folder must be writable. The default feed is the official GitHub release feed; you can replace it with a feed you control. HTTPS is strongly recommended.
- The scheduled task runs a scan only and reports to the log folder.
- The health score is advisory and weights drivers 35%, junk 25%, startup 15% and storage 25%; volume and security warnings then deduct points.
- GPU driver packages can exceed 700 MB and some drivers need a reboot. Catalog packages usually contain the driver only, not the vendor control panel.
- No telemetry, no background service, no automatic installs. A tray icon is shown while TweakPal runs, and the scheduled scan task is optional.

## Credits and disclaimers

TweakPal is **free to use** under the [TweakPal Freeware License](LICENSE.txt). The unmodified portable package and installer may be redistributed; selling TweakPal or reusing its source in another product is not permitted without written permission. If you want an open-source license such as MIT, choose one before publishing.

Independent project. Not affiliated with IObit (Driver Booster) or Piriform/Avast (CCleaner). “TweakPal” is an original name and codebase; no third-party UI assets are used.
