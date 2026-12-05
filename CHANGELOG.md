# Changelog

## 2.0.1 — 2026-12-05

### Added
- Default self-update feed now points at the latest GitHub release (`update.json`).
- GitHub Actions release workflow: a `v*` tag builds the portable zip, installer, self-update package, feed and checksums, then publishes the release.
- Installer version is supplied by the release pipeline and matched to the project version.

### Changed
- Older settings with an empty update feed automatically receive the GitHub feed URL.
- Release notes, update feed and SHA-256 checksums are generated for every tagged release.

## 2.0.0 — 2026-12-05

### Added
- **Security** tool: Defender, firewall, BitLocker, TPM, Secure Boot and Windows Update status, with health-score integration.
- **System repair** tool: guided `sfc /scannow` and `DISM /Online /Cleanup-Image /RestoreHealth` with live output.
- **Autoruns** audit for services, scheduled tasks, auto-start drivers and Explorer context-menu handlers.
- **Network** tool: adapter/IP/DNS/gateway inventory plus flush DNS, renew DHCP, reset Winsock and reset TCP/IP.
- **Leftovers** search for leftover program folders and registry keys.
- **Cleaner exclusions** for folders that must never be scanned or deleted.
- **Disk Optimize** for healthy volumes: TRIM on SSD, defrag on HDD.
- Recycle Bin actions for large files and duplicate copies; **Keep newest** for duplicate groups.
- **Driver pinning**: ignore a specific driver version until unpinned.
- **Performance** process actions: End task and Open file location.
- Tray icon with quick actions.
- **Diagnostic report** export to HTML or JSON.
- **High Contrast** theme, keyboard shortcuts and accessible navigation names.

### Changed
- Battery moved from Storage to Tools.
- Backup & history moved under Drivers.
- Storage is now Analyze / Disks / Repair.
- Physical disks show the drive letters of their volumes.
- Health score now includes volume and security warnings.

### Packaging
- Added the TweakPal Freeware License (`LICENSE.txt`), privacy statement and publishing checklist.
- Added a self-contained portable zip and a per-user Inno Setup installer.
- Added SHA-256 checksums for release artifacts.

### Fixed
- Repair section rechecks volume status when opened, avoiding stale “no repair needed” results.
- Volume repair requires a read-only check and an explicit Accept/Decline before changes.
- Settings lists/dictionaries are normalized when loaded from older settings files.
- Single-instance guard prevents two normal TweakPal windows from running together.

## 1.13.0 — 2026-12-05
- Backup & history moved under Drivers.
- Storage split into Analyze, Disks and Repair.
- Battery moved under Tools.
- Physical disks display mounted drive letters.
- Grouped low-level maintenance commands behind a shared elevated helper.

## 1.11.1 — 2026-12-04
- Repair section refreshes volume state on open.
- Empty Repair state reports how many volumes were checked.

## 1.10.0 — 2026-12-04
- Added the drive repair dialog with read-only check, Accept/Decline confirmation and background-safe `chkdsk`.

## 1.9.x
- Split Disks and Battery, added volume repair, faster storage scans, PC Health volume warnings and drive-letter mapping.
