# Architecture

Português (Brasil): [docs/pt-BR/ARQUITETURA.md](docs/pt-BR/ARQUITETURA.md)

## Components

```mermaid
flowchart LR
  subgraph Admin["Administration"]
    Intune["Intune: ADMX import, Win32 app,\nRemediations, Custom Compliance"]
    GPO["Group Policy\n(Central Store)"]
  end
  Reg[("HKLM\\SOFTWARE\\Policies\\\nJornada365\\RebootManager")]
  subgraph S0["Session 0 (LocalSystem)"]
    Svc["RebootManager.Service.exe\npolicy, state machine, restart"]
    State[("ProgramData\\...\\State\\state.json")]
    Status[("HKLM\\SOFTWARE\\Jornada365\\\nRebootManager\\Status")]
  end
  subgraph S1["User session(s)"]
    UI["RebootManager.UI.exe --agent\ntoast, dialog, tray icon"]
  end
  Diag["RebootManager.Diagnostics.exe\nstatus, simulate, preview"]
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
| `RebootManager.Core` | `net10.0` | Policy catalog, loader and validator; state machine (`RebootEngine`); calculators (snooze, deadline, maintenance calendar, exceptions, stages); boot tracking; atomic state store; CMTrace logger; branding validation; message templates; localization; simulator. No Windows API: fully unit-testable. |
| `RebootManager.IPC` | `net10.0` | Contracts, framing, validation, rate limiting, pipe server and client. |
| `RebootManager.Service` | `net10.0-windows` | Windows service (LocalSystem). Reads policies, inspects boot events, enumerates sessions, starts the agent per session, executes restarts, publishes status. |
| `RebootManager.UI` | `net10.0-windows` (WPF) | User agent. Never runs in session 0 and never elevated. |
| `RebootManager.Diagnostics` | `net10.0-windows` | Command-line tool. Cannot restart the computer. |

The UI never runs as SYSTEM and the service never shows UI ([Interactive Services](https://learn.microsoft.com/en-us/windows/win32/services/interactive-services)
are not used). All restart decisions are taken by the service; the agent only displays and forwards the user's choices.

## Policy pipeline

`tools/policy_catalog.py` is the single source of truth (101 policies, 114 registry values). `tools/generate.py` emits the
ADMX, both ADMLs, the C# catalog (`PolicyCatalog.g.cs`, typed `PolicySettings`), the policy reference in both languages, the
reference profiles and the traceability matrix. CI fails when the generated files are stale or when a registry value has no
consumer in `src/`.

At run time:

1. `RegistryPolicySource` reads the 64-bit view of the policy key (environment variables are never expanded).
2. `PolicyLoader` normalizes types and ranges (numbers stored as `REG_SZ` are accepted), records unknown values as warnings.
3. `PolicyValidator` checks semantic rules (warning threshold below maximum uptime, decreasing progressive sequence, valid days,
   times, colors, URLs, image locations...).
4. A **valid** policy becomes the last-known-good (stored in the state file). An **invalid** policy keeps the last-known-good for
   display, sets `PolicyValid = false`, and **no automatic restart** happens until the policy is fixed.

## Effective mode (three-key interlock)

```text
Enabled = 0                                              -> Disabled
AuditMode = 1 or ManagementMode = AuditOnly
  or SnoozeStrategy = AuditOnly                          -> AuditOnly        (log only)
ManagementMode = NotifyOnly or MandatoryRestart = 0      -> NotifyOnly       (reminders, never restarts)
otherwise, by RestartBehavior:
  Graceful                                               -> GracefulRestart  (single attempt, apps may block)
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

A new kernel session is detected when the tick count goes backwards or the device was last seen before the current kernel
started. The previous shutdown is classified from the System log:

| Evidence | Classification |
|---|---|
| User32 1074 with a restart keyword | Restart |
| User32 1074 with a power-off keyword | Full shutdown |
| EventLog 6008 | Unexpected shutdown (accepted) |
| No evidence | Unknown cause (accepted: a new kernel really started) |
| Kernel-Boot 27, boot type 0x1, in the current kernel session | Fast Startup (hybrid) boot |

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
  Warning --> DeferredByException: presentation, meeting, battery, critical app...
  DeferredByException --> Warning: exception cleared or budget used
  Warning --> FinalWarning: deadline - countdown, or snoozes exhausted
  FinalWarning --> RestartPending: countdown ends (calendar wait)
  FinalWarning --> RestartInitiated: countdown ends
  RestartPending --> RestartInitiated: allowed window
  RestartInitiated --> RestartCompleted: new kernel boot confirmed
  RestartInitiated --> Warning: not confirmed in 10 min (retry with cooldown)
  RestartCompleted --> Monitoring
  Monitoring --> AuditOnly: audit mode
  Monitoring --> PolicyError: invalid policy
  Monitoring --> Recovery: state file unreadable
  Recovery --> Monitoring
  Monitoring --> Disabled: Enabled = 0
