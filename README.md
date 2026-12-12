<p align="center">
  <img src="assets/branding/hero-banner.png" alt="Intune Reboot Manager: enterprise restart management for Windows with Microsoft Intune and Group Policy" width="100%">
</p>

<p align="center">
  <b>English</b> · <a href="README.pt-BR.md">Português (Brasil)</a>
</p>

<p align="center">
  <a href="https://github.com/sesantanajr/Intune-RebootManager/actions/workflows/ci.yml"><img alt="CI" src="https://github.com/sesantanajr/Intune-RebootManager/actions/workflows/ci.yml/badge.svg"></a>
  <a href="LICENSE"><img alt="License: MIT" src="https://img.shields.io/badge/license-MIT-blue.svg"></a>
  <a href="https://github.com/sesantanajr/Intune-RebootManager/releases/latest"><img alt="Release" src="https://img.shields.io/github/v/release/sesantanajr/Intune-RebootManager"></a>
  <a href="https://github.com/sesantanajr/Intune-RebootManager/releases"><img alt="Downloads" src="https://img.shields.io/github/downloads/sesantanajr/Intune-RebootManager/total"></a>
</p>

# Intune Reboot Manager

Enterprise Windows reboot management solution with progressive snooze, customizable notifications, corporate branding,
mandatory restart enforcement, and centralized ADMX/ADML policies for Microsoft Intune and Group Policy.

Devices that are never restarted keep pending updates, drivers and memory leaks. Reboot Manager tells users when their computer
needs a restart, lets them postpone within limits you define and, only if you enable it, restarts the device at a deadline after
a visible countdown.

## Highlights

* **Clear cycle**: uptime is measured from the last valid boot with a monotonic clock; sleep, hibernation, sign-out and user
  switching never reset it. Fast Startup shutdowns are handled explicitly and Fast Startup is never disabled.
* **Progressive snooze**: 8 h, 4 h, 2 h, 1 h, 30 min by default; fixed, deadline-only, no-snooze and audit strategies. Snoozes
  never go beyond the deadline.
* **Safe by default**: a fresh install only audits. An automatic restart needs three explicit settings (Enforce,
  MandatoryRestart and audit off). An invalid policy never restarts a device.
* **Respectful**: presentations, full-screen apps, meetings (heuristic), RDP, battery, critical apps and locked sessions can hold
  the countdown within a budget you set; maintenance windows, active hours and weekends are respected.
* **Your brand**: company and app names, colors, logo, banner, icon, messages with 15 variables, support links. English and
  Portuguese (Brazil) built in.
* **Native experience**: Windows toasts plus an accessible window (keyboard, screen readers, high contrast, light and dark,
  Per-Monitor DPI, multi-monitor) and a notification area icon. Closing a window never grants a snooze.
* **Managed centrally**: 101 ADMX policies (en-US and pt-BR ADML), Intune Win32 app scripts, Remediations and Custom Compliance.
* **Observable**: CMTrace logs in the Intune Management Extension folder, Application Event Log, local status for reporting and
  anonymized diagnostics.

## How it works

```mermaid
flowchart LR
  A[Last valid boot] --> B[Monitoring]
  B -->|warning threshold, 120 h| C[Reminders and snoozes]
  C -->|deadline minus countdown, or snoozes used| D[Final countdown, 15 min]
  D -->|only when automatic restart is enabled| E[Restart]
  E --> A
```

A LocalSystem service evaluates the policy and owns the cycle state. In each signed-in session it starts a small agent with the
user's own token to show toasts and the reminder window. The agent talks to the service over a locked-down named pipe; every
decision stays in the service. See [ARCHITECTURE.md](ARCHITECTURE.md).

## User interface

The pictures below are produced by the real application in preview mode with sample data
(`RebootManager.UI.exe --preview <stage> --screenshot <file>`), rendered by CI on Windows. They are not mockups, and no restart
is involved in preview mode.

| Reminder (warning stage) | Final countdown |
|---|---|
| ![Reminder window, warning stage, light theme, sample data](docs/images/ui/en-US-Warning-light.png) | ![Reminder window, final countdown, dark theme, sample data](docs/images/ui/en-US-FinalCountdown-dark.png) |

## Requirements

* Windows 10 22H2 or Windows 11, x64 (an ARM64 build is produced but not yet tested on ARM64 hardware).
* Microsoft Intune (Win32 app, ADMX import, optional Remediations and Custom Compliance) or Active Directory Group Policy.
* Nothing else to install: the binaries are self-contained (.NET 10 LTS).
* Remediations require Windows Enterprise E3/E5, Education A3/A5 or Windows VDA licensing (Microsoft requirement).

## Quick start (Intune)

