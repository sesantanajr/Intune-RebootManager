# Intune Remediations

Português (Brasil): [Intune: Correções (Remediations)](Intune-Correcoes)

Two optional pairs of Remediations scripts help you keep the product healthy and nudge overdue devices. They are read-mostly, run as SYSTEM and **never restart a device**. This page lists the licensing and run settings, what each script checks and does, and how to read the output. Remediations are not required for the product to work.

> **Not validated in Intune yet.** The scripts ran on the CI runner, but deploying them through Intune Remediations was blocked in the documentation tenant (Windows license verification is off), see [VALIDATION.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/VALIDATION.md). Step 5 of the [Deployment guide](Intune-Deployment-Step-by-Step) shows where to create them.

## Requirements

| Requirement | Detail |
|---|---|
| Licensing | Microsoft documents Windows Enterprise E3/E5, Education A3/A5 or Windows VDA licensing for Intune Remediations. Check the current requirements in the Microsoft article [Remediations](https://learn.microsoft.com/en-us/intune/device-management/tools/deploy-remediations). |
| Run context | Run this script using the logged-on credentials: **No** (the scripts run as SYSTEM). |
| Bitness | Run script in 64-bit PowerShell: **Yes**. The status key lives in the 64-bit registry view. |
| Output | Intune stores about 2048 characters of script output. The scripts write one line and keep it below that limit. |
| Exit codes | Detection exit 0 means no issue; exit 1 means an issue was found and the remediation script runs. |
| Package | The `Remediations` folder of `Intune-RebootManager-<version>-Intune-files.zip` in the [latest release](https://github.com/sesantanajr/Intune-RebootManager/releases/latest), or `out\intune-<rid>\` if you build it yourself ([Building from source](Building-from-Source)). |

The scripts are standalone files (they do not need the product installed to run), and they are written for Windows PowerShell 5.1 and ASCII only.

## Pair 1: product health

Files: `Detect-RebootManagerHealth.ps1` and `Remediate-RebootManagerHealth.ps1`.

**Detection** exits with 1 when any of these is true:

* the service `J365RebootManager` is missing, disabled or stopped;
* `RebootManager.Service.exe` or `RebootManager.UI.exe` is missing;
* the service is running but has published no status, or the last evaluation is more than 2 hours old;
* the status shows that the policy is invalid (`PolicyValid = 0`);
* the check itself fails (the error is shown in the output and the exit code is 1).

The output is one line listing the findings, cut at 2000 characters; a healthy device prints `Reboot Manager healthy.` and exits 0.

**Remediation** (runs only after an issue is found):

| Step | Detail |
|---|---|
| Product files missing | Reports that the Win32 app must be redeployed and exits 1. It never downloads or installs anything. |
| Service missing | Runs `Scripts\Repair.ps1` from the installed product. If the service is still missing it exits 1. |
| Service disabled | Sets the start type to delayed automatic. |
| Recovery actions | Restores them to restart, restart, restart (60 s, 60 s, 5 min; reset after 24 hours). |
| Service stopped | Starts the service. |
| Policy invalid | Not changed. A remediation script does not edit policy; fix the policy source ([Troubleshooting](Troubleshooting)). |

It never restarts the computer and never reinstalls the product.

## Pair 2: restart compliance

Files: `Detect-RebootCompliance.ps1` and `Remediate-RebootCompliance.ps1`.

**Detection** is read-only. It uses the `Compliance` value from the status key ([Status and reporting](Status-and-Reporting)):

| Result | Exit code |
|---|---|
| `Compliant` or `WarningPeriod` | 0 |
| `Overdue` | 1 |
| Status key not available (for example the product is not installed) | Compares the operating system's last boot time with `MaximumUptimeHours` from policy (168 hours when not configured): exit 1 above the limit. With Fast Startup the operating system uptime may not reset on shutdown, and the output says so. |
| Unexpected error | 0 (a detection error does not trigger a remediation) |

The output is one line such as `Compliance=...; UptimeHours=...; Stage=...; Mode=...; Deadline=...; Snoozes=<used>/<remaining>; PendingUpdateRestart=...`.

**Remediation** asks the service to re-read the policy and evaluate immediately, so the user receives the current reminder:

```powershell
& 'C:\Program Files\Jornada365\RebootManager\RebootManager.Diagnostics.exe' reevaluate
```

Exit code 0 means the request was sent; 1 means it was not possible. The script **never restarts**. Whether and when a restart happens is decided only by the service, according to the assigned policy (deadline, snoozes, countdown).

## Create the scripts in Intune

For each pair, create a Remediation (script package) in the Intune admin center, upload the detection and remediation files, set the run settings above and assign it to a device group. Use the exact steps and current names from Microsoft's documentation. A daily schedule is a reasonable starting point; choose what fits your environment, because the product itself evaluates continuously.

Test on one device first:

```powershell
# As administrator on a lab device
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Detect-RebootManagerHealth.ps1; $LASTEXITCODE
```

## Remediations versus Custom Compliance

| | Remediations | Custom Compliance |
|---|---|---|
| Purpose | Detect and repair or nudge | Report and gate access |
| Restarts devices | Never | Never |
| Page | This page | [Intune Custom Compliance](Intune-Custom-Compliance) |

Local administrators can stop the service or change its files. These scripts report and repair that, but the product is not tamper-proof ([Known limitations](Known-Limitations)).
