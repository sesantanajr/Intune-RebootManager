# Event IDs

Português (Brasil): [IDs de evento](IDs-de-Evento)

Every event of the product has a fixed numeric ID. The same ID appears in square brackets at the start of the matching line in the log files and, for most events, as the Event ID in the Windows Application log under the source `Jornada365-RebootManager`. This page lists all 39 IDs with their level and the situation in which each is emitted, derived from the code that emits them.

## How events reach the logs

| Path | Events | Destination |
|---|---|---|
| Engine and service events passed through the main log method | The engine events (1010-1014, 1103, 1200-1204, 1300-1304, 1400, 1401, 1500-1502, 1600-1604 from the engine, 1700 from the engine, 1900), plus 1000, 1001 (service stopped), 1002, 1101 (policy invalid), 1800 and 2101 for a final countdown that no agent shows | Log file **and** Application log (when `EventLogEnabled = 1`; Verbose entries never go to the Application log) |
| Direct log entries | 1100, 1102 (Policy log), 1700 (service side), 2000, 2100, 2101 (all other cases), 2200, the service-side copies of 1600, 1602 and 1604, and the initialization failure written under 1001 | Log file only |

The Application log level (Information, Warning, Error) matches the CMTrace line type (information, warning, error). See [Logs](Logs).

## Service and boot (1000-1099)

| ID | Name | Level | Meaning |
|---|---|---|---|
| 1000 | ServiceStarted | Information | Service started; the text shows the version and whether the policy is valid or invalid. |
| 1001 | ServiceStopped | Information | Service stopped (with the version). The same ID with level Error and the text "Initialization failed" is written to the log file when the service cannot initialize. |
| 1002 | ServiceError | Error | An evaluation failed because of an unexpected error ("Evaluation failed (1 of 5), next attempt in 30 s: ..."). It is repeated after a growing pause. After five failures in a row the service ends and Windows starts it again. |
| 1010 | BootValidated | Information | A valid boot started a new cycle: first observation of the device, a boot of a kind accepted by policy (restart, accepted full shutdown, unexpected shutdown, unknown cause) or an accepted Fast Startup boot. The text names the kind and the closed and new cycle IDs. |
| 1011 | BootNotAccepted | Warning or Information | A boot did not satisfy the policy and the cycle continues. Warning: a full shutdown while `AcceptFullShutdown` is off. Information: a Fast Startup boot while hybrid shutdown is not accepted. |
| 1012 | ClockChanged | Warning | The calculated kernel boot time moved by more than the tolerance inside the same session (clock change). Deadlines use the monotonic clock and are not affected. |
| 1013 | ResumeDetected | Information | The device was asleep, hibernated or in Fast Startup for more than the detection threshold; the text gives the minutes. The cycle continues and the resume grace may apply. |
| 1014 | LogonGraceApplied | Information | A resume or a sign-in put the restart off by its grace period (minutes and extension number, maximum three). |

## Policy (1100-1199)

| ID | Name | Level | Meaning |
|---|---|---|---|
| 1100 | PolicyLoaded | Information | The policy was loaded for the first time after service start (Policy log, file only). |
| 1101 | PolicyInvalid | Error (also Warning for individual warnings in the Policy log) | The policy is invalid, or could not be read. The reminders go on with the last valid policy, and nothing restarts automatically; without an earlier valid policy the defaults apply, and the product only observes. Each issue is written to the Policy log with its severity. |
| 1102 | PolicyChanged | Information | A changed policy is in use now, after it had stayed the same for ten seconds (Policy log, file only). |
| 1103 | ModeChanged | Information | The effective mode changed; the text names the new mode. When the policy begins to restart the device after reminders without a restart, the text adds that the reminders start over with the minimum notice of the policy. |

## Notifications (1200-1299)

| ID | Name | Level | Meaning |
|---|---|---|---|
| 1200 | WarningThresholdReached | Information | The warning phase began with the first reminder. In audit mode the text starts with `[Audit]` and says that no notification is shown. |
| 1201 | NotificationShown | Information | A reminder was shown to a user through a channel (toast, dialog or tray). The text has the number and the stage of the reminder. |
| 1202 | NotificationFailed | Warning | A channel failed to show the reminder. |
| 1203 | NotificationClosed | Information | The user closed the reminder without a choice; the next reminder follows after the repeat interval and no snooze is consumed. |
| 1204 | NotificationIgnored | Information | The reminder was ignored; the text shows the ignored-notification behavior in force. |

## Snooze and scheduling (1300-1399)

| ID | Name | Level | Meaning |
|---|---|---|---|
| 1300 | SnoozeRequested | Information | A user asked to snooze (the text shows the requested duration or "default"). |
| 1301 | SnoozeGranted | Information | The snooze was granted, with its number and duration. |
| 1302 | SnoozeRejected | Information | The snooze was rejected, with the reason (for example no snoozes left, already running, countdown active, a restart is scheduled, not a permitted duration). |
| 1303 | RestartScheduledByUser | Information | A user scheduled a restart for a time. |
| 1304 | ScheduleCancelled | Information | The scheduled restart was cancelled. Either a user did it, or the deadline comes before the chosen time now, because the policy changed or a Windows update waits for a restart: the normal reminders come back. Or the policy now sets audit mode or disables the product: then nothing is shown any more. |

## Exceptions (1400-1499)

| ID | Name | Level | Meaning |
|---|---|---|---|
| 1400 | ExceptionApplied | Information | An exception is holding the restart; the text names the reason and the budget used. For the calendar, the loop protection and a missing user there is a line *The automatic restart waits* in the service log instead. |
| 1401 | ExceptionBudgetExhausted | Warning | The per-cycle exception budget (`MaximumExceptionMinutes`) is used up; exceptions are ignored for the rest of the cycle. |

