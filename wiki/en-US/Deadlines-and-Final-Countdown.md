# Deadlines and Final Countdown

Português (Brasil): [Prazos e contagem final](Prazos-e-Contagem-Final)

The deadline is the moment of the automatic restart and the time that every reminder shows. The final countdown is the visible period before it. This page defines both, lists the floors that protect users who have just met the product, explains overdue devices, user-scheduled restarts, retries and reboot-loop protection. All times are cycle time (monotonic), not wall-clock time.

## Definitions

| Term | Definition |
|---|---|
| Warning threshold | `WarningThresholdHours` (default 120): uptime after which the first reminder is shown. Must be lower than the maximum uptime. |
| Absolute deadline | Last valid boot plus `MaximumUptimeHours` (default 168, range 4-8760), raised by the floors below. |
| Deadline | **The moment of the automatic restart, and the time that every reminder shows.** It is the absolute deadline until the user takes the last snooze. Then it is the end of that snooze plus the final countdown, if that is earlier. |
| Final countdown | `FinalCountdownMinutes` (default 15, range 5-240): the last, visible phase before the deadline. The restart comes when it ends. |
| Snoozes | Never go beyond the start of the final countdown; the last snooze is shortened when needed. See [Snooze strategies](Snooze-Strategies). |

The deadline only restarts a device in the modes with automatic restarts. In the other modes it is only calculated, users see it only in notification-only mode, and it is always the absolute deadline: used-up snoozes do not bring it forward.

## Floors

Floors protect users from a restart they could not have seen coming. They can only push the deadline later, and they also hold when the snoozes are used up.

| Floor | Setting (default) | Effect |
|---|---|---|
| Minimum notice | `MinimumNoticeHours` (4) | The first reminder precedes the restart by at least the larger of this notice and the final countdown. It counts from the moment the first reminder is due, also when nobody is signed in or a meeting holds the reminder back; not during a weekend without reminders ([Maintenance windows](Maintenance-Windows)), and not while the user has scheduled the restart. |
| First installation grace | `FirstInstallGraceHours` (24) | After installation, or after state recovery, an automatic restart cannot come earlier than this, also when the device restarts in the meantime. Protects devices that already exceed the maximum uptime when the product arrives. |
| Post-resume grace | `PostResumeGraceMinutes` (30) | After the device resumes from sleep or hibernation, no automatic restart comes before this time. |
| Post-logon grace | `PostLogonGraceMinutes` (30) | After a user signs in, no automatic restart comes before this time. A device is never restarted right after a sign-in without warning. |

Resume and sign-in grace can put the restart off **three times per cycle** (event 1014), which prevents endless postponement by repeated sleep or sign-in. A resume and the sign-in within five minutes after it are one return and count once; the longer of the two periods applies. A return that does not put the restart off does not count.

### When the reminders start over

The minimum notice is a promise to a user who was told that the device restarts by itself. The reminders of a cycle therefore start over, with all snoozes and the whole minimum notice, when:

* the policy begins to restart devices automatically after a time in which it only showed reminders (notification only, or `MandatoryRestart = 0`). Event 1103 says so. After audit mode or `Enabled = 0` the first reminder begins the notice in the same way;
* the uptime is below the warning threshold again, because the policy gives more time or because the Windows update that brought the cycle forward does not wait for a restart any more;
* an update of the product finds a cycle in which the previous version could not restart the device.

## Overdue devices

A device is overdue when its first reminder comes at or after the point where the countdown would already have started (for example it was asleep, or the product was just installed). `OverdueBehavior` decides what happens:

| Value | Name | Behavior |
|---|---|---|
| 0 (default) | GraceThenCountdown | The minimum notice applies and the remaining snoozes are available, shortened so they end before the countdown. |
| 1 | FinalCountdownAfterGrace | No snooze. The restart comes after the post-logon grace period or the final countdown, whichever is longer, counted from the first reminder. The countdown is the last part of that time. |

If the policy later gives the device more time, it is not overdue any more, and its snoozes are back.

## When the countdown starts

The final countdown starts `FinalCountdownMinutes` before the deadline. So it begins in one of these cases:

1. **The absolute deadline is near**: elapsed time reaches the absolute deadline minus `FinalCountdownMinutes`.
2. **The snoozes are exhausted**: the count limit is reached and the last snooze has ended. For the Balanced profile with a user who snoozes every time, this is at about 135.5 h, well before the 168 h of the absolute deadline. See [How the restart cycle works](How-the-Restart-Cycle-Works).

