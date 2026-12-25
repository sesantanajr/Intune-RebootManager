# Intune Remediations

Português (Brasil): [Intune: Correções (Remediations)](Intune-Correcoes)

Two optional pairs of scripts for the *Remediations* of Intune: one keeps the product working, the other one reminds users of overdue devices. **None of them ever restarts a computer.** The product works without them.

> The scripts are tested on real Windows computers in every build, in 32-bit and 64-bit PowerShell. They were not run by Intune itself yet: the tenant used for the documentation has no Windows license verification, and Intune does not offer Remediations without it ([VALIDATION.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/VALIDATION.md)).

## Requirements

* Microsoft requires Windows Enterprise E3/E5, Education A3/A5 or Windows VDA for Remediations, and the license verification has to be enabled in the tenant ([Microsoft: Remediations](https://learn.microsoft.com/intune/device-management/tools/deploy-remediations)).
* The scripts are in the `Remediations` folder of [Intune-RebootManager-2.0.0-Intune-files.zip](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0-Intune-files.zip).

## Pair 1: health of the product

`Detect-RebootManagerHealth.ps1` asks the service itself whether it works, instead of only looking whether it is started.

| Output | Meaning |
|---|---|
| `Reboot Manager is healthy. 2.0.0` | Everything works |
| `A setup of Reboot Manager is running; checked again next time.` | Not a problem |
| `Reboot Manager has a problem: the last setup was interrupted` | For example by a power failure. The remediation puts the previous version back; Intune then installs the new one again |
| `Reboot Manager has a problem: missing RebootManager.UI.exe` | A program file is missing |
| `… service not installed`, `… service disabled`, `… service Stopped` | The service does not run. A computer that started less than 15 minutes ago is not reported, because Windows starts the service with a delay |
| `… the service runs but does not answer` | It did not answer twice within a minute |
| `… no evaluation for 6 hours` | The service answers but has not evaluated for more than 5 hours |
| `… policy invalid …` | A value of the policy is wrong. No script can repair this: correct the profile |

`Remediate-RebootManagerHealth.ps1` runs the installed `Repair.ps1`: it undoes a setup that was interrupted, checks the files, restores permissions, the service and its recovery actions, and starts the service or restarts it when it does not answer. It downloads nothing. When files are missing or damaged, the output says that the Win32 app has to be deployed again.

## Pair 2: time without a restart

`Detect-RebootCompliance.ps1` writes one line and reports an issue only when the device is overdue:

```text
Compliance=Overdue; UptimeHours=171.4; Stage=Critical; Mode=NotifyOnly; Deadline=2026-12-20T09:00:00Z; Snoozes=5/0; PendingUpdateRestart=True
```

| Compliance | Meaning | Issue |
|---|---|---|
| `Compliant` | Below the warning threshold | No |
| `WarningPeriod` | The reminders have started | No |
| `Overdue` | Over the maximum uptime | **Yes** |

When the service does not answer, the time is estimated from its last evaluation or from the last start of Windows, and the line says so. An error of the script itself is not reported as an issue.

`Remediate-RebootCompliance.ps1` asks the service to evaluate now, so that the user gets the current reminder. Whether and when the computer restarts stays with the policy.

Even without the second script this pair is useful: the output column in Intune is a report of the whole fleet.

## Create them in Intune

*Devices > Scripts and remediations > Remediations > Create*, once for each pair.

| Setting | Value |
|---|---|
| Run this script using the logged-on credentials | **No** (SYSTEM) |
| Enforce script signature check | No, unless you sign the scripts |
| Run script in 64-bit PowerShell | Yes or No, both work |
| Assignment | The device group of the app |
| Schedule | Once a day is enough |

Start with the health pair. Use the second one when the devices are at least in the *remind* phase: while the product only observes, users see no reminder.

To try a script on one device, as administrator:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Detect-RebootManagerHealth.ps1; $LASTEXITCODE
```

## Remediations or custom compliance?

| You want to | Use |
|---|---|
| Find and repair problems, see a report | Remediations (this page) |
| Mark a device as not compliant, for example for Conditional Access | [Intune Custom Compliance](Intune-Custom-Compliance) |

See also: [Status and reporting](Status-and-Reporting), [Scripts reference](Scripts-Reference), [Troubleshooting](Troubleshooting).
