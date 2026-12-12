# Shared and Multi-User Devices

Português (Brasil): [Dispositivos compartilhados e multiusuário](Dispositivos-Compartilhados)

A restart affects every session on a device, so the product keeps **one cycle per device** and lets you choose how reminders reach several users and when the restart may happen. This page explains how sessions, snoozes and exceptions behave on shared computers, kiosks, labs and multi-session hosts, which settings to use and what is not covered. Windows Server and multi-session editions are not among the tested platforms.

## How the product treats several users

| Topic | Behavior |
|---|---|
| Cycle | One cycle per device. Uptime, deadline, snoozes and the exception budget belong to the device, not to a user. |
| Snoozes | Counted per device. A snooze by one user uses one of the shared snoozes. |
| Agents | The service starts one user agent in each eligible session (one agent per session, single-instance mutex). Each agent shows reminders in its own session. |
| Actions | Any signed-in interactive user can snooze, schedule or restart now. A restart ends all sessions on the device. |
| Identity | The service identifies each caller from the pipe handle, so a user cannot act on behalf of another ([Security model](Security-Model)). |
| Logs | Notification events name the user and the channel ([Event IDs](Event-IDs)). |

## Settings

| Setting | Registry value | Default | Values |
|---|---|---|---|
| Shared device behavior | `SharedDeviceBehavior` | 0 | 0 NotifyAllSessions, 1 NotifyConsoleOnly, 2 DeferWhileMultipleUsers |
| Locked session behavior | `LockedSessionBehavior` | 1 | 0 ContinueCountdown, 1 DeferWhileLocked |
| No user behavior | `NoUserBehavior` | 0 | 0 RestartAtDeadline, 1 WaitForUser |
| Deadline precedence | `DeadlinePrecedence` | 0 | 0 DeadlineWins, 1 WindowsAndExceptionsFirst |
| Maintenance window | `MaintenanceWindowEnabled` and related | 0 | See [Maintenance windows](Maintenance-Windows) |

* **NotifyAllSessions (0)**: every session with an eligible user receives reminders.
* **NotifyConsoleOnly (1)**: only the console session is notified; remote sessions are not.
* **DeferWhileMultipleUsers (2)**: reminders go to all sessions, and the automatic restart is deferred (reason `MultipleUsers`) while more than one distinct user is signed in. The deferral counts against the exception budget `MaximumExceptionMinutes` (default 120 minutes per cycle). When the budget is used up, exceptions are ignored for the rest of the cycle ([Exceptions and deferrals](Exceptions-and-Deferrals)).

## Locked sessions and no user

* With `LockedSessionBehavior = 1` (default) the countdown waits while every session is locked, within the exception budget. With `0` the countdown proceeds even when all sessions are locked.
* With no user signed in and `NoUserBehavior = 0` the device restarts at the deadline without a countdown, because nobody can be warned; the calendar and exceptions apply unless the absolute deadline wins. With `1` it waits for a user to sign in and then applies the post-logon grace period and the countdown ([Deadlines and final countdown](Deadlines-and-Final-Countdown)).

## SharedDevices profile

The reference profile for shared computers combines one counter, all sessions notified and restarts in a night window:

| Value | Data |
|---|---|
| `MaximumUptimeHours` / `WarningThresholdHours` | 168 / 120 |
| `SnoozeSequence` / `MaximumSnoozes` | `240,120,60` / 3 |
| `FinalCountdownMinutes` | 15 |
| `SharedDeviceBehavior` | 2 (DeferWhileMultipleUsers) |
| `MaintenanceWindowEnabled`, `AllowedDays`, `MaintenanceStartTime`, `MaintenanceEndTime` | 1, every day, `22:00`, `05:00` |
| `NoUserBehavior` | 0 (RestartAtDeadline) |
| `DeadlinePrecedence` | 1 (WindowsAndExceptionsFirst) |
| `AuditMode`, `ManagementMode`, `MandatoryRestart` | 0, 2, 1 |

See [Reference profiles](Reference-Profiles). With `DeadlinePrecedence = 1` the night window is binding even at the deadline, so a device that is never idle in the window can stay unrestarted past the nominal deadline; monitor the compliance state ([Status and reporting](Status-and-Reporting)).

## Kiosks and labs

| Scenario | Suggested approach |
|---|---|
| Kiosk with an automatic sign-in | Maintenance window at night and `NoUserBehavior = 0`. `FinalCountdownVisibility = 0` keeps the countdown window on top if someone is present. |
| Computer lab with changing students | SharedDevices profile; a night window; short snooze sequence; notify the console session (`SharedDeviceBehavior = 1`) if remote sessions should not be interrupted. |
| Remote desktop hosts | `DeferDuringRdp = 1` defers the restart while a remote session is active. Windows Server is untested ([Known limitations](Known-Limitations)). |

## Things to know

* One user's snooze affects everyone: communicate the policy to all users of the device.
* Reminders reach the users who are signed in at that moment; a user who signs in later gets the current reminder and, when a sign-in grace applies, a delay before the countdown can end in a restart ([Deadlines and final countdown](Deadlines-and-Final-Countdown)).
* The product does not save work or log users off before the restart. It relies on the normal Windows shutdown, which asks apps to close; `RestartBehavior = 2` forces them ([Restart modes](Restart-Modes)).
* Fast Startup affects shared devices like any other device ([Boot detection and Fast Startup](Boot-Detection-and-Fast-Startup)).
