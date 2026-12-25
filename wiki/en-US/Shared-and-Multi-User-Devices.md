# Shared and Multi-User Devices

Português (Brasil): [Dispositivos compartilhados e multiusuário](Dispositivos-Compartilhados)

A restart ends the session of everybody. This page explains what the product does when several people use one computer, at the same time or one after the other, and which settings fit.

## How it works

| Topic | Behavior |
|---|---|
| Cycle | One for each computer. Uptime, deadline, postponements and the exception budget belong to the computer, not to a person |
| Reminders | Everybody who is signed in gets them in their own session and in the language of their Windows |
| Postpone, schedule | Everybody who gets reminders can do it, and it counts for all. Closing or ignoring a reminder changes nothing for the others, unless `IgnoredNotificationBehavior = 1` lets an ignored one use up a postponement |
| Restart now | Restarts the computer for all. When other people are signed in, the window always asks first and says that their sessions end too, even if `ConfirmRestartNow` is off |
| Final countdown | Visible in every session at the same time |
| Logs and events | Each notification and each action is recorded with the name of the person ([Event IDs](Event-IDs)) |

## Settings

| Setting | Values (default first) |
|---|---|
| `SharedDeviceBehavior` | **0** NotifyAllSessions: everybody gets reminders. 1 NotifyConsoleOnly: only the person at the screen gets reminders and can act. 2 DeferWhileMultipleUsers: everybody gets reminders, and the automatic restart waits while more than one person is signed in |
| `LockedSessionBehavior` | **1** DeferWhileLocked: waits while all sessions are locked. 0 ContinueCountdown: does not wait |
| `NoUserBehavior` | **0** RestartAtDeadline: when nobody is signed in, restarts at the deadline without a countdown. 1 WaitForUser: waits until somebody signs in, then a grace period and the countdown follow |
| `DeferDuringRdp` | **0** Off. 1: waits while a remote session is active |

DeferWhileMultipleUsers, DeferWhileLocked and DeferDuringRdp are exceptions like the others. Two limits apply to them:

* The budget `MaximumExceptionMinutes` (120 minutes for each cycle). When it is used up, the restart no longer waits.
* The absolute deadline. With `DeadlinePrecedence = 0` (default) it does not wait for exceptions or maintenance windows; with `1` it does ([Exceptions and deferrals](Exceptions-and-Deferrals)).

## The SharedDevices profile

One cycle, three postponements, reminders for everybody and restarts only at night. All values: [Reference profiles](Reference-Profiles).

| Value | Data |
|---|---|
| `MaximumUptimeHours`, `WarningThresholdHours` | 168, 120 |
| `SnoozeSequence`, `MaximumSnoozes` | `240,120,60`, 3 |
| `FinalCountdownMinutes` | 15 |
| `SharedDeviceBehavior` | 2 |
| `MaintenanceWindowEnabled`, `MaintenanceStartTime`, `MaintenanceEndTime` | 1, `22:00`, `05:00`, every day |
| `DeadlinePrecedence` | 1 |
| `NoUserBehavior` | 0 |

With this profile the night window counts more than the deadline: a computer that is off every night never restarts automatically, although a full shutdown counts as a restart. Watch the compliance state ([Status and reporting](Status-and-Reporting)).

Try the profile on any computer; nothing is restarted. The simulation knows one person, so it does not show the waiting for several people:

```powershell
.\RebootManager.Diagnostics.exe simulate --profile SharedDevices --days 14
```

## Which settings for which computer

| Computer | Suggestion |
|---|---|
| Reception, laboratory, classroom, shifts | SharedDevices, with a window in which nobody works |
| Kiosk that signs in by itself | A night window and `NoUserBehavior = 0`. `FinalCountdownVisibility = 0` keeps the countdown in front |
| Computer with fast user switching | SharedDevices, or the default with a short list of postponements: each person can use them up for the others |
| Computer that people also use remotely | `DeferDuringRdp = 1`. Do not use NotifyConsoleOnly there: remote users would not get any reminder |

Use a group of **devices** for shared computers and give it a policy of its own ([Rollout strategy](Rollout-Strategy)). Tell people that a postponement and *Restart now* count for all.

## What Windows does with several people

Windows refuses the usual restart request while more than one person is signed in (error 1191). The service then uses an older function of Windows without that check. This was tested with two people signed in at the same time on Windows Server 2022 and 2025; Windows 10 and 11 with fast user switching were not tested ([Validation](https://github.com/sesantanajr/Intune-RebootManager/blob/main/VALIDATION.md)).

That function cannot take the place of a shutdown that somebody else has scheduled, for example with `shutdown.exe` (error 1190). With several people signed in, only a restart that closes the apps by force (`RestartBehavior = 2`) can do that ([Known limitations](Known-Limitations)).

The product does not sign people out and does not save their work. Windows asks the apps to close, as in any other restart ([Restart modes](Restart-Modes)).
