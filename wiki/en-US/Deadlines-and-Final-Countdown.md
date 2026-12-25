# Deadlines and Final Countdown

Português (Brasil): [Prazos e contagem final](Prazos-e-Contagem-Final)

The deadline is the moment an automatic restart is due. The final countdown is the visible period before it. This page defines both, lists the floors that protect users who have just met the product, explains overdue devices, user-scheduled restarts, retries and reboot-loop protection. All times are cycle time (monotonic), not wall-clock time.

## Definitions

| Term | Definition |
|---|---|
| Warning threshold | `WarningThresholdHours` (default 120): uptime after which the first reminder is shown. Must be lower than the maximum uptime. |
| Deadline | Last valid boot plus `MaximumUptimeHours` (default 168, range 4-8760), raised by the floors below. This is the **restart moment**. |
| Final countdown | `FinalCountdownMinutes` (default 15, range 5-240). It starts at the deadline minus the countdown, or when the snoozes are used up and the last one has ended. |
| Snoozes | Never go beyond the start of the final countdown; the last snooze is shortened when needed. See [Snooze strategies](Snooze-Strategies). |

The deadline only restarts a device in Enforce mode. In audit and notification-only modes it drives reminders and compliance status.

## Floors

Floors protect users from a restart they could not have seen coming. They can only push the deadline later.

| Floor | Setting (default) | Effect |
|---|---|---|
| Minimum notice | `MinimumNoticeHours` (4) | The first reminder must precede the restart by at least the larger of this notice and the final countdown. |
| First installation grace | `FirstInstallGraceHours` (24) | After installation, or after state recovery, an automatic restart cannot come earlier than this. Protects devices that already exceed the maximum uptime when the product arrives. |
| Post-resume grace | `PostResumeGraceMinutes` (30) | After the device resumes from sleep or hibernation, a countdown cannot end in a restart before this time. |
| Post-logon grace | `PostLogonGraceMinutes` (30) | After a user signs in, a countdown cannot end in a restart before this time. A device is never restarted right after the first sign-in without warning. |

Resume and sign-in grace extensions are capped at **three per cycle**, which prevents endless postponement by repeated sleep or sign-in.

## Overdue devices

A device is overdue when it is first notified at or after the point where the countdown would already have started (for example it was off or asleep, or the product was just installed). `OverdueBehavior` decides what happens:

| Value | Name | Behavior |
|---|---|---|
| 0 (default) | GraceThenCountdown | The minimum notice applies and the remaining snoozes are available, shortened so they end before the countdown. |
| 1 | FinalCountdownAfterGrace | No snooze. After the post-logon grace period (or the final countdown, whichever is longer) the countdown runs. |

## When the countdown starts

The final countdown starts in either of these cases:

1. **The absolute deadline is near**: elapsed time reaches the deadline minus `FinalCountdownMinutes`.
2. **The snoozes are exhausted**: the count limit is reached and the last snooze has ended. For the Balanced profile with a user who snoozes every time, this is at about 135.5 h, well before the 168 h deadline. See [How the restart cycle works](How-the-Restart-Cycle-Works).

Before the countdown starts, and again when it ends, the service checks the gates: reboot-loop protection, Windows already shutting down, a missing user session (see below), the maintenance calendar and the exceptions. If a gate blocks, the countdown is cancelled or not started, the state becomes `DeferredByException` and the reason is logged. See [Exceptions and deferrals](Exceptions-and-Deferrals) and [Maintenance windows](Maintenance-Windows).

`DeadlinePrecedence` controls the calendar and exceptions at the absolute deadline:

| Value | Name | Behavior |
|---|---|---|
| 0 (default) | DeadlineWins | At the absolute deadline the countdown runs even outside maintenance windows, active hours, weekends or exceptions. |
| 1 | WindowsAndExceptionsFirst | The countdown waits for an allowed time and for exceptions to end (exceptions remain limited by `MaximumExceptionMinutes`). |

Reboot-loop protection, a shutdown already in progress and `NoUserBehavior = WaitForUser` apply regardless of this setting.

## No user signed in

`NoUserBehavior` applies when the restart is due and no user session exists:

| Value | Name | Behavior |
|---|---|---|
| 0 (default) | RestartAtDeadline | The device restarts without a countdown, because nobody can be warned. The calendar and exceptions apply unless the absolute deadline wins. |
| 1 | WaitForUser | Nothing happens until a user signs in. Then the post-logon grace period and the countdown apply. |

## User-scheduled restart

With `AllowUserScheduledRestart = 1` (default) the dialog shows **Schedule**. The user picks a time at least 15 minutes ahead and not after the deadline. The offered slots are the first half-hour mark at least 15 minutes away, then 1, 2, 4 and 8 hours after it, and 08:00 local time the next day, up to six slots, all before the deadline.

* Scheduling does not consume a snooze and does not move the deadline.
* The final countdown starts at the chosen time minus the countdown and ends in a restart at the chosen time.
* Until the restart begins the user can cancel the schedule in the reminder window (event 1304). The normal reminders come back.
* A user-scheduled restart is the user's own choice, so the calendar and exceptions do not defer it.

## Restart confirmation, failure and retries

| Rule | Value |
|---|---|
| Confirmation | A restart is confirmed only by a new kernel boot. Without one after **10 minutes** (3 minutes when the user asked for it), the attempt counts as failed (event 1602) and the reminder says so. |
| Attempts | `RestartRetryLimit` (default 3, range 0-10) retries in addition to the first attempt. In Graceful mode only one attempt is made. |
| Cooldown | `RestartRetryCooldownMinutes` (default 30, range 5-1440) before a new countdown. |
| After the limit | Automatic restarts are suspended for the cycle (state `RestartPending`). Critical reminders continue and the failure is reported. The suspension ends early when the policy allows more attempts or changes the effective mode, and after an update of the product. |
| Another shutdown is scheduled | Windows refuses every request until then (error 1190). A new countdown follows after the cooldown. It does not count as an attempt. |

## When the policy changes during a countdown

The service reads the policy before every decision and uses a changed one as soon as it has stayed the same for ten seconds, because Intune and Group Policy write value by value. Until then no automatic restart begins. If the policy then gives more time or no longer allows the restart, the countdown ends without one (event 1502). A restart that the user scheduled stays.

## Reboot-loop protection

Automatic restarts are blocked for 24 hours when **either** condition is met (event 1603):

* six automatic restarts were requested in the last 24 hours;
* the last two automatic restarts were each requested less than 60 minutes after boot, and the new one would be too.

User-initiated restarts are not counted. Windows Update, Intune and Configuration Manager restarts are never cancelled and are not part of this protection.

## Countdown window

During the countdown the reminder window shows a large timer (minutes and seconds under 10 minutes). A countdown that ran while the device was asleep or while nobody was signed in has warned nobody: it is shown again for at least five minutes before the restart. `FinalCountdownVisibility` decides whether the user can minimize or close it; see [Notifications](Notifications). If the reminder program does not run in a session, for example because other software blocks it, Windows itself shows a message with the time of the restart after one minute (event 2101). Screen readers hear the countdown once per minute ([Accessibility](Accessibility)).

## Related

* Per-setting details: [Policy reference](Policy-Reference).
* Safe defaults and the three-key interlock: [Restart modes](Restart-Modes).
* Try the arithmetic without a device: [Testing and simulation](Testing-and-Simulation).
