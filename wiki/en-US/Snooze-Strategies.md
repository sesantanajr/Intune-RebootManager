# Snooze Strategies

Português (Brasil): [Estratégias de adiamento](Estrategias-de-Adiamento)

A snooze postpones the next reminder; it never postpones the deadline. This page describes the five strategies, how snooze durations are chosen and shortened, how user-selected durations work, and what counts as a snooze. Snoozes are counted per device, not per user, and are kept across service restarts and upgrades.

## Settings

| Setting | Registry value | Default | Range |
|---|---|---|---|
| Enable snooze | `SnoozeEnabled` | 1 | 0-1 |
| Strategy | `SnoozeStrategy` | 0 (Progressive) | 0 Progressive, 1 Fixed, 2 DeadlineOnly, 3 NoSnooze, 4 AuditOnly |
| Sequence (minutes) | `SnoozeSequence` | `480,240,120,60,30` | up to 200 characters |
| Maximum snoozes | `MaximumSnoozes` | 5 | 0-20 |
| Minimum snooze duration | `MinimumSnoozeMinutes` | 15 | 5-240 |
| Allow user-selected snooze | `AllowUserSelectedSnooze` | 0 | 0-1 |
| Ignored reminder behavior | `IgnoredNotificationBehavior` | 0 (RemindAgain) | 0 RemindAgain, 1 ConsumeSnooze |
| Ignored reminder timeout (minutes) | `IgnoredNotificationTimeoutMinutes` | 10 | 1-240 |
| Reminder repeat interval (minutes) | `NotificationRepeatMinutes` | 30 | 5-1440 |

## Strategies

Examples use the default sequence `480,240,120,60,30` and `MaximumSnoozes = 5`.

| Strategy | Duration of each snooze | Count limit | Notes |
|---|---|---|---|
| Progressive (0) | Follows the sequence in order: 8 h, 4 h, 2 h, 1 h, 30 min | `MaximumSnoozes` | If `MaximumSnoozes` is larger than the sequence, the last value is reused. If it is smaller, only the first values are used. |
| Fixed (1) | Always the first value of the sequence (8 h) | `MaximumSnoozes` | |
| DeadlineOnly (2) | Always the first value of the sequence | None. The dialog shows "No limit". | Bounded only by the deadline. |
| NoSnooze (3) | None | 0 | Reminders and the final countdown only. |
| AuditOnly (4) | None | Not applicable | Forces audit mode: nothing is shown and nothing is restarted. |

`SnoozeEnabled = 0` has the same effect as NoSnooze: the user can only restart now or schedule a restart (when allowed). **No strategy allows infinite snoozes.** The absolute deadline always applies.

## How a snooze duration is chosen

1. The nominal duration comes from the strategy (see above).
2. It is shortened so that the snooze ends no later than the start of the final countdown: `deadline - FinalCountdownMinutes`.
3. If the shortened duration is below `MinimumSnoozeMinutes`, no snooze is offered; the reminders go on until the final countdown starts.
4. When the snooze ends, the next reminder is due immediately.

With the last snooze the deadline in the reminder changes: in the automatic restart modes the restart follows that snooze, so the deadline is now its end plus the final countdown. The window and the notification say so before the click: "This is the last postponement. When it ends, your computer restarts after a countdown." The floors still hold ([Deadlines and final countdown](Deadlines-and-Final-Countdown#floors)): the minimum notice or the time after a sign-in can put the restart later, and reminders fill the time in between.

The button label shows the duration, for example "Postpone 8 hours", unless you replace it with a custom label ([Message variables](Message-Variables)).

## Validation rules for the sequence

The service marks the policy **invalid** (so no automatic restart happens) when:

* the sequence is not a comma-separated list of 1 to 20 whole numbers between 1 and 10080 minutes, and the current strategy uses it;
* the strategy is Progressive and the sequence is not strictly decreasing.

It only warns (see `validate-policy` in [Diagnostics CLI](Diagnostics-CLI)) when `MaximumSnoozes` is larger or smaller than the sequence length, when every snooze is shorter than `MinimumSnoozeMinutes`, when `MaximumSnoozes` is 0 and when the first snooze is longer than the warning period.

## User-selected snooze

With `AllowUserSelectedSnooze = 1`, the Postpone button opens a list. The list contains the standard options 15 min, 30 min, 1 h, 2 h, 4 h, 8 h and 24 h that are at least `MinimumSnoozeMinutes` and not longer than the current maximum, plus the current maximum itself. Each choice consumes **one** snooze, however short it is. The service accepts only the offered options and rejects any other duration.

## What counts as a snooze

| Action | Consumes a snooze |
|---|---|
| Postpone or "Remind me later" button, or the toast Postpone action | Yes |
| Closing the reminder window | No. The reminder returns after `NotificationRepeatMinutes`, or at the end of a snooze that somebody else has taken. |
| Ignoring the window for `IgnoredNotificationTimeoutMinutes` | No with `RemindAgain`; one snooze with `ConsumeSnooze` (when a snooze is available) |
| Scheduling a restart | No |
| Several clicks on Postpone | Only one. A second request while a snooze runs is rejected ("A snooze is already running"). |

During the final countdown a snooze is rejected ("The final countdown cannot be snoozed"). While the user has a restart scheduled there is nothing to postpone: a snooze is not offered, and one that is running waits. It goes on when the user cancels the schedule.

## Choosing a strategy

| Goal | Suggestion |
|---|---|
| Give users room early, tighten as the deadline nears | Progressive with a decreasing sequence (default) |
| Predictable fixed postponements | Fixed |
| Let users postpone freely but keep the deadline | DeadlineOnly |
| Reminders and a countdown only | NoSnooze |

The reference profiles use these sequences: Relaxed `1440,720,480,240,120,60`, Balanced `480,240,120,60,30`, Strict `240,120,60,30`, Critical `120,60,30`, SharedDevices `240,120,60`. See [Reference profiles](Reference-Profiles).

Snoozes are recorded in the log with event IDs 1300-1302, scheduled and cancelled restarts with 1303 and 1304 ([Event IDs](Event-IDs)), and `SnoozesUsed` and `SnoozesRemaining` are published in the status key ([Status and reporting](Status-and-Reporting)). For the effect on the deadline, see [Deadlines and final countdown](Deadlines-and-Final-Countdown).
