<p align="center">
  <img src="assets/branding/hero-banner.png" alt="Intune Reboot Manager: enterprise restart management for Windows with Microsoft Intune and Group Policy" width="100%">
</p>

<p align="center">
  <b>English</b> · <a href="README.pt-BR.md">Português (Brasil)</a>
</p>

<p align="center">
  <a href="https://github.com/sesantanajr/Intune-RebootManager/releases/latest"><img alt="Release" src="https://img.shields.io/github/v/release/sesantanajr/Intune-RebootManager"></a>
  <a href="https://github.com/sesantanajr/Intune-RebootManager/releases"><img alt="Downloads" src="https://img.shields.io/github/downloads/sesantanajr/Intune-RebootManager/total"></a>
  <a href="https://github.com/sesantanajr/Intune-RebootManager/actions/workflows/ci.yml"><img alt="CI" src="https://github.com/sesantanajr/Intune-RebootManager/actions/workflows/ci.yml/badge.svg"></a>
  <img alt="Windows 10 1809 or later and Windows 11, x64 and ARM64" src="https://img.shields.io/badge/Windows-10%201809%2B%20%7C%2011%20%7C%20x64%20%7C%20ARM64-0078D4">
  <a href="LICENSE"><img alt="License: MIT" src="https://img.shields.io/badge/license-MIT-blue.svg"></a>
</p>

# Intune Reboot Manager

Computers that are never restarted keep pending updates, old drivers and memory leaks. Reboot Manager tells people when their
computer needs a restart, lets them postpone it within limits that you set and, only if you enable it, restarts the computer at a
deadline after a visible countdown. Everything is managed with Microsoft Intune or Group Policy.

## Download

