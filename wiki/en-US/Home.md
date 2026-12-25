**English** · [Português (Brasil)](Inicio)

![Intune Reboot Manager: restart management for Windows with Microsoft Intune and Group Policy](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/assets/branding/hero-banner.png)

# Intune Reboot Manager

Reminds people to restart their Windows computer, lets them postpone within your limits and, only if you decide so, restarts the computer after a visible countdown. For devices managed with Microsoft Intune or Group Policy.

![Reminder window with sample data](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/ui/en-US-Warning-light.png)

## Download

**Version 2.0.0** · [what is new](What-Is-New) · [all versions](https://github.com/sesantanajr/Intune-RebootManager/releases)

| File | What it is |
|---|---|
| **[Intune-RebootManager-2.0.0.intunewin](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0.intunewin)** | The app for Intune (Win32). One file for x64 and ARM64, 1 MB |
| **[Intune-RebootManager-2.0.0-Intune-files.zip](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0-Intune-files.zip)** | ADMX/ADML templates, detection script, remediations and custom compliance |

Other files, contents and how to verify them: [Download](Download).

## Start here

| If you want to | Read |
|---|---|
| **Deploy with Intune** | [Intune deployment step by step](Intune-Deployment-Step-by-Step), with screenshots |
| Deploy with Group Policy | [Group Policy deployment](Group-Policy-Deployment) |
| Upgrade from version 1.0 | [What is new](What-Is-New), then [Upgrade and uninstall](Upgrade-and-Uninstall) |
| Know what the product does and does not do | [Overview](Overview) |
| Check the requirements | [Requirements](Requirements) |
| Choose a configuration | [Reference profiles](Reference-Profiles) and [Rollout strategy](Rollout-Strategy) |
| Look up a setting | [Policy reference](Policy-Reference) |
| Solve a problem | [Troubleshooting](Troubleshooting) and [FAQ](FAQ) |
| Try it without touching a device | [Testing and simulation](Testing-and-Simulation) |

## Safe by default

* A new installation **only observes**: it calculates deadlines and writes logs, shows nothing to users and restarts nothing.
* An automatic restart needs three explicit settings together: `ManagementMode = 2` (Enforce), `MandatoryRestart = 1` and `AuditMode = 0`.
* An invalid policy never restarts a computer.
* The Intune scripts never restart a computer.
* The product never cancels a restart of Windows Update, Intune or Configuration Manager, and never disables Fast Startup or Windows Update.
* It is not tamper-proof against local administrators.

## Pages by topic

| Topic | Pages |
|---|---|
| Concepts | [Architecture](Architecture), [How the restart cycle works](How-the-Restart-Cycle-Works), [Boot detection and Fast Startup](Boot-Detection-and-Fast-Startup), [Snooze strategies](Snooze-Strategies), [Deadlines and final countdown](Deadlines-and-Final-Countdown), [Restart modes](Restart-Modes), [Exceptions and deferrals](Exceptions-and-Deferrals), [Maintenance windows](Maintenance-Windows), [Windows Update integration](Windows-Update-Integration) |
| Deployment | [Intune Win32 app](Intune-Win32-App), [Intune ADMX import](Intune-ADMX-Import), [Intune Remediations](Intune-Remediations), [Intune Custom Compliance](Intune-Custom-Compliance), [Upgrade and uninstall](Upgrade-and-Uninstall) |
| User experience | [Notifications](Notifications), [Branding](Branding), [Message variables](Message-Variables), [Accessibility](Accessibility), [Shared and multi-user devices](Shared-and-Multi-User-Devices) |
| Operations | [Scripts reference](Scripts-Reference), [Diagnostics CLI](Diagnostics-CLI), [Logs](Logs), [Event IDs](Event-IDs), [Status and reporting](Status-and-Reporting), [Exporting diagnostics](Exporting-Diagnostics), [Registry reference](Registry-Reference) |
| Security | [Security model](Security-Model), [Privacy](Privacy), [Known limitations](Known-Limitations) |
| Development | [Building from source](Building-from-Source), [Testing and simulation](Testing-and-Simulation) |

## At a glance

| Item | Value |
|---|---|
| Service | `J365RebootManager` (*Jornada 365 Reboot Manager*), LocalSystem, automatic (delayed) start |
| Programs | `C:\Program Files\Jornada365\RebootManager` |
| Data | `C:\ProgramData\Jornada365\RebootManager` (State, Cache, Assets, Logs, Diagnostics) |
| Policy key | `HKLM\SOFTWARE\Policies\Jornada365\RebootManager` |
| Status key | `HKLM\SOFTWARE\Jornada365\RebootManager\Status` |
| Event log | Application, source `Jornada365-RebootManager`, IDs 1000 to 2200 |
| Log files | `J365-RebootManager-*.log`, CMTrace format, next to the logs of Intune |
| Policies | 102 policies, 115 registry values, ADML in English and Portuguese |
| Languages of the reminders | English (US) and Portuguese (Brazil) |

## Project

Open source under the [MIT License](https://github.com/sesantanajr/Intune-RebootManager/blob/main/LICENSE), made for the [Jornada 365](https://jornada365.cloud) community. Not affiliated with Microsoft. [Repository](https://github.com/sesantanajr/Intune-RebootManager) · [Changelog](https://github.com/sesantanajr/Intune-RebootManager/blob/main/CHANGELOG.md) · [What was tested](https://github.com/sesantanajr/Intune-RebootManager/blob/main/VALIDATION.md) · [Report a problem](https://github.com/sesantanajr/Intune-RebootManager/issues) · [Report a vulnerability](https://github.com/sesantanajr/Intune-RebootManager/security/policy)
