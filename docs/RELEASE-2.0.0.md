# TweakPal 2.0.0

TweakPal is a free Windows maintenance suite for drivers, storage, security, repair and cleanup.

## Highlights

- Driver updates with catalog/Windows Update lookup, **pin/unpin** and full driver-store backups.
- Storage: folder analysis, large-file/duplicate cleanup to the Recycle Bin, disk health, **volume repair** and **Optimize**.
- Security: Defender, firewall, BitLocker, TPM, Secure Boot and Windows Update status.
- System repair: guided **SFC** and **DISM**.
- Tools: startup, programs, winget updates, battery, performance actions, restore points, network repair, leftovers, autoruns and system repair.
- Cleaner with folder **exclusions** and Recycle Bin opt-in.
- 13 themes including **High Contrast**, tray icon, diagnostic HTML/JSON reports and keyboard shortcuts.
- Per-user installer and self-contained portable build.

## Downloads

- **Installer (recommended):** `TweakPal-2.0.0-setup.exe` — per-user, no administrator rights required, installs to `%LOCALAPPDATA%\Programs\TweakPal`, includes an uninstaller.
- **Portable:** `TweakPal-2.0.0-portable-win-x64.zip` — extract and run `TweakPal.exe`; includes the .NET runtime.
- **Checksums:** `SHA256SUMS.txt`.

## Requirements

- Windows 10 1809+ or Windows 11, x64.
- Windows 10/11 with winget for the Updates tool.
- Administrator approval only for operations that need it: driver installs/backups, SFC/DISM, disk repair, disk optimize, network resets and System Restore.

## Note

The binaries are currently **unsigned**, so Windows SmartScreen may warn. Verify the SHA-256 checksums above before running.

TweakPal is free to use under the **TweakPal Freeware License** (`LICENSE.txt`).
