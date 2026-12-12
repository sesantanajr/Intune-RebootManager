# Architecture

Português (Brasil): [Arquitetura](Arquitetura)

Intune Reboot Manager is a LocalSystem Windows service plus a per-session user agent. The service owns every decision; the agent only displays reminders and forwards the user's choices. This page summarizes the components, the policy pipeline, the effective-mode logic, IPC, persistence and logging. The authoritative description is [ARCHITECTURE.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/ARCHITECTURE.md).

## Components

```mermaid
flowchart LR
  subgraph Admin["Administration"]
    Intune["Intune: ADMX import, Win32 app,\nRemediations, Custom Compliance"]
    GPO["Group Policy\n(Central Store)"]
  end
  Reg[("HKLM policy key")]
  subgraph S0["Session 0 (LocalSystem)"]
    Svc["RebootManager.Service.exe"]
    State[("State\\state.json")]
    Status[("HKLM Status key")]
  end
  subgraph S1["User session(s)"]
    UI["RebootManager.UI.exe --agent"]
  end
  Diag["RebootManager.Diagnostics.exe"]
  Intune --> Reg
  GPO --> Reg
  Reg --> Svc
  Svc <--> State
  Svc --> Status
  Svc -->|CreateProcessAsUser| UI
  UI <-->|named pipe| Svc
  Diag <-->|named pipe| Svc
  Status --> Intune
```

| Project | Role |
|---|---|
| `RebootManager.Core` | Policy catalog, loader and validator; the deterministic state machine; calculators for snooze, deadline, maintenance calendar, exceptions and stages; boot tracking; atomic state store; CMTrace logger; branding validation; message templates; localization; simulator. It calls no Windows API and is fully unit-testable. |
| `RebootManager.IPC` | Contracts, framing, validation, rate limiting, pipe server and client. |
| `RebootManager.Service` | Windows service (LocalSystem). Reads policy, inspects boot events, enumerates sessions, starts the agent per session, executes restarts, publishes status. |
| `RebootManager.UI` | WPF user agent. Never runs in session 0 and is never elevated. |
| `RebootManager.Diagnostics` | Command-line tool. It cannot restart the computer. |

The UI never runs as SYSTEM and the service never shows UI. All restart decisions are made by the service.

## Policy pipeline

`tools/policy_catalog.py` is the single source of truth (101 policies, 114 registry values). `tools/generate.py` writes the ADMX, both ADML files, the C# catalog, the policy reference in both languages, the reference profiles and the traceability matrix. CI fails when generated files are stale or when a registry value has no consumer in `src/`.

At run time the service:

1. Reads the 64-bit view of the policy key. Environment variables are never expanded.
2. Normalizes types and ranges (numbers stored as `REG_SZ` are accepted) and records unknown values as warnings.
3. Checks semantic rules, for example that the warning threshold is below the maximum uptime and that a progressive snooze sequence strictly decreases.
4. Treats a **valid** policy as the new last-known-good (stored in the state file). An **invalid** policy keeps the last-known-good for display, reports `PolicyValid = 0` and allows **no automatic restart** until it is fixed.

The service watches the policy key for changes and re-evaluates within seconds. It also evaluates on boot, sign-in, unlock, resume, policy change and user action, and schedules a wake-up for the next known deadline; `EvaluationIntervalMinutes` (default 15) is only an upper bound.

## Effective mode

```text
Enabled = 0                                              -> Disabled
AuditMode = 1 or ManagementMode = AuditOnly
  or SnoozeStrategy = AuditOnly                          -> AuditOnly        (log only)
ManagementMode = NotifyOnly or MandatoryRestart = 0      -> NotifyOnly       (reminders, never restarts)
otherwise, by RestartBehavior:
  Graceful                                               -> GracefulRestart
  Mandatory (default)                                    -> MandatoryRestart
  ForceAppsAfterCountdown                                -> ForceRestartAfterCountdown
```

See [Restart modes](Restart-Modes).

## Cycle clock

