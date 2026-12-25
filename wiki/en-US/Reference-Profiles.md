# Reference Profiles

Português (Brasil): [Perfis de referência](Perfis-de-Referencia)

Seven reference profiles give you starting points. Each is a short list of policy values; everything not listed keeps its default. This page shows the values of each profile, what they mean in practice and how to apply them. The profiles are documentation: they are not Intune import files, and the JSON and `.reg` files are meant for reading and for lab testing.

## Files

* JSON, one per profile: [examples/Policies](https://github.com/sesantanajr/Intune-RebootManager/tree/main/examples/Policies)
* `.reg` (UTF-16LE), for **lab use only**: [examples/Registry](https://github.com/sesantanajr/Intune-RebootManager/tree/main/examples/Registry)

They are generated from `tools/policy_catalog.py` together with the ADMX. To apply a profile in production, configure the same values in an Intune profile (imported ADMX) or in a GPO ([Intune ADMX import](Intune-ADMX-Import), [Group Policy deployment](Group-Policy-Deployment)). Do not push `.reg` files to production devices.

## Overview

| Profile | Maximum uptime | Warning at | Snoozes | Countdown | Restarts automatically |
|---|---|---|---|---|---|
| Audit | 168 h (7 d) | 120 h (5 d) | n/a | n/a | No, shows nothing |
| NotificationOnly | 168 h | 120 h | 5: 8 h, 4 h, 2 h, 1 h, 30 min | 15 min, only for a restart that the user schedules | No |
| Relaxed | 336 h (14 d) | 240 h (10 d) | 6: 24 h, 12 h, 8 h, 4 h, 2 h, 1 h | 30 min | Yes |
| Balanced | 168 h (7 d) | 120 h (5 d) | 5: 8 h, 4 h, 2 h, 1 h, 30 min | 15 min | Yes |
| Strict | 120 h (5 d) | 96 h (4 d) | 4: 4 h, 2 h, 1 h, 30 min | 15 min | Yes |
| Critical | 72 h (3 d) | 48 h (2 d) | 3: 2 h, 1 h, 30 min | 10 min | Yes |
| SharedDevices | 168 h | 120 h | 3: 4 h, 2 h, 1 h | 15 min | Yes, in a night window |

The profile named Critical is a policy set for devices that need frequent restarts; it is unrelated to the Critical stage of a reminder.

## Values

All values are written under `HKLM\SOFTWARE\Policies\Jornada365\RebootManager` ([Registry reference](Registry-Reference)). Enforcing profiles set the three interlock values: `AuditMode = 0`, `ManagementMode = 2` (Enforce) and `MandatoryRestart = 1` ([Restart modes](Restart-Modes)).

### Audit

Monitoring only, to measure impact before enforcing.

| Value | Data |
|---|---|
| `Enabled` | 1 |
| `AuditMode` | 1 |
| `ManagementMode` | 0 (AuditOnly) |
| `MaximumUptimeHours` | 168 |
| `WarningThresholdHours` | 120 |

### NotificationOnly

Reminders only, never restarts automatically.

| Value | Data |
|---|---|
| `AuditMode` | 0 |
| `ManagementMode` | 1 (NotifyOnly) |
| `MandatoryRestart` | 0 |
| `MaximumUptimeHours` | 168 |
| `WarningThresholdHours` | 120 |
| `SnoozeSequence` | `480,240,120,60,30` |
| `MaximumSnoozes` | 5 |

### Relaxed

14 days, first reminder after 10 days, six snoozes.

| Value | Data |
|---|---|
| `AuditMode` / `ManagementMode` / `MandatoryRestart` | 0 / 2 / 1 |
| `MaximumUptimeHours` | 336 |
| `WarningThresholdHours` | 240 |
| `SnoozeSequence` | `1440,720,480,240,120,60` |
| `MaximumSnoozes` | 6 |
| `FinalCountdownMinutes` | 30 |

### Balanced

7 days, first reminder after 5 days, five snoozes. The README rollout path ends here.

| Value | Data |
|---|---|
| `AuditMode` / `ManagementMode` / `MandatoryRestart` | 0 / 2 / 1 |
| `MaximumUptimeHours` | 168 |
| `WarningThresholdHours` | 120 |
| `SnoozeSequence` | `480,240,120,60,30` |
| `MaximumSnoozes` | 5 |
| `FinalCountdownMinutes` | 15 |

### Strict

5 days, first reminder after 4 days, four snoozes.

| Value | Data |
|---|---|
| `AuditMode` / `ManagementMode` / `MandatoryRestart` | 0 / 2 / 1 |
| `MaximumUptimeHours` | 120 |
| `WarningThresholdHours` | 96 |
| `SnoozeSequence` | `240,120,60,30` |
| `MaximumSnoozes` | 4 |
| `FinalCountdownMinutes` | 15 |

### Critical

3 days, first reminder after 2 days, three snoozes.

| Value | Data |
|---|---|
| `AuditMode` / `ManagementMode` / `MandatoryRestart` | 0 / 2 / 1 |
| `MaximumUptimeHours` | 72 |
| `WarningThresholdHours` | 48 |
| `SnoozeSequence` | `120,60,30` |
| `MaximumSnoozes` | 3 |
| `FinalCountdownMinutes` | 10 |
| `MinimumNoticeHours` | 2 |

### SharedDevices

Shared computers: one counter, all sessions notified, restarts in a night window.

| Value | Data |
|---|---|
| `AuditMode` / `ManagementMode` / `MandatoryRestart` | 0 / 2 / 1 |
| `MaximumUptimeHours` | 168 |
| `WarningThresholdHours` | 120 |
| `SnoozeSequence` | `240,120,60` |
| `MaximumSnoozes` | 3 |
| `FinalCountdownMinutes` | 15 |
| `SharedDeviceBehavior` | 2 (DeferWhileMultipleUsers) |
| `MaintenanceWindowEnabled` | 1 |
| `AllowedDays` | `Mon,Tue,Wed,Thu,Fri,Sat,Sun` |
| `MaintenanceStartTime` / `MaintenanceEndTime` | `22:00` / `05:00` |
| `NoUserBehavior` | 0 (RestartAtDeadline) |
| `DeadlinePrecedence` | 1 (WindowsAndExceptionsFirst) |

More in [Shared and multi-user devices](Shared-and-Multi-User-Devices) and [Maintenance windows](Maintenance-Windows).

## How to read a profile

Use the simulator to see what a profile does over time without touching a device:

```powershell
RebootManager.Diagnostics.exe profiles
RebootManager.Diagnostics.exe simulate --profile Balanced --user AlwaysSnooze
RebootManager.Diagnostics.exe simulate --profile Strict --user Ignore --days 10
```

See [Testing and simulation](Testing-and-Simulation) and [Diagnostics CLI](Diagnostics-CLI).

## Choosing

| Situation | Suggested path |
|---|---|
| New deployment | Audit, then NotificationOnly, then Balanced ([Rollout strategy](Rollout-Strategy)) |
| Users who rarely restart and need slack | Relaxed |
| Security-sensitive or frequently patched devices | Strict or Critical |
| Kiosks, labs, shared computers | SharedDevices |

Adjust one value at a time and review the effect in the logs and the status key ([Status and reporting](Status-and-Reporting)). The profile values are examples that fit many fleets; they are not a compliance recommendation.
