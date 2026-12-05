# TweakPal 2.0.1

TweakPal 2.0.1 wires the self-updater to the GitHub release feed and adds an automated release pipeline.

## What's new

- **GitHub self-update feed** — the default feed is now:
  `https://github.com/3amlatte/TweakPal/releases/latest/download/update.json`
  Use **Settings → App updates → Check now** to query it. Startup checks remain off by default.
- **GitHub Actions release workflow** — pushing a `v*` tag builds the self-contained portable zip, the per-user Inno Setup installer, the self-update package, `update.json` and SHA-256 checksums, then publishes a GitHub release.
- The installer version now follows the project version passed by the release pipeline.
- Settings migrated from older versions automatically receive the GitHub feed URL if their feed was empty.

## Downloads

- **Installer:** `TweakPal-2.0.1-setup.exe` — per-user, no administrator rights required.
- **Portable:** `TweakPal-2.0.1-portable-win-x64.zip` — self-contained, no .NET runtime needed.
- **Checksums:** `SHA256SUMS.txt`.

## Note

The binaries are currently unsigned, so SmartScreen may warn. Verify the SHA-256 checksums before running.

TweakPal is free to use under the **TweakPal Freeware License** (`LICENSE.txt`).
