# Maintenance Windows

Português (Brasil): [Janelas de manutenção](Janelas-de-Manutencao)

Three calendar rules can move an automatic restart to a convenient time: a maintenance window, active hours and a weekend pause. They gate the start and the end of the automatic final countdown (and a restart when no user is signed in), so they are evaluated only in the automatic restart modes ([Restart modes](Restart-Modes)). They do not stop reminders, except the weekend pause. This page lists the settings, how they combine, and how they interact with the deadline.

## Settings

| Rule | Registry values | Default | Notes |
|---|---|---|---|
| Maintenance window | `MaintenanceWindowEnabled` | 0 | Restricts automatic restarts to the allowed days and hours. |
| | `AllowedDays` | `Mon,Tue,Wed,Thu,Fri,Sat,Sun` | Comma-separated, three-letter English day names. |
| | `MaintenanceStartTime` | `22:00` | Local time, `HH:mm`, 24 h. |
| | `MaintenanceEndTime` | `05:00` | Local time, `HH:mm`, 24 h. The window may cross midnight. |
| Active hours | `ActiveHoursStart`, `ActiveHoursEnd` | 8 and 17 | Hours 0-23. Applied only when at least one of the two values is configured. |
| Weekend | `WeekendBehavior` | 0 (Normal) | 1 (PauseReminders) pauses reminders on Saturday and Sunday. |
| Precedence | `DeadlinePrecedence` | 0 (DeadlineWins) | 1 (WindowsAndExceptionsFirst) makes the calendar binding at the deadline. |
| User scheduling | `AllowUserScheduledRestart` | 1 | Lets the user pick the restart time. |

## How the rules work

* Times are local time on the device. A time-zone or daylight-saving change never moves a deadline, but the calendar is evaluated in the current local time.
* **Maintenance window**: the restart is allowed when the local time is inside the window on an allowed day. A window that crosses midnight belongs to the day on which it starts: `22:00` to `05:00` with `Mon` allowed covers Monday 22:00 to Tuesday 05:00.
* **Active hours**: the restart is blocked when the local hour is inside the active hours. If start is greater than end, the range wraps over midnight (for example 22 to 6). Start and end must differ.
* **Weekend**: with `PauseReminders`, no reminders are issued on Saturday and Sunday (reminders during a running final countdown are not paused), and the weekend counts as a block for starting the countdown and for the restart. A deadline that passes on the weekend is then handled on Monday, unless the deadline wins (see below). When the warning threshold passes on a weekend, the first reminder comes on Monday at 00:00, and the minimum notice counts from there. So a device whose user got no reminder before the weekend is not restarted on that weekend, even when the deadline wins.
* The first rule that blocks is reported as the reason, in this order: `Weekend`, `ActiveHours`, `MaintenanceWindow`.
* When a rule blocks, the service finds the next allowed time (checked in 5-minute steps, up to 8 days ahead) and waits for it; the state is `DeferredByException`, and the reason is shown to the user, on the line *Deferral* of `status` and in the service log.
* These are the product's own active hours. Windows Update active hours are not changed.

## The deadline and the calendar

With the default `DeadlinePrecedence = 0` (DeadlineWins), at the **absolute deadline** (`MaximumUptimeHours`) the countdown runs even outside the maintenance window, during active hours and on weekends. The window then only shapes restarts that start before the absolute deadline, for example when the snoozes are exhausted. To make the window binding even at the deadline, set `DeadlinePrecedence = 1`. The SharedDevices profile does this together with a 22:00-05:00 window ([Reference profiles](Reference-Profiles)).

With `WindowsAndExceptionsFirst` a device can stay unrestarted past the nominal deadline while the window is closed. Exceptions are still limited by `MaximumExceptionMinutes`, but the calendar itself has no budget, so design the window to open regularly. See [Deadlines and final countdown](Deadlines-and-Final-Countdown).

A restart the user schedules is not held by the calendar: the user picked the time. The scheduling dialog offers times before the deadline only.

## Validation

* `AllowedDays`, `MaintenanceStartTime` and `MaintenanceEndTime` must have the documented formats when the window is enabled. A bad value makes the policy **invalid** (no automatic restart until fixed).
* Start equal to end is an error ("the maintenance window has no duration").
* A window shorter than the final countdown plus 15 minutes produces a warning.
* Active hours with start equal to end are an error.

Check a configuration with `RebootManager.Diagnostics.exe validate-policy` or `Test-Configuration.ps1` ([Diagnostics CLI](Diagnostics-CLI), [Scripts reference](Scripts-Reference)).

## Example: night window for desktops

| Value | Data |
|---|---|
| `MaintenanceWindowEnabled` | 1 |
| `AllowedDays` | `Mon,Tue,Wed,Thu,Fri` |
| `MaintenanceStartTime` | `22:00` |
| `MaintenanceEndTime` | `05:00` |
| `DeadlinePrecedence` | 1 |

Remember that the window only chooses the restart moment. Users still receive reminders during the day and can restart earlier on their own. For shared computers see [Shared and multi-user devices](Shared-and-Multi-User-Devices).
