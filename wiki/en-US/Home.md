**English** · [Português (Brasil)](Inicio)

# Intune Reboot Manager

Intune Reboot Manager is a restart-management product for Windows devices managed with Microsoft Intune or Active Directory Group Policy. A LocalSystem service measures how long a device has run since its last valid boot, a small agent in each signed-in session reminds the user, and, only if you enable it, the service restarts the device at a deadline after a visible countdown. Policies are delivered as ADMX/ADML templates; deployment uses a Win32 app, with optional Intune Remediations and Custom Compliance for health and reporting.

The current version is 1.0.0 (first published release, 2026-12-12; see the [changelog](https://github.com/sesantanajr/Intune-RebootManager/blob/main/CHANGELOG.md)). The project is MIT licensed and created for the [Jornada 365](https://jornada365.cloud) community. It is not affiliated with Microsoft.

## Safety in one minute

* A fresh install **only audits**: it calculates deadlines and writes logs and status, but shows nothing to users and restarts nothing.
* An automatic restart needs three explicit settings together: `ManagementMode = Enforce`, `MandatoryRestart = 1` and `AuditMode = 0`.
* An invalid policy never restarts a device.
* The product never cancels a restart started by Windows Update, Intune or Configuration Manager, and never disables Fast Startup or Windows Update.
* It is not tamper-proof against local administrators.
* Intune Remediations scripts shipped with the product never restart a device.

## Start here

| If you want to... | Read |
|---|---|
| Understand what the product does and does not do | [Overview](Overview) |
| Check prerequisites | [Requirements](Requirements) |
| See how the pieces fit together | [Architecture](Architecture) |
| Follow one restart cycle from boot to restart | [How the restart cycle works](How-the-Restart-Cycle-Works) |
| Deploy with Intune | [Intune deployment step by step](Intune-Deployment-Step-by-Step) (with screenshots), or the detailed pages [Intune Win32 app](Intune-Win32-App) and [Intune ADMX import](Intune-ADMX-Import) |
| Deploy policies with Group Policy | [Group Policy deployment](Group-Policy-Deployment) |
| Pick a starting configuration | [Reference profiles](Reference-Profiles) and [Rollout strategy](Rollout-Strategy) |
| Look up a setting | [Policy reference](Policy-Reference) and [Registry reference](Registry-Reference) |
| Investigate a problem | [Troubleshooting](Troubleshooting), [Logs](Logs), [Event IDs](Event-IDs) |
| Try a profile without touching a device | [Testing and simulation](Testing-and-Simulation) |

## Main pages by topic

* **Concepts**: [Boot detection and Fast Startup](Boot-Detection-and-Fast-Startup), [Snooze strategies](Snooze-Strategies), [Deadlines and final countdown](Deadlines-and-Final-Countdown), [Restart modes](Restart-Modes), [Exceptions and deferrals](Exceptions-and-Deferrals), [Maintenance windows](Maintenance-Windows), [Windows Update integration](Windows-Update-Integration).
* **User experience**: [Notifications](Notifications), [Branding](Branding), [Message variables](Message-Variables), [Accessibility](Accessibility), [Shared and multi-user devices](Shared-and-Multi-User-Devices).
* **Deployment**: [Building from source](Building-from-Source), [Intune Remediations](Intune-Remediations), [Intune Custom Compliance](Intune-Custom-Compliance), [Upgrade and uninstall](Upgrade-and-Uninstall).
* **Operations**: [Scripts reference](Scripts-Reference), [Diagnostics CLI](Diagnostics-CLI), [Status and reporting](Status-and-Reporting), [Exporting diagnostics](Exporting-Diagnostics), [FAQ](FAQ).
* **Security**: [Security model](Security-Model), [Privacy](Privacy), [Known limitations](Known-Limitations).

## At a glance

| Item | Value |
|---|---|
| Service | `J365RebootManager` ("Jornada 365 Reboot Manager"), LocalSystem, automatic (delayed) start |
| Binaries | `C:\Program Files\Jornada365\RebootManager` |
| Data | `C:\ProgramData\Jornada365\RebootManager` (State, Cache, Assets, Logs, Diagnostics) |
| Policy key | `HKLM\SOFTWARE\Policies\Jornada365\RebootManager` |
| Status key | `HKLM\SOFTWARE\Jornada365\RebootManager\Status` |
| Event Log | Application log, source `Jornada365-RebootManager`, event IDs 1000-2200 |
| Log files | `J365-RebootManager-Service.log`, `-UI.log`, `-Policy.log` (CMTrace format) |
| Policies | 101 ADMX policies writing 114 registry values (en-US and pt-BR ADML) |
| Interface languages | English (US) and Portuguese (Brazil) |

The wiki is available in English and in Portuguese (Brazil): [Português (Brasil)](Inicio).
