Intune Reboot Manager enforces a maximum uptime on Windows 10/11 devices managed by Microsoft Intune or Group Policy, with
progressive reminders, user snoozes, a final countdown and an automatic restart at the deadline. A new installation only
audits: automatic restarts need three explicit settings.

**Deployment guide with screenshots:** [English](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/en-US/DEPLOYMENT-GUIDE.md) ·
[Português (Brasil)](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/pt-BR/GUIA-DE-IMPLANTACAO.md)

## Downloads

| File | Use it for |
|---|---|
| `Intune-RebootManager-1.0.0-win-x64.intunewin` | Intune Win32 app, x64 devices |
| `Intune-RebootManager-1.0.0-win-arm64.intunewin` | Intune Win32 app, Arm64 devices |
| `Detect-win-x64.ps1` / `Detect-win-arm64.ps1` | Detection script of the Win32 app (same content, version 1.0.0) |
| `Intune-RebootManager.admx` + `Intune-RebootManager.adml` (en-US) | Intune: Devices > Configuration > Import ADMX |
| `Intune-RebootManager-1.0.0-ADMX.zip` | ADMX with the `en-US` and `pt-BR` ADML folders, ready for the Group Policy Central Store |
| `Discovery-RebootCompliance.ps1` + `RebootCompliance.json` | Intune custom compliance |
| `Detect-` / `Remediate-RebootManagerHealth.ps1` | Intune Remediations: agent health |
| `Detect-` / `Remediate-RebootCompliance.ps1` | Intune Remediations: uptime reminder (never restarts) |
| `Intune-RebootManager-1.0.0-<arch>-package.zip` | The package folder (binaries and Install/Uninstall/Repair scripts) for Group Policy, ConfigMgr or a lab |
| `Intune-RebootManager-1.0.0-<arch>-intune-scripts.zip` | All Intune scripts of one architecture in one file |
| `SHA256SUMS.txt` | SHA-256 of every file above |

The `.intunewin` files were created in GitHub Actions with the Microsoft Win32 Content Prep Tool, downloaded from
Microsoft's repository during the build and checked for a valid Microsoft signature. The tool is not part of this
repository. The binaries are not code-signed.

## What was tested

See [VALIDATION.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/VALIDATION.md). In short: 127 unit
tests, 92 Pester tests and a 14-step install/repair/uninstall end-to-end run on Windows Server 2025 (CI); ADMX import and
custom compliance creation in a real Intune tenant. **Not tested:** a Windows 10/11 client with a signed-in user (toasts
and dialog in a real session) and a real automatic restart. Start with a pilot group in audit mode.

Full list of changes: [CHANGELOG.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/CHANGELOG.md) ·
Known limitations: [KNOWN_LIMITATIONS.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/KNOWN_LIMITATIONS.md)
