# Status and Reporting

Português (Brasil): [Status e relatórios](Status-e-Relatorios)

The product reports locally: the service publishes its state to a registry key at every evaluation, and the same data is available through the diagnostics tool, scripts and, if you deploy them, Intune Remediations and Custom Compliance. There is no telemetry and no central dashboard. This page explains where status lives, what each value means, how to read it and what Intune can do with it.

## Where to read status

| Method | What you get | Notes |
|---|---|---|
| `RebootManager.Diagnostics.exe status [--json]` | Live status from the service, with details such as the end of the countdown and the reason of a deferral | Exit code 2 and the last published status when the service does not answer |
| `Get-Status.ps1` (installed `Scripts` folder) | Installation, service, cycle, deadline, snoozes and compliance; `-AsJson` for one line of JSON | Asks the service first; the field `Source` tells whether the answer is live or the last published status. Exit code 2 when not installed |
| Status registry key | `HKLM\SOFTWARE\Jornada365\RebootManager\Status` | Read it from a 64-bit process |
| Intune Remediations | One output line per device ([Intune Remediations](Intune-Remediations)) | n/a |
| Intune Custom Compliance | Compliance state per device ([Intune Custom Compliance](Intune-Custom-Compliance)) | n/a |
| Application Event Log and CMTrace logs | Event history ([Event IDs](Event-IDs), [Logs](Logs)) | Folder permissions apply ([Security model](Security-Model)) |

```powershell
$s = Get-ItemProperty 'HKLM:\SOFTWARE\Jornada365\RebootManager\Status'
'{0}: {1} ({2}), uptime {3} h, deadline {4}' -f $env:COMPUTERNAME, $s.State, $s.Compliance, $s.UptimeHours, $s.DeadlineUtc
```

## Values

Written by the service while `ComplianceReporting = 1` (default). With `ComplianceReporting = 0` the whole `Status` key is removed. The scripts for Intune keep working, because they ask the service itself and use this key only when the service does not answer. Types and formats are in [Registry reference](Registry-Reference).

| Value | Meaning |
|---|---|
| `State` | Engine state: `Disabled`, `Monitoring`, `Warning`, `Snoozed`, `DeferredByException`, `FinalWarning`, `RestartPending`, `RestartInitiated`, `PolicyError`, `AuditOnly` ([How the restart cycle works](How-the-Restart-Cycle-Works)) |
| `Mode` | Effective mode: `Disabled`, `AuditOnly`, `NotifyOnly`, `GracefulRestart`, `MandatoryRestart`, `ForceRestartAfterCountdown` ([Restart modes](Restart-Modes)) |
| `Stage` | `None`, `Normal`, `Warning`, `Critical`, `FinalCountdown` |
| `Compliance` | `Compliant` (uptime below the warning threshold), `WarningPeriod` (between the warning threshold and the maximum uptime), `Overdue` (at or beyond the maximum uptime) |
| `UptimeHours` | Cycle uptime in hours with two decimals (a string; the dot is the decimal separator) |
| `LastValidBootUtc` | Start of the current cycle (UTC, ISO 8601) |
| `LastValidBootKind` | `FirstObservation`, `StateRecovery`, `ColdBootAfterRestart`, `ColdBootAfterShutdown`, `ColdBootUnexpected`, `ColdBootUnknownCause` or `HybridBoot` ([Boot detection and Fast Startup](Boot-Detection-and-Fast-Startup)) |
| `DeadlineUtc` | The deadline (UTC), as the reminders show it ([definition](Deadlines-and-Final-Countdown#definitions)). It is always there; the computer restarts at that moment only in the modes with automatic restarts (`Mode`) |
| `SnoozesUsed`, `SnoozesRemaining` | Snooze counters; `SnoozesRemaining` is `unlimited` when there is no limit |
| `PendingUpdateRestart` | 1 when Windows reports a pending restart ([Windows Update integration](Windows-Update-Integration)) |
| `PolicyValid` | 1 when the policy is valid; 0 means an invalid policy and no automatic restart |
| `PolicyHash` | Hash of the effective policy values, defaults included, to compare configurations across devices |
| `CycleId` | Identifier of the current cycle |
| `LastEvaluationUtc` | Time of the last evaluation. The health Remediation reports a device whose service has not evaluated for more than five hours (the longest interval that the policy allows is four). |
| `Version` | Product version reported by the service |

## Reading compliance

| Compliance | Typical action |
|---|---|
| `Compliant` | None |
| `WarningPeriod` | Users receive reminders (when not in audit mode); no action needed |
| `Overdue` | The device is past the maximum uptime. In enforce mode the restart is due, but the minimum notice, the 24 hours after the first installation, a grace period, the calendar or an exception can still hold it: the line *Deferral* of `status` and events 1400, 1401, 1500, 1602, 1603 say why ([Troubleshooting](Troubleshooting)). In audit mode nothing happens by design. |

The state `AuditOnly` with `Compliance = Overdue` means the device would have been restarted in enforcement mode; it is the data you use to size a rollout ([Rollout strategy](Rollout-Strategy)).

## What Intune can see

* **Remediations** report the one-line output of the detection script for each device in the Intune admin center ([Intune Remediations](Intune-Remediations)). When the service does not answer, the line contains an estimate and says so.
* **Custom Compliance** evaluates the discovery output against `RebootCompliance.json` and shows compliant or not compliant ([Intune Custom Compliance](Intune-Custom-Compliance)).
* **Win32 app detection** only shows installed or not ([Intune Win32 app](Intune-Win32-App)).

Intune is the only reporting channel; the product itself sends nothing. For a fleet view without Intune, collect the status key with your own inventory tool.

## Live detail from the service

```powershell
& 'C:\Program Files\Jornada365\RebootManager\RebootManager.Diagnostics.exe' status
```

The output adds whether the policy restarts the computer automatically and why not, the end of the countdown and of the snooze, the scheduled restart and the reason of a deferral, which are not in the status key ([Diagnostics CLI](Diagnostics-CLI)). With `DiagnosticMode = 1` the service also writes the latest decision, including the reasons, to `C:\ProgramData\Jornada365\RebootManager\Diagnostics\last-decision.json`.

## Limits

* The status key is a snapshot at the last evaluation, not a history. For history use the logs and the Application log.
* Anyone with local administrator rights can edit the key; it is not a tamper-proof record ([Known limitations](Known-Limitations)).
* One cycle per device: on shared devices the status describes the device, not a user ([Shared and multi-user devices](Shared-and-Multi-User-Devices)).
