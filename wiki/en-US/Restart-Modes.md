# Restart Modes

Português (Brasil): [Modos de reinicialização](Modos-de-Reinicializacao)

The service combines several policies into one **effective mode**. This page explains the three-key interlock that guards automatic restarts, the six effective modes, the restart behaviors and what happens when a restart is requested. The defaults can never restart a device.

## The three-key interlock

An automatic restart requires **all three** settings:

| Key | Registry value | Required value | Default |
|---|---|---|---|
| Management mode | `ManagementMode` | 2 (Enforce) | 1 (NotifyOnly) |
| Mandatory restart | `MandatoryRestart` | 1 | 0 |
| Audit mode | `AuditMode` | 0 | 1 |

The interlock exists so that one misconfigured setting cannot restart a fleet. `ManagementMode = Enforce` without `MandatoryRestart = 1` behaves like notification only, and the policy validator reports the inconsistency.

## Effective mode

The first matching rule wins:

| Order | Condition | Effective mode | Behavior |
|---|---|---|---|
| 1 | `Enabled = 0` | Disabled | No notifications, no countdown, no restart. A countdown in progress is cancelled and the agents close. This is the emergency stop. |
| 2 | `AuditMode = 1`, or `ManagementMode = 0` (AuditOnly), or `SnoozeStrategy = 4` (AuditOnly) | AuditOnly | Calculates deadlines, writes logs, events and status. Shows nothing. Never restarts. |
| 3 | `ManagementMode = 1` (NotifyOnly) or `MandatoryRestart = 0` | NotifyOnly | Reminders and snoozes up to the Critical stage. No final countdown and no automatic restart; the restart gates (calendar, exceptions) are not evaluated because no countdown starts. Only a restart the user starts or schedules happens. |
| 4 | `RestartBehavior = 0` | GracefulRestart | One attempt; applications with unsaved work may block it. |
| 5 | `RestartBehavior = 1` (default) | MandatoryRestart | Same request, retried after a cooldown up to the retry limit. Applications may block it. |
| 6 | `RestartBehavior = 2` | ForceRestartAfterCountdown | Closes applications even with unsaved work. Risk of data loss. |

Rows 4 to 6 only apply when all three keys of the interlock are set. The effective mode is published as `Mode` in the status key and logged as event 1103 when it changes.

## Restart behaviors

| Value | Name | How the restart is requested |
|---|---|---|
| 0 | Graceful | `InitiateShutdownW` with restart; asks applications to close and lets them object. A single attempt per cycle. |
| 1 (default) | Mandatory | Same request. If the device does not restart within 10 minutes, a new countdown follows after `RestartRetryCooldownMinutes`, up to `RestartRetryLimit` retries (default 3). |
| 2 | ForceAppsAfterCountdown | Adds `SHUTDOWN_FORCE_OTHERS`, so applications are closed even with unsaved work. Choose it explicitly and keep the countdown at 10 minutes or longer; the validator warns about a shorter countdown. |

Common to all behaviors:

* The restart is requested with `InitiateShutdownW`, grace period 0, because the countdown already ran in the user interface.
* `SHUTDOWN_INSTALL_UPDATES` is added when `CoordinateRestartRequests` is on and Windows reports pending updates (retried without it if Windows rejects the flag). See [Windows Update integration](Windows-Update-Integration).
* If Windows is already shutting down, no additional restart is sent (event 1604).
* The restart is confirmed only by a new kernel boot. See [Deadlines and final countdown](Deadlines-and-Final-Countdown) for failure handling and reboot-loop protection.
* `AbortSystemShutdown` is never called. Restarts started by Windows Update, Intune or Configuration Manager are never cancelled.

## Before the restart is sent

For an automatic restart the service re-reads the policy and asks the engine to confirm. If the policy is now invalid, disabled, in audit mode or notify-only, the request is cancelled (event 1502). A user-initiated restart (the user clicked Restart now, optionally after a confirmation prompt, or reached a time they scheduled) skips this check, because the user made the decision.

## User actions in each mode

| Action | Audit | Notification only | Enforce |
|---|---|---|---|
| Reminders shown | No | Yes | Yes |
| Snooze | No | Yes, per strategy | Yes, per strategy |
| Restart now | Not offered | Yes | Yes |
| Schedule | Not offered | Yes, if `AllowUserScheduledRestart = 1` | Yes, if `AllowUserScheduledRestart = 1` |
| Final countdown and automatic restart at the deadline | Never | Never (a restart the user schedules does run its countdown) | Yes |

The confirmation prompt before Restart now is controlled by `ConfirmRestartNow` (default 1). The text reminds users to save their work and that open apps will be asked to close.

## Safety summary

* Defaults audit only.
* Automatic restart needs `ManagementMode = Enforce`, `MandatoryRestart = 1` and `AuditMode = 0`.
* An invalid policy, unreadable boot information or active reboot-loop protection prevents automatic restarts.
* The product never cancels Windows Update, Intune or Configuration Manager restarts and never disables Fast Startup.
* The Intune Remediations scripts never restart a device ([Intune Remediations](Intune-Remediations)).

To see exactly what a profile would do before you assign it, use the simulator ([Testing and simulation](Testing-and-Simulation)). Reference combinations are on [Reference profiles](Reference-Profiles).