**Step-by-step guide with portal screenshots: [docs/en-US/DEPLOYMENT-GUIDE.md](docs/en-US/DEPLOYMENT-GUIDE.md)**

<p align="center"><img src="docs/images/intune/10-profile-review.png" width="780" alt="Intune configuration profile created from the imported ADMX (Balanced values)"></p>

1. **Download** the [latest release](https://github.com/sesantanajr/Intune-RebootManager/releases/latest): one `.intunewin`
   (`x64-Intel-AMD` for almost every PC, `ARM64` for Arm devices) and `Intune-files.zip` with the ADMX/ADML and the Intune
   scripts (or build from source, see the wiki).
2. **Policies**: in *Devices > Configuration > Import ADMX*, upload `ADMX\Intune-RebootManager.admx` with
   `ADMX\en-US\Intune-RebootManager.adml` from the zip, then create a profile from the imported template. Intune accepts only the
   en-US ADML; the pt-BR ADML is for Group Policy.
3. **App**: add a Win32 app with the `.intunewin`. Install command
   `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install.ps1`, uninstall command
   `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Uninstall.ps1`, install behavior *System*, detection script
   `Win32-app\Detect.ps1` from the zip (run as a 64-bit process).
4. **Start in audit**, review the logs, then move a pilot group to *NotificationOnly* and later to *Balanced*.
5. Optional: Remediations (`Detect-`/`Remediate-RebootManagerHealth`, `Detect-`/`Remediate-RebootCompliance`) and Custom
   Compliance (`Discovery-RebootCompliance.ps1` with `RebootCompliance.json`).

> **Not tested yet** ([VALIDATION.md](VALIDATION.md)): the reminders and the window in a real Windows 10/11 user session, a
> real automatic restart, installation through Intune on a device and ARM64 hardware. Start with a pilot group in audit mode.

Group Policy: copy the ADMX and both ADML folders to the Central Store. Step-by-step guides are in the
[wiki](https://github.com/sesantanajr/Intune-RebootManager/wiki).

## Reference profiles

| Profile | Mode | First reminder | Deadline | Snoozes |
|---|---|---|---|---|
| Audit | Audit only | 120 h | 168 h | logged only |
| NotificationOnly | Reminders, never restarts automatically | 120 h | 168 h | 5 |
| Relaxed | Automatic restart | 240 h | 336 h | 6 |
| Balanced | Automatic restart | 120 h | 168 h | 5 |
| Strict | Automatic restart | 96 h | 120 h | 4 |
| Critical | Automatic restart | 48 h | 72 h | 3 |
| SharedDevices | Automatic restart in the 22:00-05:00 window, waits while several users are signed in | 120 h | 168 h | 3 |

Profiles are in [examples/Policies](examples/Policies) (documentation, not Intune import files) and
[examples/Registry](examples/Registry) (lab use only). Try one without touching a device:
`RebootManager.Diagnostics.exe simulate --profile Balanced --user AlwaysSnooze`.

## Documentation

| Document | Content |
|---|---|
| [Policy reference](docs/en-US/POLICY-REFERENCE.md) | Every policy, registry value, default, range and dependency |
| [Traceability](docs/TRACEABILITY.md) | ADMX, ADML, registry, code, tests and docs for each value |
| [Architecture](ARCHITECTURE.md) | Components, state machine, boot validation, IPC, restart execution |
| [Security](SECURITY.md) | Threat model and what the product never does |
| [Known limitations](KNOWN_LIMITATIONS.md) | Including the en-US-only ADML limit of the Intune ADMX import |
| [Validation](VALIDATION.md) | What was tested, how, and what was not |
| [References](docs/REFERENCES.md) | Microsoft documentation used for each decision |
| [Deployment guide](docs/en-US/DEPLOYMENT-GUIDE.md) | Intune step by step, with screenshots |
| [Wiki](https://github.com/sesantanajr/Intune-RebootManager/wiki) | Deployment, operations, troubleshooting and FAQ |

## Security

Reboot Manager does not create Defender exclusions, change UAC or the execution policy, download or run code, store credentials
or send telemetry. It never disables Fast Startup or Windows Update and never cancels restarts started by Windows Update, Intune or
Configuration Manager. It is not tamper-proof against local administrators. Report vulnerabilities privately as described in
[SECURITY.md](SECURITY.md).

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md). Never test restarts on a real computer: use the simulator or a disposable VM.

## License and community

[MIT](LICENSE). Created by Sérgio Sant'Ana Júnior for the [Jornada 365](https://jornada365.cloud) community.
Microsoft, Windows and Intune are trademarks of the Microsoft group of companies; this project is not affiliated with Microsoft.