```

### Deadline rules

* The **deadline** is the moment of the automatic restart: last valid boot + `MaximumUptimeHours` (cycle time).
* The **final countdown** (`FinalCountdownMinutes`) starts at *deadline - countdown* or when the snoozes are exhausted and the
  last snooze ended.
* Floors protect users who just met the product: the first notification must precede the restart by at least
  `max(MinimumNoticeHours, FinalCountdownMinutes)`; after installation or state recovery `FirstInstallGraceHours` applies; after
  resume or sign-in, `PostResumeGraceMinutes` / `PostLogonGraceMinutes` push the countdown (at most three extensions per cycle).
* Snoozes never go beyond the deadline; the last snooze is shortened when needed. No snooze is infinite.
* Exceptions (presentation, full screen, meeting, RDP, battery, critical process, locked session, Windows Installer busy,
  several users) hold the countdown within a per-cycle budget (`MaximumExceptionMinutes`). With `DeadlinePrecedence =
  DeadlineWins` the absolute deadline is not postponed by exceptions; with `WindowsAndExceptionsFirst` it waits.
* The maintenance calendar (window, active hours, weekend) can move an automatic restart to the next allowed slot.

## Restart execution

1. The engine creates a `RestartRequest` (ID, reason, user-initiated or automatic, force, install updates).
2. For automatic restarts the service **re-reads the policy** and calls `ConfirmAutomaticRestart`; if the policy no longer
   allows it, the request is cancelled.
3. If Windows is already shutting down (`SM_SHUTTINGDOWN`), nothing is sent.
4. `InitiateShutdownW` with grace period 0 and `SHUTDOWN_RESTART`, plus `SHUTDOWN_FORCE_OTHERS` only in
   `ForceRestartAfterCountdown`, and `SHUTDOWN_INSTALL_UPDATES` when `CoordinateRestartRequests` is on and updates are pending
   (retried without it on `ERROR_INVALID_PARAMETER`).
5. The restart is **confirmed** only by a new kernel boot. Without it after 10 minutes the attempt counts as failed; retries follow
   `RestartRetryLimit` and `RestartRetryCooldownMinutes`.
6. **Reboot-loop protection**: six automatic restarts in 24 hours, or two consecutive automatic restarts less than 60 minutes
   after boot, block automatic restarts for 24 hours.

`AbortSystemShutdown` is never called: Windows Update, Intune and Configuration Manager restarts are never cancelled, and
Windows Update is never disabled.

## IPC

* Pipe `\\.\pipe\Jornada365.RebootManager.v1`, created with `FirstPipeInstance` so another process cannot squat the name.
* ACL: SYSTEM full control; Administrators and Authenticated Users read/write **without** `CreateNewInstance`; NETWORK denied.
* Framing: 4-byte little-endian length + UTF-8 JSON, 64 KB maximum, 10 s I/O timeout, source-generated serializer.
* Closed command set: `GetStatus`, `WaitForUpdate`, `Snooze`, `RestartNow`, `ScheduleRestart`, `ReportNotification`,
  `ReportSignals`, `Log`, `Reevaluate`. No paths, no command lines, no scripts are ever accepted.
* Identity comes from the pipe handle (`GetNamedPipeClientProcessId`, `GetNamedPipeClientSessionId`) and impersonation at
  identification level, never from the message. Actions require an interactive user in a non-zero session whose session is
  eligible; `Reevaluate` requires an administrator or SYSTEM.
* Per-process rate limit (`IpcMaxRequestsPerMinute`). The client refuses a server that is not in session 0.

## Persistence

`state.json` is written atomically: temporary file with write-through, then `File.Replace` keeping `state.json.bak`. The file
carries a schema version and a SHA-256 of the canonical payload. A newer schema is refused; a corrupt file falls back to the
backup; if both fail, a new cycle starts with the first-installation grace period (no unexpected restart). Reparse points are
refused.

## Logging

* CMTrace format, `J365-RebootManager-Service.log`, `-UI.log` (agent messages forwarded through the pipe), `-Policy.log`, and the
  script logs `-Install.log`, `-Repair.log`, `-Diagnostics.log`.
* Location: IME logs folder (`C:\ProgramData\Microsoft\IntuneManagementExtension\Logs`) with fallback to
  `C:\ProgramData\Jornada365\RebootManager\Logs` (policy `LogLocation`).
* Size rotation to `.lo_` archives and retention by age (`MaxLogSizeMB`, `LogRetentionDays`).
* Application Event Log, source `Jornada365-RebootManager`, event IDs 1000-2200 (see the wiki page *Event IDs*).

## Design decisions

| Decision | Reason |
|---|---|
| C# service + WPF agent, self-contained | No runtime prerequisite, no PowerShell 7, no Electron, no external modules. |
| WinRT `ToastNotificationManager` + AUMID shortcut instead of Windows App SDK | The App SDK needs a bootstrapper/runtime for unpackaged apps. |
| Agent started per session by the service | The service sees logon, unlock and console changes; the user cannot start a second copy (single-instance mutex). |
| Consolidated `FullBootOnly` and `RestartOrFullShutdown` | A new kernel session is a full boot in both cases; keeping both values avoids breaking assignments. |
| Unknown shutdown cause accepted | A new kernel session did start; refusing it would penalize users for missing events. |
| Deadline = restart moment | Simple to explain to users and auditors; the countdown precedes it. |
| Grace extensions capped at 3 | Prevents endless postponement by repeated sleep or sign-in. |
| Python generator for ADMX | One catalog drives ADMX, ADML, C#, docs and traceability; no hand-edited duplicates. |
