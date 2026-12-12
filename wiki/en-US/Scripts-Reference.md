# Scripts Reference

Português (Brasil): [Referência dos scripts](Referencia-dos-Scripts)

The product ships Windows PowerShell 5.1 scripts for installation, support, Intune Remediations and Custom Compliance. All scripts are ASCII only, run silently as SYSTEM or an administrator, and none of them restarts the computer. This page lists every script with its parameters, exit codes and log file. The scripts are checked by Pester and PSScriptAnalyzer in CI and are not code-signed.

## Where they are

| Location | Content |
|---|---|
| Package root (`out\package-<rid>`) | `Install.ps1`, `Uninstall.ps1`, `Repair.ps1` |
| Package `Scripts\` and installed `C:\Program Files\Jornada365\RebootManager\Scripts\` | `RebootManager.Common.psm1`, `Get-Status.ps1`, `Get-Configuration.ps1`, `Test-Configuration.ps1`, `Export-Diagnostics.ps1`, `Reset-State.ps1`; after install also `Uninstall.ps1`, `Repair.ps1` and `manifest.json` |
| `out\intune-<rid>` | `Detect.ps1`, the four Remediations scripts, `Discovery-RebootCompliance.ps1`, `RebootCompliance.json` |

## Installation scripts

| Script | Parameters | Exit codes | Log |
|---|---|---|---|
| `Install.ps1` | `-NoStart` installs without starting the service (lab use) | 0 success, 1 failure, 1603 package verification failed | `J365-RebootManager-Install.log` |
| `Uninstall.ps1` | `-RemoveAllData` | 0 success (also when not installed), 1 failure | `J365-RebootManager-Install.log` |
| `Repair.ps1` | none | 0 repaired or healthy, 1 failure, 2 not installed | `J365-RebootManager-Repair.log` |
| `Detect.ps1` | none | Always 0; detected only when text is written to STDOUT | none |

Details:

* **Install.ps1** verifies every file against `manifest.json` (SHA-256), stops the service and agents, copies through a staging folder, sets the folder ACLs, registers the event source and the service, writes the product key and starts the service. Upgrades keep `state.json`. It needs administrator or SYSTEM rights and relaunches itself in 64-bit PowerShell when started in 32-bit. Without policy the product audits.
* **Uninstall.ps1** stops and deletes the service, stops the agents, removes the binaries, the Start menu shortcut, the product and status keys, the cycle state and the image cache. Logs, diagnostics and branding assets are kept unless `-RemoveAllData` is used, which also removes the event source. It never touches policy values.
* **Repair.ps1** recreates missing folders and ACLs, re-registers the event source and the service (binary path, delayed automatic start, recovery actions) and starts the service. The cycle state is kept. If binaries are missing, redeploy the Win32 app.
* **Detect.ps1** is described on [Intune Win32 app](Intune-Win32-App).

See [Intune Win32 app](Intune-Win32-App) and [Upgrade and uninstall](Upgrade-and-Uninstall).

## Support tools

Run them from the installed `Scripts` folder.

| Script | Parameters | Exit codes | Rights |
|---|---|---|---|
| `Get-Status.ps1` | `-AsJson` returns compressed JSON | 0 status read, 2 not installed | Read-only |
| `Get-Configuration.ps1` | `-Effective` shows every value after defaults and normalization | 0 success, 1 error | Read-only |
| `Test-Configuration.ps1` | `-File <examples\Policies\*.json>` validates a file instead of the registry; `-DiagnosticsPath <exe>` uses a diagnostics tool elsewhere (for example a build folder) | 0 valid, 1 invalid or error | Read-only |
| `Export-Diagnostics.ps1` | `-NoAnonymize`, `-OutputDirectory <folder>` | 0 success, 1 failure | Administrator or SYSTEM |
| `Reset-State.ps1` | `-Force` skips confirmation; `-WhatIf` shows the plan | 0 success, 1 failure | Administrator or SYSTEM |

```powershell
cd 'C:\Program Files\Jornada365\RebootManager\Scripts'
.\Get-Status.ps1
.\Get-Status.ps1 -AsJson
.\Get-Configuration.ps1 -Effective
.\Test-Configuration.ps1
.\Export-Diagnostics.ps1
.\Reset-State.ps1 -WhatIf
```

* `Get-Status.ps1` shows the service, the cycle, the deadline, the snoozes and the compliance from the status key and, when available, the live status from the diagnostics tool ([Status and reporting](Status-and-Reporting)).
* `Get-Configuration.ps1` lists the values configured under the policy key; with `-Effective` it runs `RebootManager.Diagnostics.exe effective-policy`.
* `Test-Configuration.ps1` runs `RebootManager.Diagnostics.exe validate-policy`.
* `Export-Diagnostics.ps1` is described on [Exporting diagnostics](Exporting-Diagnostics).
* `Reset-State.ps1` stops the service, moves `state.json` and its backup into the `Diagnostics` folder (with a `.reset-<timestamp>` suffix) and starts the service. The service then starts a new cycle at the current boot with the first-installation grace period and the minimum notice, so a reset cannot cause an immediate restart. Policy is not changed. Support use only: it discards snooze counts and the exception budget.

## Intune scripts

| Script | Purpose | Exit codes | Page |
|---|---|---|---|
| `Detect-RebootManagerHealth.ps1` | Remediations detection: product health | 0 healthy, 1 issue | [Intune Remediations](Intune-Remediations) |
| `Remediate-RebootManagerHealth.ps1` | Restores the service | 0 remediated, 1 not possible | [Intune Remediations](Intune-Remediations) |
| `Detect-RebootCompliance.ps1` | Remediations detection: overdue device | 0 compliant or warning period, 1 overdue | [Intune Remediations](Intune-Remediations) |
| `Remediate-RebootCompliance.ps1` | Asks the service to evaluate now | 0 request sent, 1 not possible | [Intune Remediations](Intune-Remediations) |
| `Discovery-RebootCompliance.ps1` | Custom compliance discovery; one line of JSON | 0 | [Intune Custom Compliance](Intune-Custom-Compliance) |

## Common module

`RebootManager.Common.psm1` is imported by the installer and the support tools. It is not meant to be called directly, but you can read it to see how the scripts work:

| Function | Purpose |
|---|---|
| `Get-RmPaths` | Product paths, service, event source and log names |
| `Initialize-RmLog`, `Write-RmLog` | CMTrace-format script logs |
| `Test-RmAdministrator` | Elevation check |
| `Invoke-RmSysNativeRelaunch` | Relaunches a 32-bit PowerShell in 64-bit |
| `Set-RmDataAcl` | Data folder ACLs |
| `Get-RmFileHash256`, `Test-RmPackageManifest` | Package integrity check |
| `Wait-RmServiceStatus`, `Stop-RmAgents`, `Register-RmService`, `Register-RmEventSource` | Service and agent handling |
| `Get-RmStatus` | Status for `Get-Status.ps1` |
| `ConvertTo-RmAnonymizedText` | Anonymization for diagnostics |

## Logging

Scripts write CMTrace-format logs to the Intune Management Extension logs folder when it exists, otherwise to the product `Logs` folder, and rotate them at 2 MB, keeping three `.lo_` files. Install and uninstall share `J365-RebootManager-Install.log`; repair and reset share `J365-RebootManager-Repair.log`; the diagnostics export writes `J365-RebootManager-Diagnostics.log` ([Logs](Logs)).

## Constraints

Every script follows these rules, which the static Pester tests enforce:

* Windows PowerShell 5.1 syntax only, ASCII only, comment-based help.
* No `Restart-Computer`, `Set-ExecutionPolicy`, `Add-MpPreference`, `Invoke-Expression`, `DownloadString`, `AbortSystemShutdown` or access to `wuauserv`.
* The scripts never change Defender, UAC, the execution policy or Windows Update.

See [Testing and simulation](Testing-and-Simulation).