Before the countdown starts, and again when it ends, the service checks the gates: reboot-loop protection, Windows already shutting down, a missing user session (see below), the maintenance calendar and the exceptions. If a gate blocks, the countdown is not started, or it is cancelled (event 1502). The state becomes `DeferredByException`, and the line *Deferral* of `status` and the service log name the reason. See [Exceptions and deferrals](Exceptions-and-Deferrals) and [Maintenance windows](Maintenance-Windows).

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
| 0 (default) | RestartAtDeadline | The device restarts at the deadline without a countdown, because nobody can be warned. Somebody who signs in before that still gets one. The calendar and exceptions apply unless the absolute deadline wins. |
| 1 | WaitForUser | Nothing happens until a user signs in. Then the post-logon grace period and the countdown apply. |

## User-scheduled restart

With `AllowUserScheduledRestart = 1` (default) the dialog shows **Schedule**. The user picks a time at least 15 minutes ahead and not after the deadline that the reminder shows. The offered slots are the first half-hour mark at least 15 minutes away, then 1, 2, 4 and 8 hours after it, and 08:00 local time the next day, up to six slots, all before the deadline.

* Scheduling does not consume a snooze and does not move the deadline. Until the countdown there are no more reminders and there is nothing to postpone.
* The final countdown starts at the chosen time minus the countdown and ends in a restart at the chosen time.
* Until the restart begins the user can cancel the schedule in the reminder window (event 1304). The normal reminders come back, and a snooze that was still running goes on.
* A user-scheduled restart is the user's own choice, so the calendar and exceptions do not defer it.
* If the deadline moves before the chosen time, because the policy changes or a pending Windows update brings the cycle forward, the service cancels the chosen time (event 1304) and reminds the user at once.
* If an application blocks **Restart now** during the countdown of a scheduled restart, that countdown goes on.
* The chosen time survives an update of the product, and a shutdown that the policy does not accept as a restart ([Boot detection and Fast Startup](Boot-Detection-and-Fast-Startup)).

## Restart confirmation, failure and retries

| Rule | Value |
|---|---|
| Confirmation | A restart is confirmed only by a new kernel boot. Without one after **10 minutes** (3 minutes when the user asked for it), the attempt counts as failed (event 1602) and the reminder says so. |
| Attempts | `RestartRetryLimit` (default 3, range 0-10) retries in addition to the first attempt. In Graceful mode only one attempt that Windows accepted is made; a request that Windows refused is repeated as in Mandatory. |
| Cooldown | `RestartRetryCooldownMinutes` (default 30, range 5-1440) before a new countdown. |
| After the limit | Automatic restarts are suspended for the cycle (state `RestartPending`). Critical reminders continue and the failure is reported. The suspension ends early when the policy allows more attempts or changes the effective mode, and after an update of the product. |
| Another shutdown is scheduled | Windows refuses the service while another program or user has a shutdown scheduled (error 1190). The service waits for that shutdown: a new countdown follows after the cooldown, and the refusal does not count as an attempt. If the shutdown has not come **24 hours** after the first refusal, the next automatic restart takes its place. A restart that a user asks for takes its place at once. For devices with several people signed in, see [Known limitations](Known-Limitations). |

## When the policy changes during a countdown

The service reads the policy before every decision and uses a changed one as soon as it has stayed the same for ten seconds, because Intune and Group Policy write value by value. Until then no automatic restart begins. If the policy then gives more time or no longer allows the restart, the countdown ends without one (event 1502). A restart that the user scheduled stays, unless the policy now sets audit mode or disables the product: then it is cancelled (event 1304).

## Reboot-loop protection

Automatic restarts are blocked for 24 hours when **either** condition is met (event 1603):

* six automatic restarts were requested in the last 24 hours;
* the last two automatic restarts were each requested less than 60 minutes after boot, and the new one would be too.

User-initiated restarts are not counted. Windows Update, Intune and Configuration Manager restarts are never cancelled and are not part of this protection.

## Countdown window

During the countdown the reminder window shows a large timer (minutes and seconds under 10 minutes). A countdown that ran while the device was asleep or while nobody was signed in has warned nobody: it is shown again for at least five minutes before the restart. This holds for one hour of use after the first of these extensions. After that, somebody who comes back gets one minute, so that a device that is interrupted again and again restarts in the end. `FinalCountdownVisibility` decides whether the user can minimize or close it; see [Notifications](Notifications). If the reminder program does not run in a session, for example because other software blocks it, Windows itself shows a message with the time of the restart after one minute (event 2101). Screen readers hear the countdown once per minute ([Accessibility](Accessibility)).

## Related

* Per-setting details: [Policy reference](Policy-Reference).
* Safe defaults and the three-key interlock: [Restart modes](Restart-Modes).
* Try the arithmetic without a device: [Testing and simulation](Testing-and-Simulation).
