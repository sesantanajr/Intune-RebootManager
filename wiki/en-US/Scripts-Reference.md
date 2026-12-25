# Scripts Reference

Português (Brasil): [Referência dos scripts](Referencia-dos-Scripts)

The product ships Windows PowerShell scripts for installation, support, Intune Remediations and Custom Compliance. **None of them restarts the computer**, and none of them changes the execution policy, Microsoft Defender, UAC or Windows Update. This page lists every script with its parameters, exit codes and log file.

## Where they are

| Location | Content |
|---|---|
| Win32 app package (`.intunewin`, or the `Package.zip` of a release) | `Install.ps1`, `Uninstall.ps1`, `Repair.ps1`, `Scripts\`, `bin\` and `manifest.json` |
| Installed: `C:\Program Files\Jornada365\RebootManager\Scripts` | `Uninstall.ps1`, `Repair.ps1`, the support tools, their two modules and `manifest.json` |
| `Intune-files.zip` of a release | `Win32-app\Detect.ps1`, `Remediations\` (four scripts), `Compliance\` (script and rules), `ADMX\` |

Every script brings its own help, for example `Get-Help .\Install.ps1 -Full`.

All scripts work with Windows PowerShell 5.1. When Intune starts them in 32-bit PowerShell they either start themselves again in the 64-bit one or read the 64-bit registry view, so the setting "Run script as 32-bit process" makes no difference. Where App Control or AppLocker restricts PowerShell, the scripts for detection, health, uptime and compliance work without a signature. The installation and support scripts, and with them the repair by the health remediation, stop with a message and change nothing.

## Installation scripts

| Script | Parameters | Exit codes | Log |
|---|---|---|---|
| `Install.ps1` | `-NoStart` installs without starting the service (lab use); `-AllowDowngrade` replaces a newer version; `-WhatIf` checks the package and the computer and changes nothing | 0, 1, 1603, 1618, 1633, 1638 | `J365-RebootManager-Install.log` |
| `Uninstall.ps1` | `-RemoveAllData` also removes logs, diagnostics, images and the event source; `-Elevate` asks for administrator rights (used by Settings > Apps) | 0, 1, 1602, 1618 | `J365-RebootManager-Install.log` |
| `Repair.ps1` | none | 0, 1, 2, 1618 | `J365-RebootManager-Repair.log` |
| `Detect.ps1` | none | Always 0; detected only when it writes text | none |

| Code | Meaning | What Intune does |
|---|---|---|
| 0 | Installed, removed or repaired (also: nothing to remove) | Success |
| 1 | Failed. After a failed installation the previous version is back and running | Failed; tries again |
| 2 | `Repair.ps1` only: not installed, or files are damaged. Deploy the app again | n/a |
| 1602 | `Uninstall.ps1 -Elevate` only: the user declined the administrator rights | n/a |
| 1603 | The package is damaged: a file does not match `manifest.json` | Failed |
| 1618 | Another setup is running, or files or the service are in use | Retry (a standard return code of Intune) |
| 1633 | Windows version, architecture, .NET Framework or disk space not supported | Failed |
| 1638 | A newer version is installed | Failed |

* **Install.ps1** checks the package and the computer and prepares the new files while the installed version keeps running. Only then it stops the service, replaces the files and starts the new version. It is finished when the new service answers. If anything fails before that, it puts the previous version back. If it is interrupted, the next setup or repair does that first. The steps are on [Intune Win32 app](Intune-Win32-App) and [Upgrade and uninstall](Upgrade-and-Uninstall).
* **Repair.ps1** puts the previous version back when the last setup was interrupted. Otherwise it compares the installed files with `manifest.json`, restores the permissions, the event source, the service with its recovery actions and the entry in Settings > Apps, and starts the service. A service that runs but does not answer is restarted. The cycle is kept.
* **Uninstall.ps1** removes the service, the agents, the programs, the Start menu shortcut, the product key, the cycle and the image cache. It never touches policy values: they belong to Intune or Group Policy. When another program has a file open, everything else is removed and the exit code is 1618.

## Support tools

Run them from the installed `Scripts` folder.

| Script | Parameters | Exit codes | Rights |
|---|---|---|---|
| `Get-Status.ps1` | `-AsJson` returns one line of JSON | 0 status read, 2 not installed | Any user |
| `Get-Configuration.ps1` | `-Effective` shows every value as the product uses it | 0 success, 1 not installed or invalid policy | Any user |
| `Test-Configuration.ps1` | `-File <policy.json>` checks a file instead of the registry; `-DiagnosticsPath <exe>` uses the tool of a package or build | 0 valid, 1 invalid or error | Any user |
| `Export-Diagnostics.ps1` | `-NoAnonymize`, `-OutputDirectory <folder>` | 0 success, 1 failure | Administrator or SYSTEM |
| `Reset-State.ps1` | `-WhatIf` shows the plan; `-Force` skips the confirmation | 0 done or not confirmed, 1 failure, 1618 a setup is running | Administrator or SYSTEM |

```powershell
Set-Location 'C:\Program Files\Jornada365\RebootManager\Scripts'
.\Get-Status.ps1
.\Get-Configuration.ps1 -Effective
.\Test-Configuration.ps1
.\Export-Diagnostics.ps1
.\Reset-State.ps1 -WhatIf
```

* `Get-Status.ps1` asks the service. When it does not answer, the last published status is shown; the field `Source` says `service` or `registry` ([Status and reporting](Status-and-Reporting)).
* `Test-Configuration.ps1` also tells whether the policy restarts the computer automatically and, if not, why ([Diagnostics CLI](Diagnostics-CLI)).
* `Export-Diagnostics.ps1` is described on [Exporting diagnostics](Exporting-Diagnostics).
* `Reset-State.ps1` starts a new cycle: it stops the service, moves `state.json` and its backup to the `Diagnostics` folder and starts the service. The new cycle has the grace period of a first installation and the minimum notice, so a reset never causes an immediate restart. For support only: it discards the snooze count.

## Intune scripts

| Script | Purpose | Exit codes |
|---|---|---|
| `Detect-RebootManagerHealth.ps1` | Is the product completely installed, running and working? | 0 healthy, 1 issue |
| `Remediate-RebootManagerHealth.ps1` | Runs the `Repair.ps1` that is on the computer, also after an interrupted setup; never downloads anything | 0 repaired, 1 not repaired |
| `Detect-RebootCompliance.ps1` | Has the device gone longer without a restart than the policy allows? | 0 within the limit or not checked, 1 overdue |
| `Remediate-RebootCompliance.ps1` | Asks the service to evaluate now, so that the user gets the current reminder; never restarts | 0 asked, 1 not possible |
| `Discovery-RebootCompliance.ps1` | Custom compliance: one line of JSON for the rules in `RebootCompliance.json` | 0 |

See [Intune Remediations](Intune-Remediations) and [Intune Custom Compliance](Intune-Custom-Compliance).

## Logs

The installation scripts and the support tools that change something write CMTrace logs to the folder of the Intune Management Extension when it exists, otherwise to the `Logs` folder of the product. A log that is larger than 2 MB is renamed at the next run, and three old files are kept. Setup and uninstall share `J365-RebootManager-Install.log`, repair and reset share `J365-RebootManager-Repair.log`. The export writes no log ([Logs](Logs)).

## Modules

`RebootManager.Common.psm1` (paths, log, 64-bit start, status, anonymization) and `RebootManager.Setup.psm1` (package check, staging, note about the way back, service, permissions, rollback) are the building blocks of the scripts. They are not meant to be called directly and may change with any version.

## Signature

The scripts and programs of the official release are not code-signed. Intune runs them with `-ExecutionPolicy Bypass`. If your devices only allow signed code (AppLocker, App Control for Business, execution policy AllSigned), build the package yourself and sign it with your own certificate: `Build-IntunePackage.ps1 -SigningCertificateThumbprint` signs programs, modules and scripts and stamps the checksums afterwards ([Building from source](Building-from-Source)).

## Rules that tests enforce

Static tests fail when a script has a syntax error, a character outside ASCII, no help, syntax that needs PowerShell 7, or a command from a list of forbidden ones: restart commands, downloads, `Invoke-Expression`, `Set-ExecutionPolicy`, changes to Defender or UAC, `AbortSystemShutdown`, `wuauserv`. PSScriptAnalyzer runs over all scripts, and the installer is tested on real Windows computers in every build ([Testing and simulation](Testing-and-Simulation)).
