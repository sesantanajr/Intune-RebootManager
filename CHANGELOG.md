# Changelog

All notable changes are documented here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the
project uses [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Changed

- Release assets reduced to four files: `x64-Intel-AMD.intunewin`, `ARM64.intunewin`, one `Intune-files.zip` (ADMX/ADML,
  detection, compliance and remediation scripts in folders, with a README) and `SHA256SUMS.txt`. The per-architecture
  script copies, the loose scripts and the raw package zips are gone. Release 1.0.0 was republished this way with the same
  `.intunewin` files (SHA-256 unchanged).

### Documentation

- Deployment guide, step 3: Win32 app screenshots from a real upload of the 1.0.0 arm64 package (no assignment).

## [1.0.0] - 2026-12-12

First release. See VALIDATION.md for what was tested and how.

### Added

* Intune deployment guide with real portal screenshots (EN `docs/en-US/DEPLOYMENT-GUIDE.md`, pt-BR
  `docs/pt-BR/GUIA-DE-IMPLANTACAO.md`, wiki pages *Intune deployment step by step* / *Implantacao no Intune passo a passo*).
* Manual workflow *Intune package*: builds the `.intunewin` with the Microsoft Win32 Content Prep Tool downloaded at run time
  and checked for a valid Microsoft signature (the tool is not stored in the repository).
* Windows service (LocalSystem, .NET 10, self-contained) with a restart state machine: Disabled, Monitoring, Warning, Snoozed,
  DeferredByException, FinalWarning, RestartPending, RestartInitiated, RestartCompleted, PolicyError, Recovery, AuditOnly.
* Monotonic cycle clock (with or without sleep), boot validation from System log events, Fast Startup handling,
  sleep/hibernate/sign-out never reset the cycle.
* Progressive, fixed, deadline-only, no-snooze and audit snooze strategies; deadline floors (minimum notice, first install
  grace, post-resume and post-logon grace); exceptions with a per-cycle budget; maintenance window, active hours and weekend.
* Three-key interlock for automatic restarts; graceful, mandatory and force-after-countdown restart behaviors; reboot-loop
  protection; retry limit and cooldown; policy re-read before restart; Windows Update pending restart coordination.
* WPF agent per user session: toast notifications (AUMID), accessible reminder window (keyboard, screen readers, high
  contrast, light/dark, Per-Monitor V2 DPI, multi-monitor), notification area icon, English and Portuguese (Brazil).
* White-label branding: names, colors, images (local, UNC, https allow-list, SHA-256), 15 message variables.
* Secure named pipe IPC with ACL, identity checks, closed command set and rate limit.
* ADMX/ADML (en-US, pt-BR) with 101 policies and 114 registry values, generated from one catalog with a traceability matrix.
* Seven reference profiles: Audit, Relaxed, Balanced, Strict, Critical, NotificationOnly, SharedDevices.
* Scripts: Install, Uninstall, Detect, Repair, Get-Status, Get-Configuration, Test-Configuration, Export-Diagnostics,
  Reset-State, Build, Build-IntunePackage; Remediations (health and reboot compliance); Custom Compliance discovery and rules.
* CMTrace logs in the IME folder with fallback and rotation, Application Event Log, anonymized diagnostics ZIP.
* Diagnostics CLI: status, validate-policy, effective-policy, simulate, preview, reevaluate, profiles, version.
* CI on Windows runners (build, xUnit, Pester, PSScriptAnalyzer, end-to-end install, UI previews) and a manual draft release.
