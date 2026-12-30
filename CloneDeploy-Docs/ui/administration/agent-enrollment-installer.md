# Installer & Updates

Prepare and download installers for the endpoint platform. Enrollment bundles contain installation secrets and should be protected.

<div class="ui-controls-spacer"></div>

**Prepare agent release**

Prepares the available Windows x64, Windows ARM64, macOS Apple silicon, Linux x64 and Linux ARM64 releases. Agents with update support receive compatible prepared releases through their normal update process.

**Download Windows x64 / Windows ARM64 deployment ZIP**

Downloads the signed MSI with enrollment.json. Extract both into the same local folder before installation. Upgrades preserve existing enrollment unless an explicit enrollment file is supplied.

**Download macOS Apple silicon installer**

Downloads a ZIP containing the PKG and `enrollment.json` for Apple silicon Macs.

**Download Linux x64 / Linux ARM64**

Downloads a `.tar.gz` archive containing a self-extracting installer and `enrollment.json`. Extract both files together on a device running systemd.

See **Install the Agent** for installation commands and enrollment checks.

**Current prepared version / Readiness**

Review the prepared release and package readiness for each platform. Address missing or invalid release inputs before preparing or downloading.

## Permissions

Administrator access is required.