## Deadline, countdown and restart (1500-1699)

| ID | Name | Level | Meaning |
|---|---|---|---|
| 1500 | DeadlineReached | Warning | The final countdown of the absolute deadline is due, `FinalCountdownMinutes` before it. A deadline that the last snooze has brought closer writes no 1500. In audit mode the event comes at the deadline itself; the text starts with `[Audit]` and says that the device would be restarted in enforcement mode. |
| 1501 | CountdownStarted | Warning or Information | Warning: the final countdown started (minutes; also for a restart scheduled by the user). Information: a countdown that nobody could see is shown again for some minutes. |
| 1502 | CountdownCancelled | Information | The final countdown ended without a restart. The text gives the reason: the restart is not due any more, the policy no longer allows it, or the calendar or an exception holds it. |
| 1600 | RestartRequested | Warning or Information | Warning: the engine asks the service to restart (text with the reason, the request ID, the options and, unless a user asked for it, the attempt). Information: Windows accepted the request. The service also writes a file-only entry with every call and its answer, for example "sent to Windows. Calls: InitiateShutdown as signed-in user, reopen apps: accepted." If Windows accepts none of the calls, that entry has the ID 1602 and level Error. |
| 1601 | RestartConfirmed | Information | A new kernel session confirmed the requested restart. |
| 1602 | RestartFailed | Error | The restart did not happen (Windows refused the call, or there was no new boot within 10 minutes, 3 minutes when the user asked for it); the text states the reason and what follows (retry after the cooldown or suspension for the cycle). Error 1190 means that another program or user has scheduled a shutdown. The service waits up to 24 hours for it without counting an attempt; then the restart takes its place. |
| 1603 | RebootLoopProtection | Error | Automatic restarts are blocked for 24 hours (too many restarts, or restarts shortly after boot). |
| 1604 | RestartSkippedShutdownInProgress | Information | Windows was already shutting down; no additional restart was sent. |

## State, application and other (1700-2299)

| ID | Name | Level | Meaning |
|---|---|---|---|
| 1700 | StateRecovered | Warning | The cycle state was restored from the backup, or could not be read or saved ("State could not be saved" is written at level Error to the log file). A new cycle with the first-installation grace period follows when no state is usable. |
| 1800 | ApplicationUpdated | Information | The product version changed since the last run; the cycle continues. A second entry follows when restarts had failed before the update: they are forgotten, and the reminders start over with the minimum notice. |
| 1900 | BootInconclusive | Warning or Information | Warning: boot information could not be read; automatic restarts are suspended until it is available. Information: it is available again. |
| 2000 | IpcRejected | Warning | A request on the named pipe was denied (identity, rate limit or malformed), with the command and caller, or the service was busy for ten seconds. File only. |
| 2100 | AgentLaunched | Information | The user agent started in a session (session ID, user, process ID). File only. |
| 2101 | AgentLaunchFailed | Warning or Error | Warning: the agent could not be started in a session. Error: the agent executable was not found (run `Repair.ps1`). Both only in the file. Warning in the file and in the Application log: no agent answers during a final countdown, and Windows shows the time of the restart instead. |
| 2200 | BrandingInvalid | Warning | A branding image was rejected or could not be refreshed; the built-in image is used. File only. |

## A whole cycle

What the events of a computer say when one snooze is used and the deadline then restarts it. On the left is the uptime; repeated
reminders are left out. The texts are the same in every language of Windows.

```text
120:00  1200  Warning phase started at 120.0 h of uptime.
120:00  1201  Notification 1 (Normal) shown to CONTOSO\alice via toast.
145:00  1300  Snooze requested by CONTOSO\alice (default).
145:00  1301  Snooze 1 granted for 480 min.
167:45  1500  Deadline reached at 167.8 h of uptime (mode MandatoryRestart).
167:45  1501  Final countdown started (15 min).
168:00  1600  Restart requested: Maximum uptime deadline. Id 7d1b…; force applications: False; install updates: False; attempt 1.
168:00  1600  Restart 7d1b… accepted by Windows.
  0:01  1601  Restart request 7d1b… confirmed: new kernel session started at 2026-03-09T07:01:30.0000000Z.
  0:01  1010  Valid boot (ColdBootAfterRestart) at 2026-03-09T07:01:30.0000000Z. Previous cycle 55c0… closed; new cycle 9e42….
```

## Query examples

```powershell
# Errors and warnings from the last 7 days
Get-WinEvent -FilterHashtable @{
    LogName = 'Application'; ProviderName = 'Jornada365-RebootManager'; Level = 2, 3; StartTime = (Get-Date).AddDays(-7)
} | Select-Object TimeCreated, Id, Message

# Restart requests and confirmations
Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'Jornada365-RebootManager'; Id = 1600, 1601, 1602 }
```

## Using the IDs

| Question | Look at |
|---|---|
| Did the cycle reset? | 1010, 1011, 1601 |
| Why did the restart not happen? | 1602, 1502, 1400, 1401, 1603, 1604, 1900, 1101, and the line *Deferral* of `status` |
| Was the user warned? | 1200, 1201, 1202, 1203, 1204 |
| Is the policy accepted? | 1100, 1101, 1102, 1103 |
| Did the agent run in the session? | 2100, 2101, and [Notifications](Notifications) |
| Does the service have a problem? | 1002, 1001 at level Error, 1700 |

See also [Troubleshooting](Troubleshooting) and [How the restart cycle works](How-the-Restart-Cycle-Works).