Wall-clock time is not used to measure the cycle. The service keeps two monotonic clocks: a biased one (`GetTickCount64`, includes sleep and hibernation) and an unbiased one (`QueryUnbiasedInterruptTime`, excludes them). `UptimeCalculation` picks one. Timers are stored as cycle milliseconds, so changing the clock, the time zone or daylight saving time never moves a deadline. Wall-clock values are derived only for display and for the maintenance calendar. See [Boot detection and Fast Startup](Boot-Detection-and-Fast-Startup).

## IPC

* Named pipe `\\.\pipe\Jornada365.RebootManager.v1`, created with `FirstPipeInstance`.
* ACL: SYSTEM full control; Administrators and Authenticated Users read/write without `CreateNewInstance`; NETWORK denied.
* Messages: 4-byte little-endian length plus UTF-8 JSON, 64 KB maximum, 10 second I/O timeout.
* Closed command set: `GetStatus`, `WaitForUpdate`, `Snooze`, `RestartNow`, `ScheduleRestart`, `ReportNotification`, `ReportSignals`, `Log`, `Reevaluate`. No command accepts a path, a command line or a script.
* The caller's identity comes from the pipe handle, never from the message. Actions require an interactive user in a non-zero session; `Reevaluate` requires an administrator or SYSTEM.
* A per-process rate limit applies (`IpcMaxRequestsPerMinute`, default 60). The client refuses a server that is not in session 0.

See [Security model](Security-Model).

## Files, keys and names

| Item | Location or name |
|---|---|
| Binaries | `C:\Program Files\Jornada365\RebootManager` (`RebootManager.Service.exe`, `RebootManager.UI.exe`, `RebootManager.Diagnostics.exe`, `Scripts\`) |
| Data root | `C:\ProgramData\Jornada365\RebootManager`: `State`, `Cache`, `Assets`, `Logs`, `Diagnostics` |
| Cycle state | `State\state.json` with `state.json.bak` |
| Service | `J365RebootManager`, display name `Jornada 365 Reboot Manager`, LocalSystem, delayed automatic start, restart on failure |
| Policy key | `HKLM\SOFTWARE\Policies\Jornada365\RebootManager` |
| Product key | `HKLM\SOFTWARE\Jornada365\RebootManager` and its `Status` subkey |
| Event Log | Application log, source `Jornada365-RebootManager` |
| Toast identity | AppUserModelID `Jornada365.RebootManager` (Start menu shortcut plus a per-user registration) |
| Agent mutex | `Local\Jornada365.RebootManager.Agent` (one agent per session) |

Registry details are on [Registry reference](Registry-Reference).

## Persistence

`state.json` is written atomically: a temporary file with write-through, then `File.Replace` keeping `state.json.bak`. The file carries a schema version and a SHA-256 of the canonical payload. A newer schema is refused; a corrupt file falls back to the backup; if both fail, a new cycle starts with the first-installation grace period, so no unexpected restart follows. Reparse points are refused.

## Logging

CMTrace-format logs (`J365-RebootManager-Service.log`, `-UI.log`, `-Policy.log`) go to the Intune Management Extension logs folder with a fallback to the product `Logs` folder, plus Application Event Log entries with IDs 1000-2200. See [Logs](Logs) and [Event IDs](Event-IDs).

## Design decisions

| Decision | Reason |
|---|---|
| C# service plus WPF agent, self-contained | No runtime prerequisite, no PowerShell 7, no Electron, no external modules. |
| WinRT toast with an AppUserModelID shortcut instead of Windows App SDK | The App SDK needs a bootstrapper or runtime for unpackaged apps. |
| Agent started per session by the service | The service sees sign-in, unlock and console changes; the user cannot start a second copy (single-instance mutex). |
| `FullBootOnly` and `RestartOrFullShutdown` behave the same | A new kernel session is a full boot in both cases; both values are kept so existing assignments do not break. |
| Unknown shutdown cause is accepted | A new kernel session did start; refusing it would penalize users for missing events. |
| Deadline is the restart moment | Simple to explain to users and auditors; the countdown precedes it. |
| Grace extensions are capped at 3 | Prevents endless postponement by repeated sleep or sign-in. |
| Python generator for ADMX | One catalog drives ADMX, ADML, C#, docs and traceability. |
