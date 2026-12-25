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
| 4 | `RestartBehavior = 0` | GracefulRestart | One attempt that Windows accepts; applications with unsaved work may block it. |
| 5 | `RestartBehavior = 1` (default) | MandatoryRestart | Same request, retried after a cooldown up to the retry limit. Applications may block it. |
| 6 | `RestartBehavior = 2` | ForceRestartAfterCountdown | Closes applications even with unsaved work. Risk of data loss. |

Rows 4 to 6 only apply when all three keys of the interlock are set. The effective mode is published as `Mode` in the status key and logged as event 1103 when it changes.

## Restart behaviors

| Value | Name | How the restart is requested |
|---|---|---|
| 0 | Graceful | As the signed-in user: Windows asks the applications to close and lets them object because of unsaved work. Only one attempt that Windows accepted is made in a cycle; a request that Windows refused is repeated as in Mandatory. |
| 1 (default) | Mandatory | Same request. If the device does not restart within 10 minutes, a new countdown follows after `RestartRetryCooldownMinutes`, up to `RestartRetryLimit` retries (default 3). |
| 2 | ForceAppsAfterCountdown | As the service, with the flags that close all applications, even with unsaved work. Choose it explicitly and keep the countdown at 10 minutes or longer; the validator warns about a shorter countdown. |

With Graceful and Mandatory, an application with unsaved work can hold the restart. Windows then shows its own screen, *This app is preventing you from restarting*, and the person decides there. Only ForceAppsAfterCountdown guarantees the restart, at the price of the unsaved work.

Common to all behaviors:

* The restart is requested with `InitiateShutdownW`, grace period 0, because the countdown already ran in the user interface.
* **Who asks matters.** Windows refuses a request of a service that does not force applications while a user is signed in (error 1191). The service therefore asks with the token of the signed-in user. If Windows still refuses, for example because several users are signed in, the service asks with `InitiateSystemShutdownExW`, which has no such check.
* `ReopenAppsAfterRestart` (default 1) lets Windows open the applications again that support it, after the user signs in.
* `SHUTDOWN_INSTALL_UPDATES` is added when `CoordinateRestartRequests` and `DetectPendingRestart` are on and Windows reports pending updates. If Windows rejects the options (error 87), the request is repeated without them. See [Windows Update integration](Windows-Update-Integration).
* Every call and the answer of Windows is in `J365-RebootManager-Service.log` (IDs 1600 and 1602). The events in the Application log have the reason, the options and the last error.
* If Windows is already shutting down, no additional restart is sent (event 1604). If another program or user has scheduled a shutdown for later, Windows refuses the service (error 1190). The service waits up to 24 hours for that shutdown and tries again with new countdowns, without counting an attempt. Then its request takes the place of that shutdown (`SHUTDOWN_GRACE_OVERRIDE`). A restart that a user asks for does so at once. The exception: several people are signed in and applications are not closed by force ([Known limitations](Known-Limitations)).
* The restart is confirmed only by a new kernel boot. See [Deadlines and final countdown](Deadlines-and-Final-Countdown) for failure handling and reboot-loop protection.
* `AbortSystemShutdown` is never called. Restarts started by Windows Update, Intune or Configuration Manager are never cancelled.

## Before the restart is sent

The service reads the policy before every decision, also before the one that ends the countdown. If the policy is now invalid, disabled, in audit mode or notify-only, the countdown ends without a restart (event 1502). While the policy is just being written, an automatic restart waits until it has stayed the same for ten seconds. A restart that the user asked for or scheduled does not wait, because the user made the decision.

## User actions in each mode

| Action | Audit | Notification only | Enforce |
|---|---|---|---|
| Reminders shown | No | Yes | Yes |
| Snooze | No | Yes, per strategy | Yes, per strategy |
| Restart now | Not offered | Yes | Yes |
| Schedule, and cancel the schedule | Not offered | Yes, if `AllowUserScheduledRestart = 1` | Yes, if `AllowUserScheduledRestart = 1` |
| Final countdown and automatic restart at the deadline | Never | Never (a restart the user schedules does run its countdown) | Yes |

`ConfirmRestartNow` (default 1) asks before Restart now, and reminds users to save their work and that open apps will be asked to close. When other people are signed in to the same computer, the question is always asked and says that their sessions end too. A restart that the user asks for never forces applications to close.

## Safety summary

* Defaults audit only.
* Automatic restart needs `ManagementMode = Enforce`, `MandatoryRestart = 1` and `AuditMode = 0`.
* An invalid policy, unreadable boot information or active reboot-loop protection prevents automatic restarts.
* The product never cancels Windows Update, Intune or Configuration Manager restarts and never disables Fast Startup.
* The Intune Remediations scripts never restart a device ([Intune Remediations](Intune-Remediations)).

To see exactly what a profile would do before you assign it, use the simulator ([Testing and simulation](Testing-and-Simulation)). Reference combinations are on [Reference profiles](Reference-Profiles).
