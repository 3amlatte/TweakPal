# Privacy

TweakPal does not collect telemetry, analytics, accounts or usage data.

## What stays on your PC

- Settings, logs, maintenance reports, driver backups and driver history are stored under `%APPDATA%\TweakPal` and `%LOCALAPPDATA%\TweakPal`.
- Diagnostic reports are written only when you choose **Settings → Diagnostic report** and select a destination.
- Logs contain operational messages such as scan results and errors. They are not uploaded anywhere.

## Network connections

TweakPal connects only when you or a configured feature requests it:

- **Driver updates** query Windows Update and the Microsoft Update Catalog.
- **Software updates** use `winget` and whatever package sources winget is configured to use.
- **TweakPal self-updates** contact the feed URL you configure, or `update.json` next to the app.
- **Security** and **Windows Update** status checks use local Windows services and PowerShell; they do not send data to a TweakPal server.

There is no TweakPal backend service. The app does not run a background agent, and the optional scheduled maintenance task only writes a local scan report.

## Third parties

TweakPal downloads driver and software packages from Microsoft and from the package sources configured in winget. Those services have their own privacy terms.
