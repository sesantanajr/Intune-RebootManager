# Architecture

Português (Brasil): [docs/pt-BR/ARQUITETURA.md](Arquitetura)

## Components

```mermaid
flowchart LR
  subgraph Admin["Administration"]
    Intune["Intune: ADMX import, Win32 app,<br>Remediations, Custom Compliance"]
    GPO["Group Policy<br>(Central Store)"]
  end
  Reg[("HKLM\SOFTWARE\Policies\<br>Jornada365\RebootManager")]
  subgraph S0["Session 0 (LocalSystem)"]
    Svc["RebootManager.Service.exe<br>policy, state machine, restart"]
    State[("ProgramData\...\State\state.json")]
    Status[("HKLM\SOFTWARE\Jornada365\<br>RebootManager\Status")]
  end
  subgraph S1["User session(s)"]
    UI["RebootManager.UI.exe --agent<br>toast, dialog, tray icon"]
  end
  Diag["RebootManager.Diagnostics.exe<br>status, simulate, preview"]
  Intune --> Reg
  GPO --> Reg
  Reg -->|RegNotifyChangeKeyValue| Svc
  Svc <--> State
  Svc --> Status
  Svc -->|CreateProcessAsUser| UI
  UI <-->|"named pipe (ACL, 64 KB, closed command set)"| Svc
  Diag <-->|named pipe| Svc
  Status --> Intune
```

| Project | Target | Role |
|---|---|---|
| `RebootManager.Core` | `net472` | Policy catalog, loader and validator; state machine (`RebootEngine`); calculators (snooze, deadline, maintenance calendar, exceptions, stages); boot evidence and boot tracking; order of the restart calls (`RestartPlan`); atomic state store; CMTrace logger; branding validation; message templates; localization; simulator. No Windows API: fully unit-testable. |
| `RebootManager.IPC` | `net472` | Contracts, framing, validation, rate limiting, pipe server and client. |
| `RebootManager.Service` | `net472` | Windows service (LocalSystem). Reads policies, inspects boot events, enumerates sessions, starts the agent per session, executes restarts, publishes status. |
| `RebootManager.UI` | `net472` (WPF) | User agent. Never runs in session 0 and never elevated. |
| `RebootManager.Diagnostics` | `net472` | Command-line tool. Cannot restart the computer. |

The programs run on the .NET Framework that is part of Windows (4.7.2 or later), so nothing is installed besides the product
itself: 17 files, about 2 MB. The same files run on x64 and, natively, on Windows 11 for ARM64. The measurements and the
alternatives, Rust included, are in [ADR 0001](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/adr/0001-runtime.md); why the installer is a set of PowerShell scripts is
in [ADR 0002](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/adr/0002-installer.md).

