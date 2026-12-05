# Publishing checklist

## Before the build

- [x] Freeware license added (`LICENSE.txt`); change it if you prefer MIT/Apache-2.0.
- [x] Public privacy statement added (`PRIVACY.md`).
- [x] Update `CHANGELOG.md`, `README.md` and the version in `TweakPal.csproj`, `app.manifest`, `docs/update-feed.example.json` and the simulated update version in `RenderTool`.
- [x] Confirm no internal test feed URL is baked into `settings.json` defaults.

## Build

- [ ] `dotnet build -c Release` — 0 warnings, 0 errors.
- [ ] `dotnet build -c Debug` — 0 warnings, 0 errors.
- [ ] `dotnet build -c Release -p:EnableNETAnalyzers=true -p:AnalysisLevel=latest -p:AnalysisMode=Recommended` — only the accepted CA1822 items remain.
- [ ] `TweakPal.exe --selftest --toolstest --updatetest` — PASS.
- [ ] `TweakPal.exe --render <folder>` — security, network, autoruns, leftovers, repair, diagnostics and existing pages render.
- [ ] Start the normal app, confirm the tray icon, single-instance guard and Ctrl+1…6 / F5 keys.
- [ ] Test as a standard user and as an administrator.
- [ ] Test on a clean Windows 10/11 VM without winget, with winget, and with a laptop battery.

## Packaging and signing

- [ ] Code-sign `TweakPal.exe` and the installer with an Authenticode certificate; use a timestamp server.
- [x] Choose distribution: portable zip and per-user Inno Setup installer are built.
- [x] If framework-dependent, require/link the **.NET 10 Desktop Runtime**; the portable bundle includes the runtime.
- [x] Keep the app folder writable for the self-updater, or document manual updates.
- [ ] Publish SHA-256 checksums for every artifact (`publish\SHA256SUMS.txt` is generated).
- [ ] Host the self-update feed and package over HTTPS.

## GitHub release pipeline

- [x] `.github/workflows/release.yml` builds on every `v*` tag.
- [ ] Bump `TweakPal.csproj`, `app.manifest` and the installer default version; commit and push.
- [ ] Add `docs/RELEASE-<version>.md` (or let the workflow generate notes).
- [ ] Create and push the tag: `git tag v2.0.1` and `git push origin v2.0.1`.
- [ ] Watch the workflow: `gh run list` / `gh run watch`.
- [ ] Confirm the release contains the portable zip, installer, `TweakPal-update.zip`, `update.json` and `SHA256SUMS.txt`.
- [ ] Verify `https://github.com/3amlatte/TweakPal/releases/latest/download/update.json` returns the new version and hash.
- [ ] Existing installs follow the default feed and can update from **Settings → App updates**.

## Safety checks

- [ ] Test the self-updater from an older version end-to-end, including restart.
- [ ] Test the weekly scheduled scan task creation/removal.
- [ ] Test SFC/DISM at least once on a VM; they are long-running and elevated.
- [ ] Test repair confirmation on a disposable data volume, not a production drive.
- [ ] Test Cleaner exclusions with a synthetic folder.
- [ ] Test driver pin/unpin across a rescan.
- [ ] Test leftover folder recycle and registry copy.
- [ ] Test large-file and duplicate deletion only on disposable files.
- [ ] Verify no tool deletes registry keys or personal files without an explicit confirmation.

## Docs

- [ ] Screenshots refreshed at 1280×820.
- [ ] README feature list and Storage/Tools sections match the UI.
- [ ] Command-line table includes `--repair-volume` and `--run-tool`.
- [ ] Privacy and changelog links present.
- [ ] Release notes mention the .NET runtime requirement and code signing.
