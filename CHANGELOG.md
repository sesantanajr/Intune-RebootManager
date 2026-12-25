# Changelog

All notable changes are documented here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the
project uses [Semantic Versioning](https://semver.org/).

## [2.0.0] - 2026-12-25

The largest update so far: the whole solution was reviewed, and the service, the window, the policies, the installer and the Intune
scripts were corrected and rewritten where necessary. Version 2.0 reads every policy value of version 1.0 and adds one; some rules for
the deadline, the notice and the reminders were corrected (see *Fixed*).

### Read before you upgrade

* **Automatic restarts now really happen.** Version 1.0 asked Windows for the restart in a way that Windows refuses while a user is
  signed in (error 1191); only `RestartBehavior` = 2, which closes apps by force, worked. Where `ManagementMode` = 2,
  `MandatoryRestart` = 1 and `AuditMode` = 0 are set, computers that are over the limit restart after the upgrade. Where version 1.0
  had tried without success, the reminders start over with the minimum notice of the policy (`MinimumNoticeHours`, 4 hours by default);
  the visible countdown is the last part of it. Tell your users first, or go back to notify-only for the first days.
* **The upgrade is in place.** In Intune, let version 2.0.0 supersede version 1.0.0 with *Uninstall previous version* = No. The cycle,
  the used snoozes, the logs and the policy are kept; the snoozes start over only where automatic restarts of version 1.0 had failed.
* **The policies stay as they are.** Version 2.0 reads every value of version 1.0. The new ADMX has a namespace of its own and is
  imported next to the old one; import it when you want the new setting or the corrected texts.
* **Requirements:** Windows 10 version 1809 or later, or Windows 11, on x64; Windows 11 on ARM64.

### Changed

* **2 MB instead of 182 MB.** The programs run on the .NET Framework that is part of Windows instead of bringing their own copy of
  .NET. The window opens faster, and Windows Update keeps the runtime up to date. Why not Rust and why not .NET 10:
  [ADR 0001](docs/adr/0001-runtime.md).
* **One package for x64 and ARM64**: a single `.intunewin`, native on both.
* **The installer works like a transaction.** It checks Windows, the .NET Framework, the disk space and the SHA-256 of every file while
  the old version keeps running, replaces the files and waits until the new service answers. If anything fails, the previous version
  is put back and started again. After an interruption, for example a power failure, the next setup or the health remediation does that
  first. It refuses to replace a newer version (`-AllowDowngrade` overrides), only checks with `-WhatIf`, and returns the exit codes
  that Intune understands (1603, 1618, 1633, 1638). Details: [ADR 0002](docs/adr/0002-installer.md).
* The product is listed in *Settings > Apps* and can be removed there.
* Boot detection reads the numbers that Windows records (Kernel-Power 109, 41, Kernel-Boot 27, EventLog 6008). The localized text of
  event 1074 is only used when they are missing, so the display language of Windows does not matter any more.
* The namespace of the ADMX has a version (`Jornada365.Policies.RebootManager.V2`), so that a new version can be imported in Intune
  while the old one is in use. The help texts were reviewed against the code.
* The policy *Configure Restart Deadline* is now called *Configure Minimum Notice*: that is what it always set (`MinimumNoticeHours`).
  Its registry value and its technical name have not changed.
* The reminder program looks at the presentation, full-screen and microphone signals only when your policy uses them.
* The health remediation asks the service itself whether it works; the uptime scripts use its live answer. The scripts for detection,
  health and compliance work in the 32-bit and the 64-bit PowerShell, and without a signature where App Control or AppLocker
  restricts PowerShell.

### Added

* Setting *Reopen Applications After Restart* (`ReopenAppsAfterRestart`, on by default): Windows opens the apps again that support it.
* Users can cancel a restart that they scheduled, until it begins.
* As long as the last postponement is offered, the window and the notification say that the restart follows it.
* When the reminder program does not answer during the final countdown, for example because other software blocks it, Windows itself
  shows the user a message with the time of the restart.
* A shutdown that somebody else has scheduled (error 1190) does not use up an attempt. The service waits for it, but no longer than 24
  hours: then the restart takes its place.
* *Restart now* always asks first when other people are signed in to the same computer, and says that their sessions end too.
* `status` shows the version of the service, the last evaluation, the validity of the policy, the compliance, and says in words whether
  this computer will be restarted automatically and, if not, which setting prevents it. `preview --stage Scheduled`.
* Events 1002 (the service has a problem) and 1304 (scheduled restart cancelled).
* The service log says what holds an automatic restart that is due (calendar, protection against restart loops, nobody signed in), which
  signs of a pending update were found, who asked Windows for the restart, how, and what Windows answered.
* Attestation of the release files (`gh attestation verify`), and optional code signing in `Build-IntunePackage.ps1`.
* Tests of the installer, of the upgrade from version 1.0.0 and of the reminders in a real user session on Windows Server 2022, Windows
  Server 2025 and Windows 11 for ARM64, for every change. In addition 400 simulated computers with random policies, users and accidents,
  whose every step is compared with what the documentation promises.

### Fixed

Restart

* The restart failed with error 1191 while a user was signed in, and the window said "Restart requested" although Windows had refused.
* A restart was lost when it became due in the moment in which a message of the reminder program arrived.
* A countdown went on although the policy now gave more time, and a policy that was only half written could start one. A changed policy
  is now used when it has stayed the same for ten seconds.
* A policy that changed while the service missed the notification was used only after the service was started again.
* When Windows could not say who was signed in, the service took the computer for empty and could restart it without a countdown.
* When all postponements were used up, the window showed a later time than that of the restart. The time on the screen is now always the
  one at which the computer restarts.
* The minimum notice and the grace period of the first installation did not hold when all postponements were used up, and that grace
  period ended with the next restart of the computer, whoever asked for it.
* A computer whose first reminder was due on a weekend without reminders could show the final countdown before any reminder.
* When a policy begins to restart computers that were only reminded before, the reminders now start over, with the whole notice and all
  postponements.
* Choosing a time for the restart during the last postponement could start the countdown at once. A chosen time stayed on the screen when
  the deadline had moved before it: the service now cancels it, says so (event 1304) and reminds again.
* A slow answer of Windows Update held up the final countdown and every click. The service now asks in the background. A click that
  cannot be served within ten seconds is refused with an explanation and not carried out later.
* When the clock was corrected, pauses of the service lasted too long or ended too early. They now count from the start of Windows.
* The service could stay without any evaluation after an unexpected error, for example because of a damaged Windows Update Agent. It now
  tries again, and ends after five failures so that Windows starts it again.
* When a program ended right after it had connected to the service, the name of the pipe was free for a moment.
* Boots were recognized twice or not at all in some cases, for example after the clock had been set back, and a boot that does not count
  could be reported as "restart confirmed". An attempt that ended because the computer was shut down counted as a failed one.
* While the calendar or a missing user held a restart, that time used up `MaximumExceptionMinutes`. A meeting on the next day then did
  not hold the restart any more.
* A countdown that ran while the computer was asleep or while nobody was signed in could be too short to be seen. It is now shown again,
  normally for at least five minutes.

Reminders

* The first notification of a user was never sent: the state of the notifications can only be read after the first one.
* The reminders stopped while the policy was invalid. They now go on with the last valid policy; automatic restarts still wait until the
  policy is corrected.
* The window took the keyboard away from the app in use.
* The window of the final countdown could come up to a minute late and without a sound.
* A reminder could promise a restart at a time that was already over.
* A notification stayed on the screen, with its buttons, after the countdown had started or the reminder had been answered.
* The agent could stop asking the service for good, or repeat refused requests without a pause.
* A double click skipped the question before a restart; *Schedule* was offered when there was no time left; a refused snooze or restart
  was not explained; "1 days".
* Buttons were cut off with long texts or on small screens, and links were unreadable with some company colors.
* The support phone number was never shown; an invalid support address was. The alarm sound did not repeat in the final countdown.
* A screen reader could reach buttons and texts that were hidden, for example *Cancel schedule* with no restart scheduled.
* A window that closed because the session ended was logged as closed by the user, and the agent was started again in sessions that
  Windows was closing for the restart.

Installer and scripts

* After an upgrade the path of the service was registered without quotation marks (CWE-428).
* An upgrade failed while any program or console used the folder, and nothing brought the previous version back. An interrupted setup
  left files of both versions.
* On ARM64 and in the 32-bit PowerShell some scripts read the wrong part of the registry or did not start.
* The data folder and the folder above it are only used when SYSTEM or the administrators own them and they are not links. Links and
  permissions of others inside are removed.
* Custom compliance reported devices as not compliant right after every start and during updates, and trusted an old status when the
  service was stopped. The health detection raised false alarms after sleep, with long evaluation intervals and with
  `ComplianceReporting` = 0, and its remediation did not help when the service was running but did not answer.
* `Get-Configuration.ps1` showed nothing when it was started with `-File`, and `Get-Help` did not show the help of the scripts.
* Diagnostics tool: a mistyped command counted as success, `status --json` was not JSON when the service did not answer, and
  `preview --stage` accepted wrong names.
* Log lines were lost while another program had the log open. The hours of uptime in the events had a decimal comma or a decimal point,
  depending on the language of the computer, and event 1604 came every minute while Windows was shutting down.
* The anonymized diagnostics package could keep a name that has the same length as another one.

Policies

* The ADMX could not be imported again in Intune after a change, because the namespace was always the same.
* Help texts that contradicted the behavior, and broken punctuation in both languages.

### Removed

* The separate packages for x64 and ARM64, and the .NET runtime inside them.

## [1.0.0] - 2026-12-12

First release. The files were published again later the same way they are today, one zip for the Intune files, with unchanged
`.intunewin` files.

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
