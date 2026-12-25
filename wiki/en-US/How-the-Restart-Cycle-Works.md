# How the Restart Cycle Works

Português (Brasil): [Como funciona o ciclo de reinicialização](Como-Funciona-o-Ciclo)

A restart cycle starts at the last valid boot and ends at the next one. In between, the service moves through a fixed set of states and the user agent shows reminders that match the current stage. This page follows one cycle from start to finish and lists the states, the stages and the events that trigger an evaluation. Settings are named by their registry value; see [Policy reference](Policy-Reference).

## The cycle at a glance

```mermaid
flowchart LR
  A[Last valid boot] --> B[Monitoring]
  B -->|warning threshold, 120 h| C[Reminders and snoozes]
  C -->|"only with automatic restarts: 15 min before the deadline, or after the last snooze"| D[Final countdown, 15 min]
  D --> E[Restart]
  E --> A
```

The thresholds shown are the defaults. The deadline defaults to 168 hours (`MaximumUptimeHours`).

## Phases

| Phase | What happens | Visible to the user |
|---|---|---|
| 1. Boot | The service recognizes a new kernel session (or an accepted Fast Startup boot) and starts a new cycle. Snooze counters, exception budget and grace extensions are cleared; what is left of the first-installation grace goes on. See [Boot detection and Fast Startup](Boot-Detection-and-Fast-Startup). | No |
| 2. Monitoring | Uptime is measured below `WarningThresholdHours` (default 120). Status is published; no agent is started. | No |
| 3. Warning phase | The warning threshold is reached. The first reminder is due immediately (on Monday, if weekends are without reminders), and snoozes become available. Reminders repeat every `NotificationRepeatMinutes` (default 30) while no snooze runs. | Toast or reminder window |
| 4. Snoozes | The user postpones. The next reminder is due when the snooze ends. See [Snooze strategies](Snooze-Strategies). | Reminder at snooze end |
| 5. Final countdown | Starts `FinalCountdownMinutes` (default 15) before the deadline: at the maximum uptime minus the countdown, or earlier when the snoozes are used up and the last one has ended. No snooze is possible any more. | Reminder window with the countdown |
| 6. Restart | Only in Enforce mode, and only if the policy still allows it: the service requests the restart. | Windows restart |
| 7. Confirmation | A new kernel boot confirms the restart. Without one after 10 minutes (3 minutes when the user asked for the restart) the attempt counts as failed, the user is told, and the retry rules apply. | No |

Audit mode stops after phase 2 in practice: the engine calculates the deadline and logs when the warning threshold and the deadline would have been reached, but shows nothing and restarts nothing. Notification-only mode runs phases 3 and 4 (reminders and snoozes) but never starts the final countdown and never requests a restart on its own: after the deadline it keeps reminding in the Critical stage with a message that the restart is overdue. A restart that the user schedules still runs its countdown, and the user can cancel it until it begins. Phases 5 to 7 apply to the automatic restart modes. See [Restart modes](Restart-Modes).

## Worked example: Balanced profile, user snoozes every time

The Balanced profile uses a deadline of 168 h, a warning threshold of 120 h, the snooze sequence 480, 240, 120, 60, 30 minutes, five snoozes and a 15 minute countdown. If the user snoozes at every reminder:

| Uptime | Event |
|---|---|
| 120 h | First reminder; user snoozes 8 h |
| 128 h | Reminder; snooze 4 h |
| 132 h | Reminder; snooze 2 h |
| 134 h | Reminder; snooze 1 h |
| 135 h | Reminder; snooze 30 min (the fifth and last). The deadline in the reminder is now 135.75 h instead of 168 h |
| 135.5 h | All five snoozes are used and the last one has ended: the final countdown starts |
| 135.75 h | Countdown ends and the restart is requested |

