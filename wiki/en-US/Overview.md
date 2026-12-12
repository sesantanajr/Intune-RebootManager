# Overview

Português (Brasil): [Visão geral](Visao-Geral)

Devices that are never restarted keep pending updates, pending driver changes and long-running memory pressure. Intune Reboot Manager tells users when their computer needs a restart, lets them postpone within limits you define and, only if you enable it, restarts the device at a deadline after a visible countdown. This page explains what the product does, what it deliberately does not do, and how its three operating modes relate to each other.

## What it does

* **Measures the restart cycle.** Uptime is counted from the last valid boot with a monotonic clock. Sleep, hibernation, sign-out and user switching never reset it. Fast Startup shutdowns are recognized explicitly. See [Boot detection and Fast Startup](Boot-Detection-and-Fast-Startup).
* **Reminds users progressively.** After a warning threshold (default 120 hours) the user sees toasts and an accessible reminder window, with a snooze sequence that gets shorter (default 8 h, 4 h, 2 h, 1 h, 30 min). See [Snooze strategies](Snooze-Strategies) and [Notifications](Notifications).
* **Enforces a deadline, if you ask for it.** When the deadline arrives (default 168 hours) or the snoozes are used, a final countdown (default 15 minutes) runs and the service requests a restart. See [Deadlines and final countdown](Deadlines-and-Final-Countdown) and [Restart modes](Restart-Modes).
* **Respects the user's situation.** Presentations, full-screen apps, meetings (heuristic), remote desktop, battery, critical applications, locked sessions, maintenance windows, active hours and weekends can hold the countdown within a budget you set. See [Exceptions and deferrals](Exceptions-and-Deferrals) and [Maintenance windows](Maintenance-Windows).
* **Uses your brand.** Company and application names, colors, logo, banner, icon, message texts with 15 variables and support links. See [Branding](Branding) and [Message variables](Message-Variables).
* **Reports locally.** CMTrace logs, Application Event Log entries and a status registry key that Intune Remediations and Custom Compliance can read. See [Status and reporting](Status-and-Reporting).

## What it does not do

* It does not create Microsoft Defender exclusions, change UAC, change the PowerShell execution policy, download or run code, store credentials or send telemetry.
* It never disables Fast Startup or Windows Update.
* It never cancels a restart started by Windows Update, Intune or Configuration Manager. Such a restart can happen before the Reboot Manager deadline and counts as a valid boot.
* It is **not tamper-proof against local administrators**: an administrator can stop or delete the service or change its registry values and files. The product reports this through Remediations and Custom Compliance instead of hiding or protecting itself.
* It has no central dashboard. Reporting is local plus whatever you collect through Intune.

## Operating modes

The effective mode is calculated from several policies. The defaults can never restart a device.

| Mode | What the user sees | Restarts the device | How to get it |
|---|---|---|---|
| Audit only | Nothing | Never | Default (`AuditMode = 1`) |
| Notification only | Reminders and snoozes, up to the Critical stage; no countdown | Never on its own (the user can choose Restart now or schedule a restart) | `AuditMode = 0`, `ManagementMode = 1` (NotifyOnly) or `MandatoryRestart = 0` |
| Enforce | Reminders, snoozes, final countdown | Yes, after the countdown | `AuditMode = 0`, `ManagementMode = 2` (Enforce), `MandatoryRestart = 1` |

An automatic restart needs the three explicit settings together. Setting `ManagementMode = Enforce` without `MandatoryRestart = 1` behaves like Notification only, and the diagnostics report the inconsistency. Details are in [Restart modes](Restart-Modes).

## Components

| Component | Role |
|---|---|
| `RebootManager.Service.exe` | LocalSystem Windows service. Reads policy, owns the cycle state machine, inspects boot events, starts the agent in user sessions, executes restarts and publishes status. |
| `RebootManager.UI.exe` | User agent started by the service with the user's own token (never elevated, never in session 0). Shows toasts, the reminder window and a notification area icon. |
| `RebootManager.Diagnostics.exe` | Command-line tool: status, policy validation, simulation, preview. It cannot restart the computer. See [Diagnostics CLI](Diagnostics-CLI). |
| PowerShell scripts | Install, uninstall, detect, repair, status, configuration, diagnostics export, Remediations and Custom Compliance. See [Scripts reference](Scripts-Reference). |
| ADMX/ADML templates | 101 policies for Intune (en-US ADML only) and Group Policy (en-US and pt-BR). |

A fuller description is on [Architecture](Architecture).

## Reference profiles

Seven ready-made value sets (Audit, NotificationOnly, Relaxed, Balanced, Strict, Critical, SharedDevices) are documented on [Reference profiles](Reference-Profiles). Start every rollout in audit mode and move in stages, as described in [Rollout strategy](Rollout-Strategy).

## Where to go next

* Prerequisites: [Requirements](Requirements).
* Step-by-step cycle: [How the restart cycle works](How-the-Restart-Cycle-Works).
* Deployment: [Intune Win32 app](Intune-Win32-App), [Intune ADMX import](Intune-ADMX-Import), [Group Policy deployment](Group-Policy-Deployment).
* Limits you should know before a rollout: [Known limitations](Known-Limitations).
