# Exceptions and Deferrals

Português (Brasil): [Exceções e adiamentos automáticos](Excecoes)

Some situations make a restart a bad idea: a presentation, a meeting, a low battery. They hold the restart that follows the last postponement; at the absolute deadline the restart comes anyway, unless you set `DeadlinePrecedence = 1`. This page explains the two separate mechanisms that respect them, how each exception is detected, the per-cycle budget that keeps exceptions from postponing a restart forever, and how deferrals are reported. Exceptions never cancel Windows Update, Intune or Configuration Manager restarts.

## Two mechanisms

| Mechanism | What it holds | Where it runs | Budget |
|---|---|---|---|
| **Reminder hold** | The *display* of a reminder (toast or window) while a presentation, a full-screen app or a meeting is detected | User agent | None. Never applies in the Critical stage or the final countdown. |
| **Restart deferral** | The final countdown and the automatic restart | Service engine | `MaximumExceptionMinutes` per cycle (default 120). |

The restart deferral is evaluated only in the automatic restart modes, because only they start a countdown. The reminder hold applies to reminders in every mode that shows reminders. The reminder hold is controlled by `DeferDuringPresentation`, `DeferDuringFullScreen` and `DeferDuringMeetings`. A held reminder is shown again when the condition clears.

## Exceptions that defer the restart

| Exception (reason in logs) | Setting (default) | How it is detected |
|---|---|---|
| `Presentation` | `DeferDuringPresentation` (1) | Shell notification state "presentation mode" (`SHQueryUserNotificationState`), read by the agent in the user session. |
| `FullScreen` | `DeferDuringFullScreen` (0) | Shell notification state "busy" or "Direct3D full screen", read by the agent. |
| `Meeting` | `DeferDuringMeetings` (1) | Heuristic: an app whose name contains teams, zoom, webex, ciscocollabhost, atmgr, msteams or ms-teams is currently using the microphone (Windows microphone consent records). No content, title, audio or video is read. |
| `RemoteDesktop` | `DeferDuringRdp` (0) | An active session that uses a remote protocol. |
| `OnBattery` | `DeferOnBattery` (0) | The device runs on battery. |
| `LowBattery` | `MinimumBatteryPercent` (20, 0 turns it off) | On battery below the percentage; used when `DeferOnBattery` is off. |
| `CriticalApplication:<name>` | `DeferDuringCriticalApps` (0) and `CriticalProcesses` | A process with a listed name runs in any session. |
| `SessionLocked` | `LockedSessionBehavior` (1 = DeferWhileLocked) | Every user session is locked. With 0 (ContinueCountdown) the countdown ends in a restart even if all sessions are locked. |
| `MultipleUsers` | `SharedDeviceBehavior` = 2 (DeferWhileMultipleUsers) | More than one distinct user is signed in. See [Shared and multi-user devices](Shared-and-Multi-User-Devices). |
| `WindowsInstaller` | Always evaluated | Windows Installer is running a transaction (its `Global\_MSIExecute` mutex is held). |

An agent reads the presentation, full-screen and microphone signals only if your policy uses them: with an exception off, its signal is not even looked at. Signals reported by user agents are valid for 3 minutes. Agents check them every minute and report them when they change and at least every 2 minutes. Process names are listed without paths or wildcards, comma-separated, with or without `.exe`.

## The exception budget

`MaximumExceptionMinutes` (default 120, range 0-1440) is the total time per cycle that exceptions may defer the countdown or restart.

* While an exception is active, the time it holds is added to the consumed budget and the restart is deferred (event 1400).
* Time in which something else holds the restart does not count: the calendar, a missing user (`NoUserBehavior` = 1) or the protection
  against restart loops.
* When the budget is used up, exceptions are ignored for the rest of the cycle (event 1401) and the countdown proceeds.
* `0` disables **all** exceptions, including the always-on Windows Installer check.
* The service re-checks exceptions about every 5 minutes while deferring.

## Calendar and precedence

The maintenance window, active hours and weekend rules can also defer a restart; they are described on [Maintenance windows](Maintenance-Windows). With `DeadlinePrecedence = 0` (DeadlineWins, default), at the absolute deadline the countdown runs regardless of the calendar and exceptions. With `1` (WindowsAndExceptionsFirst) it waits for an allowed time and for exceptions to end, still limited by the budget. A countdown started because the snoozes are exhausted is *before* the absolute deadline, so it respects the calendar and exceptions in both cases.

Some gates always apply: reboot-loop protection, Windows already shutting down, and `NoUserBehavior = WaitForUser` without a signed-in user.

## What the user sees

In automatic modes the reminder window shows a note such as "Automatic restart on hold: meeting in progress". The service reports a reason code (`Exception:<names>` with one or more of the exception names above, `Weekend`, `ActiveHours`, `MaintenanceWindow`, `RebootLoopProtection`, `SystemShuttingDown` or `WaitingForUserSession`) and the agent shows it as text in the user's language; an unknown code is shown as it is. The state is `DeferredByException` and the reason is shown as `Deferral` in the diagnostics `status` output ([Diagnostics CLI](Diagnostics-CLI)).

## Limits

* Meeting detection is a heuristic. Other apps, or a meeting without microphone use, are not detected.
* Focus assist and Do not disturb cannot be detected by desktop apps ([Notifications](Notifications)).
* The exceptions apply to the automatic restart. A restart the user starts or schedules is the user's decision and is not deferred.

See [Known limitations](Known-Limitations), and [Event IDs](Event-IDs) for 1400 and 1401.