The unit test `Progressive_snoozes_follow_sequence_then_final_countdown_and_restart` checks exactly this arithmetic (120 h plus 8, 4, 2, 1 and 0.5 h of snoozes plus 15 minutes). If the user ignores every reminder instead, the absolute deadline applies: the countdown starts 15 minutes before 168 h. You can reproduce both paths without touching a device with `RebootManager.Diagnostics.exe simulate --profile Balanced --user AlwaysSnooze` or `--user Ignore`; see [Testing and simulation](Testing-and-Simulation).

## Engine states

The service publishes the state in the `State` status value ([Status and reporting](Status-and-Reporting)).

| State | Meaning |
|---|---|
| `Disabled` | `Enabled = 0`. No notifications, no countdown, no restart. |
| `Monitoring` | Below the warning threshold. |
| `Warning` | In the warning phase; reminders are due according to the repeat interval. |
| `Snoozed` | A snooze is running. |
| `DeferredByException` | The countdown or restart is held by a gate: maintenance calendar, an exception, reboot-loop protection, Windows shutting down, or waiting for a user to sign in. The line *Deferral* of `status` names the reason. See [Exceptions and deferrals](Exceptions-and-Deferrals). |
| `FinalWarning` | The final countdown is running. |
| `RestartPending` | A restart is due but not requested right now, for example during the cooldown after a failed attempt, after automatic restarts were suspended for the cycle, or in the last minutes before the deadline when nobody is signed in. Critical reminders continue. |
| `RestartInitiated` | A restart was requested; waiting for the new kernel boot. |
| `PolicyError` | The policy is invalid: the reminders go on with the last valid one, and no automatic restart happens. See [Troubleshooting](Troubleshooting). |
| `AuditOnly` | Audit mode, or an invalid policy on a device that has never had a valid one. |

A confirmed restart and a state file that could not be read are no states of their own: events 1601 and 1700 report them.

## Stages

The stage drives the title, the message text and the colors of the reminder.

| Stage | When |
|---|---|
| `Normal` | In the warning phase, with no snooze used and more than `WarningStageHours` (default 24) to the deadline. |
| `Warning` | At least one snooze used, or the deadline is within `WarningStageHours`. |
| `Critical` | The deadline is within `CriticalStageHours` (default 4), the countdown is due, or no snooze is left. |
| `FinalCountdown` | The countdown is running (automatic restart modes, or a restart the user scheduled). |
| `None` | Monitoring, disabled or audit. |

## What triggers an evaluation

The service evaluates when any of these happens:

* the service starts, a user signs in or out, unlocks, or the device resumes from sleep;
* the policy key changes; the new policy is used as soon as it has stayed the same for ten seconds (the service also reads the key again at every evaluation, so a missed notification does no harm);
* a user snoozes, schedules, cancels a schedule or asks to restart, or a reminder is shown, closed or ignored;
* a known time arrives (warning threshold, snooze end, next reminder, countdown end, retry time);
* `EvaluationIntervalMinutes` (default 15) elapses, as an upper bound.

If an evaluation fails because of an unexpected error, it is repeated after a growing pause (event 1002). After five failures in a row the service ends and Windows starts it again.

## What can never happen

* A snooze does not move the absolute deadline, and no snooze is infinite.
* Closing the reminder window does not grant or consume a snooze (unless you set `IgnoredNotificationBehavior = ConsumeSnooze` for ignored reminders).
* Sleep, hibernation, sign-out and user switching never reset the cycle.
* Changing the clock or time zone never moves a deadline.
* A countdown that nobody could see, because the device was asleep or nobody was signed in, does not end in a restart: it is shown again first ([for how long](Deadlines-and-Final-Countdown#countdown-window)).
* With an invalid policy, an unreadable boot record, or reboot-loop protection active, no automatic restart is requested.
* A policy that is only half written causes no restart: until it is complete, the previous one applies.
* The restart does not come before the time that the reminder shows. That time can only come closer with the last snooze, with a new policy or with a Windows update that waits for a restart (`PendingRestartNotification = 1`), and the reminder shows the new one at once.

For the rules behind each step, continue with [Deadlines and final countdown](Deadlines-and-Final-Countdown).