**Version 2.0.0** · [all releases](https://github.com/sesantanajr/Intune-RebootManager/releases) · [what is new](https://github.com/sesantanajr/Intune-RebootManager/wiki/What-Is-New) · [changelog](CHANGELOG.md)

| File | What it is |
|---|---|
| **[Intune-RebootManager-2.0.0.intunewin](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0.intunewin)** | The app for Intune (Win32). One file for x64 and ARM64 |
| **[Intune-RebootManager-2.0.0-Intune-files.zip](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0-Intune-files.zip)** | ADMX/ADML templates, detection script, custom compliance and remediations |
| [Intune-RebootManager-2.0.0-Package.zip](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0-Package.zip) | The same app as plain files: Configuration Manager, Group Policy, manual installation |
| [SHA256SUMS.txt](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/SHA256SUMS.txt) | Checksums ([how to verify](#verify-the-download)) |

For Intune you need the first two files. Next: the **[step-by-step deployment guide](docs/en-US/DEPLOYMENT-GUIDE.md)** or the
[quick start](#quick-start-with-intune) below.

## What people see

| Reminder | Final countdown |
|---|---|
| ![Reminder with the buttons Postpone, Schedule and Restart now](docs/images/ui/en-US-Warning-light.png) | ![Final countdown before the restart, dark theme](docs/images/ui/en-US-FinalCountdown-dark.png) |

The pictures come from the application itself, with sample data. Colors, logo, names and texts are yours to change. English and
Portuguese (Brazil) are built in.

## Highlights

* **Clear rules.** The time counts from the last real restart. Sleep, hibernation, sign-out and shutdowns with Fast Startup do not
  reset it, and changing the clock does not move a deadline.
* **Reminders with an answer.** Notification, window and tray icon: postpone, choose a time, or restart now. Postponements get
  shorter (8 h, 4 h, 2 h, 1 h, 30 min by default) and never go past the deadline.
* **Safe by default.** A new installation only observes. An automatic restart needs [three explicit settings](#safe-by-default).
* **Respectful.** Presentations, full-screen apps, meetings, remote sessions, battery and critical apps can hold the countdown
  within a budget. Maintenance windows, active hours and weekends are supported. Apps may ask about unsaved work, unless you
  choose to force them.
* **Light.** 2 MB, on the .NET Framework that is part of Windows. No runtime to install or to update.
* **A precise installer.** It checks the computer and every file first, replaces the files, waits until the service
  answers, and puts the previous version back when something fails.
* **Centrally managed.** 102 policies (ADMX with English and Portuguese ADML), detection, remediations and custom compliance.
* **Observable.** CMTrace logs next to the Intune logs, Application Event Log, live status and anonymized diagnostics. No telemetry.

## Quick start with Intune

1. **Templates.** In *Devices > Configuration > Import ADMX*, import `ADMX\Intune-RebootManager.admx` with
   `ADMX\en-US\Intune-RebootManager.adml` from the *Intune files* and wait for the status *Available*.
2. **Policy.** Create a profile from *Imported Administrative templates*. Without a policy the product only observes, so this step
   can come later.
3. **App.** Add a *Windows app (Win32)* with the `.intunewin`:

   | Setting | Value |
   |---|---|
   | Install command | `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install.ps1` |
   | Uninstall command | `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Uninstall.ps1` |
   | Install behavior | System |
   | Operating system architecture | x64 and ARM64 |
   | Minimum operating system | Windows 10 1809 |
   | Detection rule | Custom script: `Win32-app\Detect.ps1` from the *Intune files* |

4. **Pilot.** Assign it to a small group, look at the logs, then go on to *NotificationOnly* and later to *Balanced*
   ([reference profiles](#reference-profiles)).
5. **Optional.** Remediations and custom compliance from the *Intune files*.

The [deployment guide](docs/en-US/DEPLOYMENT-GUIDE.md) shows every screen. For **Group Policy**, copy the ADMX and both ADML folders
to the Central Store and install the *Package* ([wiki](https://github.com/sesantanajr/Intune-RebootManager/wiki/Group-Policy-Deployment)).

**Try it without touching a computer:** `RebootManager.Diagnostics.exe simulate --profile Balanced --user AlwaysSnooze` prints the
whole cycle, and `preview --stage Warning` opens the window with sample data. Neither can restart anything.

## Safe by default

An automatic restart happens only when all three settings say so. The defaults never restart a computer.

| Setting | Default | Needed for an automatic restart |
|---|---|---|
| `AuditMode` | 1 (only observe) | 0 |
| `ManagementMode` | 1 (notify only) | 2 (enforce) |
| `MandatoryRestart` | 0 | 1 |

An invalid policy never restarts a computer either: the last valid one stays in use for the reminders, and automatic restarts stop
until it is corrected. A seventh automatic restart in one day, or a third one in a row right after a start, does not happen either:
the product then waits for 24 hours.

## How it works

```mermaid
flowchart LR
  A[Last valid restart] --> B[Monitoring]
  B -->|warning threshold, 120 h| C[Reminders and postponements]
  C -->|"only if you enabled restarts: 15 min before the deadline, or after the last postponement"| D[Final countdown, 15 min]
  D --> E[Restart]
  E --> A
```

A Windows service evaluates the policy and makes every decision. In each session it starts a small agent with the rights of the
user, which shows the reminders and passes on the answers through a protected named pipe. More in
[ARCHITECTURE.md](ARCHITECTURE.md).

## Reference profiles

| Profile | Mode | First reminder | Deadline | Postponements |
|---|---|---|---|---|
| Audit | Only observes, shows nothing | 120 h (only in the log) | 168 h (only in the log) | none |
| NotificationOnly | Reminders, never restarts by itself | 120 h | 168 h | 5 |
| Relaxed | Automatic restart | 240 h | 336 h | 6 |
| Balanced | Automatic restart | 120 h | 168 h | 5 |
| Strict | Automatic restart | 96 h | 120 h | 4 |
| Critical | Automatic restart | 48 h | 72 h | 3 |
| SharedDevices | Automatic restart from 22:00 to 05:00, waits up to 2 hours while several users are signed in | 120 h | 168 h | 3 |

The values are in [examples/Policies](examples/Policies) (to read, not Intune import files) and
[examples/Registry](examples/Registry) (for a lab).

## Requirements

| | |
|---|---|
| Windows | Windows 10 version 1809 or later and Windows 11 on x64; Windows 11 on ARM64 |
| .NET | .NET Framework 4.7.2 or later. It is part of these Windows versions |
| Intune | Win32 apps and ADMX import. Remediations need Windows Enterprise E3/E5, Education A3/A5 or VDA (Microsoft requirement) |
| Without Intune | Group Policy, or any tool that runs `Install.ps1` as administrator |

What was tested on which system, and what was not, is in [VALIDATION.md](VALIDATION.md). Start with a pilot group.

## Upgrade from version 1.0

* **App.** Add 2.0.0 as a new Win32 app that supersedes 1.0.0, with *Uninstall previous version* set to **No**. It replaces the
  old version in place. The restart cycle, the used postponements, the logs and the policy are kept. Only where version 1.0 had tried
  to restart without success, the reminders start over with the whole minimum notice (4 hours by default).
* **Policies.** Version 2.0 reads every value of version 1.0; nothing has to change. The new templates have a namespace of their
  own, so you can import them next to the old ones whenever you want the new setting.

Version 1.0 could not restart a computer while a user was signed in, unless apps were forced to close: Windows refused its request
(error 1191). Read [what is new](https://github.com/sesantanajr/Intune-RebootManager/wiki/What-Is-New#read-before-you-upgrade)
before you upgrade computers with automatic restarts, because now they do happen.

## Verify the download

```powershell
Get-FileHash .\Intune-RebootManager-2.0.0.intunewin -Algorithm SHA256   # compare with SHA256SUMS.txt
gh attestation verify .\Intune-RebootManager-2.0.0.intunewin --repo sesantanajr/Intune-RebootManager
```

The second command uses the [GitHub CLI](https://cli.github.com) and proves that the file was built from this repository by its
release workflow. The programs are not signed with a code-signing certificate; you can
[build and sign them yourself](https://github.com/sesantanajr/Intune-RebootManager/wiki/Building-from-Source).

## Documentation

| Document | Content |
|---|---|
| [Deployment guide](docs/en-US/DEPLOYMENT-GUIDE.md) | Intune step by step, with pictures of the portal |
| [Wiki](https://github.com/sesantanajr/Intune-RebootManager/wiki) | Deployment, operation, troubleshooting, FAQ |
| [Policy reference](docs/en-US/POLICY-REFERENCE.md) | Every policy, registry value, default and range |
| [Architecture](ARCHITECTURE.md) and [decisions](docs/adr) | Components, restart cycle, how the restart is requested, why C# and not Rust |
| [Validation](VALIDATION.md) | What was tested, how, and what was not |
| [Known limitations](KNOWN_LIMITATIONS.md) | What the product cannot do |
| [Security model](docs/en-US/SECURITY-MODEL.md) | Who can do what, threats, limits |
| [Traceability](docs/TRACEABILITY.md) and [references](docs/REFERENCES.md) | Each value from the ADMX to the code; Microsoft documentation behind each decision |

## Security

Reboot Manager does not create Defender exclusions, change UAC or the execution policy, download or run code, store credentials or
send telemetry. It never disables Fast Startup or Windows Update and never cancels restarts of Windows Update, Intune or
Configuration Manager. It is not tamper-proof against local administrators. Please report vulnerabilities privately, as described
in [SECURITY.md](SECURITY.md).

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md). Never test restarts on a computer that you need: use the simulator or a disposable virtual
machine.

## License and community

[MIT](LICENSE). Created by Sérgio Sant'Ana Júnior for the [Jornada 365](https://jornada365.cloud) community. Microsoft, Windows and
Intune are trademarks of the Microsoft group of companies; this project is not affiliated with Microsoft.