The UI never runs as SYSTEM and the service never shows UI ([Interactive Services](https://learn.microsoft.com/en-us/windows/win32/services/interactive-services)
are not used). All restart decisions are taken by the service; the agent only displays and forwards the user's choices.

## Policy pipeline

`tools/policy_catalog.py` is the single source of truth (102 policies, 115 registry values). `tools/generate.py` emits the
ADMX, both ADMLs, the C# catalog (`PolicyCatalog.g.cs`, typed `PolicySettings`), the policy reference in both languages, the
reference profiles and the traceability matrix. CI fails when the generated files are stale or when a registry value has no
consumer in `src/`.

At run time:

1. `RegistryPolicySource` reads the 64-bit view of the policy key (environment variables are never expanded). The service is
   notified of changes and also reads the key again at every evaluation, so a missed notification never leaves an old policy.
2. `PolicyLoader` normalizes types and ranges (numbers stored as `REG_SZ` are accepted), records unknown values as warnings.
3. `PolicyValidator` checks semantic rules (warning threshold below maximum uptime, decreasing progressive sequence, valid days,
   times, colors, URLs, image locations...).
4. A **valid** policy becomes the last-known-good (stored in the state file). With an **invalid** policy the reminders go on with the
   last-known-good, `PolicyValid` is false, and **no automatic restart** happens until the policy is fixed. Without an earlier valid
   policy the defaults (audit) apply.
5. A changed policy is used as soon as it has stayed the same for ten seconds. Intune and Group Policy write value by value, and half
   of a policy must neither cause nor prevent a restart. Until then the previous one applies, and no automatic restart is requested.

## Effective mode (three-key interlock)

```text
Enabled = 0                                              -> Disabled
AuditMode = 1 or ManagementMode = AuditOnly
  or SnoozeStrategy = AuditOnly                          -> AuditOnly        (log only)
ManagementMode = NotifyOnly or MandatoryRestart = 0      -> NotifyOnly       (reminders, never restarts)
otherwise, by RestartBehavior:
  Graceful                                               -> GracefulRestart  (one accepted attempt, apps may block)
  Mandatory (default)                                    -> MandatoryRestart (retries, apps may block)
  ForceAppsAfterCountdown                                -> ForceRestartAfterCountdown (closes apps: data loss risk)
```

An automatic restart needs **three explicit settings**: `ManagementMode = Enforce`, `MandatoryRestart = 1` and `AuditMode = 0`.
The defaults (`AuditMode = 1`, `ManagementMode = NotifyOnly`, `MandatoryRestart = 0`) can never restart a device.

## Cycle clock

Wall-clock time is not used to measure the cycle. The service keeps two monotonic clocks:

* **biased** (`GetTickCount64`): includes sleep and hibernation;
* **unbiased** (`QueryUnbiasedInterruptTime`): excludes sleep and hibernation.

`UptimeCalculation` selects which one the cycle uses. Timers (snooze end, countdown end, notification repeat, grace floor) are
stored as *cycle milliseconds*, so changing the clock, the time zone or daylight saving time never moves a deadline. Wall-clock
values are derived only for display and for the maintenance calendar.

## Boot validation

A new kernel session is recognized by an identity that disappears with the kernel (a volatile registry key). The monotonic tick
count and the clock decide when an identity is missing. How the previous kernel stopped is read from the System log, from the
newest record back to the start of the kernel before the running one:

| Evidence, in this order | Classification |
|---|---|
| Kernel-Power 41 or EventLog 6008, written by the running kernel | Unexpected shutdown: power loss or crash (accepted) |
| Kernel-Power 109 of the previous kernel, power action 5 | Restart |
| Kernel-Power 109 of the previous kernel, power action 4 or 6 | Full shutdown |
| User32 1074 of the previous kernel, only when 109 is missing | Restart or full shutdown, from the localized text |
| None of these | Unknown cause (accepted: a new kernel really started) |
| Kernel-Boot 27 of the running kernel, boot type 1 | Fast Startup (hybrid) boot |
| Kernel-Boot 27 of the running kernel, boot type 2 | Resume from hibernation |

Kernel-General 12 marks where one kernel ends and the next begins. The position of the records decides, not their time, because
the clock may have been corrected in between. Numbers are used wherever Windows writes numbers, so the display language of
Windows does not matter.

`BootValidationMode = FullBootOnly` and `RestartOrFullShutdown` behave the same (a new kernel session is a full boot); they are
kept as separate values for readability and documented as equivalent. A Fast Startup boot is accepted when
`BootValidationMode = RestartOrShutdown` **or** `AcceptHybridShutdown = 1`. A full shutdown counts when `AcceptFullShutdown = 1`
(default). Sleep, hibernate resume, sign-out and user switching never reset the cycle. Fast Startup is never disabled.
When boot evidence is inconclusive, no automatic restart is requested.

## State machine

```mermaid
stateDiagram-v2
  [*] --> Monitoring
  Monitoring --> Warning: warning threshold
  Warning --> Snoozed: user snoozes
  Snoozed --> Warning: snooze ends
  Warning --> FinalWarning: deadline - countdown, or snoozes exhausted
  Warning --> DeferredByException: countdown due, calendar or exception holds
  Warning --> RestartPending: countdown due, nobody signed in
  DeferredByException --> FinalWarning: allowed again, new countdown
  FinalWarning --> DeferredByException: countdown ends, calendar or exception holds
  FinalWarning --> RestartInitiated: countdown ends
  RestartPending --> RestartInitiated: deadline, nobody signed in
  RestartPending --> FinalWarning: cooldown over, new countdown
  RestartInitiated --> RestartPending: not confirmed in 10 min
  RestartInitiated --> Warning: not confirmed in 3 min, asked by the user
  RestartInitiated --> Monitoring: new kernel boot confirmed
  Monitoring --> AuditOnly: audit mode
  Monitoring --> PolicyError: invalid policy
  Monitoring --> Disabled: Enabled = 0
```

The code has two more states, `RestartCompleted` and `Recovery`. They only exist inside one evaluation and are never published; events 1601 and 1700 report them.

### Deadline rules

* The **deadline** is the moment of the automatic restart and the only time that the user sees. The *absolute* deadline is the last
  valid boot + `MaximumUptimeHours` (cycle time). With the last snooze the deadline becomes the end of that snooze + the final
  countdown, if that is earlier.
* The **final countdown** (`FinalCountdownMinutes`) ends at the deadline. When nobody is signed in there is none, and the restart
  comes at the deadline.
* Floors hold in both cases and protect users who just met the product: the restart comes at least
  `max(MinimumNoticeHours, FinalCountdownMinutes)` after the first reminder was due, also when nobody was signed in or a meeting held
  it back (a weekend without reminders and a restart scheduled by the user do not count); after installation or state recovery `FirstInstallGraceHours` applies, also across boots; after a resume or a sign-in, `PostResumeGraceMinutes` /
  `PostLogonGraceMinutes` put the restart off (at most three times per cycle; a resume and the sign-in right after it are one).
* The reminders of a cycle start over, with the whole notice and all snoozes, when the policy begins to restart the device by
  itself, when the uptime is below the warning threshold again, and after an update of the product that follows failed restarts.
* Snoozes never go beyond the deadline; the last snooze is shortened when needed. No snooze is infinite.
* Exceptions (presentation, full screen, meeting, RDP, battery, critical process, locked session, Windows Installer busy,
  several users) hold the countdown within a per-cycle budget (`MaximumExceptionMinutes`). With `DeadlinePrecedence =
  DeadlineWins` the absolute deadline is not postponed by exceptions; with `WindowsAndExceptionsFirst` it waits.
* The maintenance calendar (window, active hours, weekend) can move an automatic restart to the next allowed slot.
* A countdown that nobody could see (the device was asleep, nobody was signed in) is shown again for at least five minutes. After
  an hour of such interruptions one minute has to do, so that the restart comes in the end.
* A running countdown ends when the restart is not due any more, for example because the policy now gives more time (event 1502). A
  restart that the user scheduled stays, unless the policy now sets audit mode or disables the product (event 1304).
* A user can schedule the restart for a time up to the deadline, and cancel that schedule until the restart begins. Until its
  countdown there are no reminders. The service cancels the schedule when the deadline moves before the chosen time.

## Restart execution

1. The engine creates a `RestartRequest` (ID, reason, user-initiated or automatic, force, install updates).
2. The request comes from an evaluation, and every evaluation **reads the policy first**. While the policy is changing, an automatic
   request waits; if the policy no longer allows the restart, the countdown ends without one (event 1502).
3. If Windows is already shutting down (`SM_SHUTTINGDOWN`), nothing is sent.
4. `RestartPlan` decides who asks Windows and how. The first call that Windows accepts ends the plan:

   | Situation | Call |
   |---|---|
   | Graceful or Mandatory, a user is signed in | `InitiateShutdownW` with the token of that user: applications can object because of unsaved work |
   | ForceAppsAfterCountdown, or nobody is signed in | `InitiateShutdownW` as the service; `SHUTDOWN_FORCE_OTHERS` and `SHUTDOWN_FORCE_SELF` only in ForceAppsAfterCountdown |
   | Windows refuses the options (error 87) | The same call without *install updates* and *reopen applications* |
   | Windows still refuses, for example because several users are signed in (error 1191) | `InitiateSystemShutdownExW` as the service |

   Options: `SHUTDOWN_INSTALL_UPDATES` when `CoordinateRestartRequests` is on and updates are pending; `SHUTDOWN_RESTARTAPPS`
   when `ReopenAppsAfterRestart` is on and a user is signed in. Error 1115 means that Windows is already shutting down: that is left
   alone. Error 1190 means that somebody has scheduled another shutdown. Windows answers this to the service, not to the only
   signed-in user. A new countdown follows after `RestartRetryCooldownMinutes`, and it does not count as an attempt. 24 hours after
   the first refusal, and at once when a user asked for the restart, the call is repeated with `SHUTDOWN_GRACE_OVERRIDE` and takes
   the place of that shutdown. `InitiateSystemShutdownExW` has no such option: with several users and no forced applications these
   refusals then count as attempts. Every call and its answer is in the service log (IDs 1600 and 1602).
5. The restart is **confirmed** only by a new kernel boot. Without it after 10 minutes (3 minutes when the user asked) the
   attempt counts as failed; retries follow `RestartRetryLimit` and `RestartRetryCooldownMinutes`. Failed attempts are forgotten when
   the policy changes the effective mode and after an update of the product.
6. **Reboot-loop protection**: after six automatic restarts in 24 hours the next one is blocked, and after two in a row less than 60
   minutes after boot a third one that would also be so early. Automatic restarts then wait for 24 hours.

`AbortSystemShutdown` is never called: Windows Update, Intune and Configuration Manager restarts are never cancelled, and
Windows Update is never disabled.

## Sessions and agent

* The service starts the agent in every eligible session with the token of the signed-in user (`WTSQueryUserToken`,
  `CreateProcessAsUser`): all interactive sessions, or only the console session with `SharedDeviceBehavior = NotifyConsoleOnly`.
* The agent runs only while there is something to show: a reminder stage or a scheduled restart, in a mode that talks to users. In
  audit mode and with `Enabled = 0` no agent runs.
* There is one agent per session. When it ends while it is needed, the service starts it again, at most every two minutes.
* When no agent answers in a session during a final countdown, for example because other software blocks it, Windows itself tells the
  user after one minute when the computer restarts (`WTSSendMessage`, event 2101). When Windows does not name the sessions, the
  message goes to the console.

## IPC

* Pipe `\\.\pipe\Jornada365.RebootManager.v1`, created with `FirstPipeInstance` so another process cannot squat the name.
* ACL: SYSTEM full control; Administrators and Authenticated Users read/write **without** `CreateNewInstance`; NETWORK denied.
* Framing: 4-byte little-endian length + UTF-8 JSON, 64 KB maximum, 10 s I/O timeout.
* Closed command set: `GetStatus`, `WaitForUpdate`, `Snooze`, `RestartNow`, `ScheduleRestart`, `CancelSchedule`,
  `ReportNotification`, `ReportSignals`, `Log`, `Reevaluate`. No paths, no command lines, no scripts are ever accepted.
* Identity comes from the pipe handle (`GetNamedPipeClientProcessId`, `GetNamedPipeClientSessionId`) and impersonation at
  identification level, never from the message. Actions require an interactive user in a non-zero session whose session is
  eligible; `Reevaluate` requires an administrator or SYSTEM.
* Per-process rate limit (`IpcMaxRequestsPerMinute`). The client refuses a server that is not in session 0.

## Names and locations

| Item | Location or name |
|---|---|
| Programs | `C:\Program Files\Jornada365\RebootManager`, scripts in `Scripts` |
| Data | `C:\ProgramData\Jornada365\RebootManager`: `State`, `Cache`, `Assets`, `Logs`, `Diagnostics` |
| Service | `J365RebootManager`, display name *Jornada 365 Reboot Manager*, LocalSystem, delayed automatic start, restart after a failure |
| Policy key | `HKLM\SOFTWARE\Policies\Jornada365\RebootManager` |
| Product key | `HKLM\SOFTWARE\Jornada365\RebootManager` with `Status` and the volatile `KernelSession` |
| Entry in Settings > Apps | `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Jornada365.RebootManager` |
| Notification identity | AppUserModelID `Jornada365.RebootManager`: a Start menu shortcut and a registration of each user |

## Persistence

`state.json` is written atomically: temporary file with write-through, then `File.Replace` keeping `state.json.bak`. The file
carries a schema version and a SHA-256 of the canonical payload. A newer schema is refused; a corrupt file falls back to the
backup; if both fail, a new cycle starts with the first-installation grace period (no unexpected restart). Reparse points are
refused, and the data folder is used only when SYSTEM or the administrators own it. State files of version 1.0 are read as they
are: the cycle survives the upgrade.

## Logging

* CMTrace format, `J365-RebootManager-Service.log`, `-UI.log` (agent messages forwarded through the pipe), `-Policy.log`, and the
  script logs `-Install.log`, `-Repair.log`.
* Location: IME logs folder (`C:\ProgramData\Microsoft\IntuneManagementExtension\Logs`) with fallback to
  `C:\ProgramData\Jornada365\RebootManager\Logs` (policy `LogLocation`).
* Size rotation to `.lo_` archives and retention by age (`MaxLogSizeMB`, `LogRetentionDays`). Lines written while another
  program has the file open for itself are kept and written afterwards.
* Application Event Log, source `Jornada365-RebootManager`, event IDs 1000-2200 (see the wiki page *Event IDs*).

## Failure handling

* An unexpected error in an evaluation is logged (event 1002) and the evaluation is repeated after a growing pause. After five in
  a row the process ends, and the recovery settings of the service start it again (after 1, 1 and 5 minutes).
* Windows can take long to say whether an update waits for a restart. The question runs in the background, an evaluation waits at
  most five seconds for the answer, and until it comes the previous one counts.
* A click of the user waits at most ten seconds for its turn. Then the answer is that the service is busy, and nothing happens
  later.
* Pauses and time limits of the service count from the start of Windows, so a corrected clock neither blocks nor repeats anything.
* The agent is started again when it ends. When the service does not answer, the agent waits longer and longer and never gives up.
* A window or notification that is no longer true is withdrawn: when the countdown starts, when the reminder was answered
  somewhere else, or when the agent starts again.

## Design decisions

| Decision | Reason |
|---|---|
| C# service + WPF agent on the .NET Framework of Windows | No runtime to install or to update, 2 MB instead of 182 MB, one package for x64 and ARM64 ([ADR 0001](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/adr/0001-runtime.md)). |
| PowerShell installer that works like a transaction | Readable by the administrator, no custom actions, returns to the previous version, also after an interruption ([ADR 0002](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/adr/0002-installer.md)). |
| Graceful restarts are requested with the token of the user | Windows refuses a graceful request of a service while a user is signed in (error 1191). |
| WinRT `ToastNotificationManager` + AUMID shortcut instead of Windows App SDK | The App SDK needs a bootstrapper/runtime for unpackaged apps. |
| Agent started per session by the service | The service sees logon, unlock and console changes; the user cannot start a second copy (single-instance mutex). |
| Consolidated `FullBootOnly` and `RestartOrFullShutdown` | A new kernel session is a full boot in both cases; keeping both values avoids breaking assignments. |
| Unknown shutdown cause accepted | A new kernel session did start; refusing it would penalize users for missing events. |
| Numeric boot events before text | Event 1074 is written in the language of Windows; Kernel-Power 109 and Kernel-Boot 27 carry numbers. |
| Deadline = restart moment | Simple to explain to users and auditors; the countdown precedes it. |
| Grace extensions capped at 3 | Prevents endless postponement by repeated sleep or sign-in. |
| Python generator for ADMX | One catalog drives ADMX, ADML, C#, docs and traceability; no hand-edited duplicates. |
