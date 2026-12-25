# Overview

Português (Brasil): [Visão geral](Visao-Geral)

Computers that are never restarted keep pending updates, old drivers and memory leaks. Reboot Manager tells people when their computer needs a restart, lets them postpone it within your limits and, **only if you enable it**, restarts the computer at a deadline after a visible countdown.

| Reminder | Final countdown |
|---|---|
| ![Reminder with the buttons Postpone, Schedule and Restart now](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/ui/en-US-Warning-light.png) | ![Final countdown before the restart, dark theme](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/ui/en-US-FinalCountdown-dark.png) |

*Pictures of the application itself, with sample data.*

## How it works

```mermaid
flowchart LR
  A[Last restart] --> B[Observe]
  B -->|after 120 h| C[Reminders and postponements]
  C -->|"only if you enabled restarts: 15 min before 168 h, or after the last postponement"| D[Countdown, 15 min]
  D --> E[Restart]
  E --> A
```

The numbers are the defaults, and all of them can be changed. The full story: [How the restart cycle works](How-the-Restart-Cycle-Works).

## What it does

* **Measures the time since the last real restart.** Sleep, hibernation, signing out and shutdowns with Fast Startup do not reset it, and changing the clock moves nothing ([Boot detection and Fast Startup](Boot-Detection-and-Fast-Startup)).
* **Reminds progressively.** Notification, window and tray icon. The postponements get shorter: 8 h, 4 h, 2 h, 1 h, 30 min ([Snooze strategies](Snooze-Strategies), [Notifications](Notifications)).
* **Enforces a deadline, if you ask for it** ([Deadlines and final countdown](Deadlines-and-Final-Countdown), [Restart modes](Restart-Modes)).
* **Respects the situation.** Presentations, full-screen apps, meetings, remote sessions, battery and critical apps can hold the restart within a budget; maintenance windows, active hours and weekends move it to an allowed time. At the absolute deadline the restart comes anyway, unless you decide otherwise ([Exceptions and deferrals](Exceptions-and-Deferrals), [Maintenance windows](Maintenance-Windows)).
* **Looks like your organization.** Names, colors, logo, banner, icon and texts are yours to change ([Branding](Branding)).
* **Reports.** Logs, events, a status that Intune can read and a tool that explains in words what will happen and why ([Status and reporting](Status-and-Reporting), [Diagnostics CLI](Diagnostics-CLI)).

## What it never does

* Restart a computer without the three settings below, or because of an invalid policy.
* Cancel a restart of Windows Update, Intune or Configuration Manager. Such a restart counts as a restart.
* Disable Fast Startup or Windows Update, change Microsoft Defender, UAC or the execution policy.
* Download or run code, store passwords or send telemetry.
* Hide from administrators: a local administrator can stop the service or change its values. Remediations and custom compliance show it ([Security model](Security-Model)).

## Three modes

| Mode | What users see | Does it restart? | How to get it |
|---|---|---|---|
| Observe | Nothing | Never | Default (`AuditMode = 1`) |
| Remind | Reminders and postponements, no countdown | Only when the user chooses it | `AuditMode = 0`, `ManagementMode = 1` |
| Restart | Reminders, postponements, countdown | Yes, after the countdown | `AuditMode = 0`, `ManagementMode = 2` **and** `MandatoryRestart = 1` |

Without `AuditMode = 0` nothing is shown at all; if one of the other two is missing, the product only reminds. `status` says which one it is ([Restart modes](Restart-Modes)).

## The parts

| Part | Task |
|---|---|
| `RebootManager.Service.exe` | Windows service (LocalSystem). Reads the policy, runs the cycle, starts the agent in the sessions, restarts the computer |
| `RebootManager.UI.exe` | Agent in the session of the user, never elevated. Shows the reminders; all decisions stay with the service |
| `RebootManager.Diagnostics.exe` | Command-line tool: status, check of the policy, simulation, preview. It cannot restart anything |
| PowerShell scripts | Installation, repair, removal, support, Intune detection, Remediations and custom compliance |
| ADMX and ADML | 102 policies for Intune and Group Policy, in English and Portuguese |

How they work together: [Architecture](Architecture).

## Next steps

1. [Download](Download) and [requirements](Requirements)
2. [Intune deployment step by step](Intune-Deployment-Step-by-Step) or [Group Policy deployment](Group-Policy-Deployment)
3. [Reference profiles](Reference-Profiles) and [rollout strategy](Rollout-Strategy)
4. [Known limitations](Known-Limitations), before you start with automatic restarts
