# FAQ

Português (Brasil): [Perguntas frequentes](Perguntas-Frequentes)

Short answers to the questions that administrators ask most, each with a link to the page that explains it.

## General

**Does installing the product restart computers?**
No. Without a policy it only observes. An automatic restart needs `ManagementMode = 2` (Enforce), `MandatoryRestart = 1` and `AuditMode = 0` together ([Restart modes](Restart-Modes)).

**Where do I download it?**
On the [Download](Download) page: one `.intunewin` for all computers and one zip with the ADMX/ADML and the Intune scripts.

**Which versions of Windows are supported?**
Windows 10 from version 1809 (also LTSC 2019 and 2021) and Windows 11 on x64, and Windows 11 on ARM64. The installer checks this. Windows Server is not a target, although the automatic tests also run there ([Requirements](Requirements)).

**Do the computers need a runtime?**
No. The programs run on the .NET Framework 4.7.2 or later, which is part of these versions of Windows and is updated by Windows Update.

**How big is it?**
2 MB installed, 1 MB to download. Version 1.0 needed 182 MB, because it brought its own copy of .NET.

**Is it written in Rust?**
No, in C#. A rewrite was considered for version 2.0: the reasons are in [ADR 0001](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/adr/0001-runtime.md).

**Does it need internet access? Does it send data?**
No and no. There is no telemetry and nothing is downloaded. Only optional branding images are fetched, from hosts that you list ([Privacy](Privacy), [Branding](Branding)).

**Is it supported by Microsoft?**
No. It is an independent open-source project (MIT License) for the Jornada 365 community.

## Deployment

**Which Intune features are used?**
A Win32 app and an ADMX import; optionally Remediations and custom compliance ([Intune deployment step by step](Intune-Deployment-Step-by-Step)).

**Can I use Group Policy or another tool?**
Yes. The policies work with Group Policy ([Group Policy deployment](Group-Policy-Deployment)), and `Install.ps1` runs with any tool that starts it as SYSTEM or administrator ([Scripts reference](Scripts-Reference)).

**Why are the settings in English in Intune?**
Its ADMX import accepts only English texts. The reminders are still shown in the language of the user, English or Portuguese ([Intune ADMX import](Intune-ADMX-Import)).

**Intune and Group Policy set the same value. Who wins?**
Avoid it. The product reads one registry key and cannot know who wrote it.

**Are the programs and scripts signed?**
No. You can verify where they come from ([Download](Download#verify-the-download)), and sign your own build with your certificate ([Building from source](Building-from-Source)).

**Do Remediations need a license?**
Yes: Microsoft requires Windows Enterprise E3/E5, Education A3/A5 or Windows VDA for Remediations. They are optional ([Intune Remediations](Intune-Remediations)).

**How do I upgrade from version 1.0? Do I have to import the policies again?**
Add version 2.0.0 as an app that supersedes version 1.0.0, without uninstalling it. The policies can stay as they are ([What is new](What-Is-New), [Upgrade and uninstall](Upgrade-and-Uninstall)).

## Behavior

**How is the time measured?**
From the last restart that counts, with a clock that does not depend on the date and time of the computer. Changing the clock or the time zone never moves a deadline. Sleep counts by default (`UptimeCalculation = 0`).

**What counts as a restart?**
Everything that starts Windows anew: a restart, a full shutdown (`AcceptFullShutdown = 1`, default), a crash or a power failure. A restart by Windows Update, Intune or Configuration Manager counts too. Sleep, hibernation, signing out and locking do not ([Boot detection and Fast Startup](Boot-Detection-and-Fast-Startup)).

**And Fast Startup?**
*Shut down* with Fast Startup keeps Windows itself in memory, so by default it does not count. The product never disables Fast Startup. With `AcceptHybridShutdown = 1` these starts count, although updates may then not be finished.

**Can users postpone for ever?**
No. By default they can postpone five times, for 8 h, 4 h, 2 h, 1 h and 30 min, and never past the deadline. Closing the window is not a postponement: the reminder comes back ([Snooze strategies](Snooze-Strategies)).

**What does a normal cycle look like?**
With the default values: first reminder after 120 hours, deadline after 168 hours, countdown of 15 minutes. Somebody who postpones every time reaches the countdown after about 135.5 hours ([How the restart cycle works](How-the-Restart-Cycle-Works)).

**Why does the time in the reminder change?**
The reminder shows the moment of the restart. The last postponement brings it closer, because the restart follows it. A sign-in, a wake-up shortly before it or a policy with more time puts it later ([Deadlines and final countdown](Deadlines-and-Final-Countdown)).

**What if nobody is signed in at the deadline?**
By default the computer restarts without a countdown. `NoUserBehavior = 1` waits for a user ([Deadlines and final countdown](Deadlines-and-Final-Countdown)).

**What if several people are signed in?**
Everybody gets the reminders and sees the countdown. At its end the computer restarts for all of them ([Shared and multi-user devices](Shared-and-Multi-User-Devices)).

**What if somebody has unsaved work?**
Apps may ask about it, and Windows waits. An app that does not answer can hold the restart; the service then tries again. Only `RestartBehavior = 2` closes apps by force, and unsaved work is lost then ([Restart modes](Restart-Modes)).

**Does it restart during a meeting or a presentation?**
Presentations and meetings (recognized by a known meeting app that uses the microphone) hold the restart that follows the last postponement, by default for up to 120 minutes in each cycle. The absolute deadline (168 hours by default) does not wait for them, unless you set `DeadlinePrecedence = 1` ([Exceptions and deferrals](Exceptions-and-Deferrals)).

**Can restarts be limited to the night?**
Yes, with a maintenance window. By default the absolute deadline is stronger than the window; `DeadlinePrecedence = 1` changes that ([Maintenance windows](Maintenance-Windows)).

**Does it cancel restarts of Windows Update?**
No. It never cancels a restart of Windows Update, Intune or Configuration Manager ([Windows Update integration](Windows-Update-Integration)).

**Can somebody avoid the restart by scheduling a shutdown for next year?**
Not for long. While another shutdown is scheduled, Windows can refuse the service (error 1190). The service waits up to 24 hours for that shutdown and then takes its place. Only a computer with several people signed in is an exception ([Known limitations](Known-Limitations)).

**What happens when the policy is invalid?**
The reminders go on with the last valid policy, `PolicyValid` is 0, and nothing restarts automatically until the policy is corrected. Without an earlier valid policy the defaults apply: the product only observes ([Troubleshooting](Troubleshooting)).

**How do I stop everything quickly?**
Set `AuditMode = 1` or `Enabled = 0`. The service applies it about ten seconds after the device has received the policy, and stops a countdown that is running ([Rollout strategy](Rollout-Strategy)).

**Can I change the texts, the colors and the logo?**
Yes: names, colors, logo, banner, icon, texts with 15 variables, and support contacts ([Branding](Branding), [Message variables](Message-Variables)).

**Is it accessible?**
The window supports the keyboard, screen readers, high contrast, light and dark theme and different screen scales ([Accessibility](Accessibility)).

## Operations

**How do I see the state of a computer?**
`Get-Status.ps1`, `RebootManager.Diagnostics.exe status`, or the status key in the registry ([Status and reporting](Status-and-Reporting)).

**Why did a computer not restart?**
`RebootManager.Diagnostics.exe status` says it in words: the line *Automatic restart* tells what the policy allows, and the line *Deferral* what holds the restart now. Event 1602 has the answer of Windows when it refused ([Troubleshooting](Troubleshooting)).

**Where are the logs?**
`J365-RebootManager-*.log` next to the logs of Intune, or in the `Logs` folder of the product, and the Application event log ([Logs](Logs), [Event IDs](Event-IDs)).

**How do I test a configuration without risk?**
With `simulate` and `preview` of the diagnostics tool: neither of them can restart anything ([Testing and simulation](Testing-and-Simulation)).

**How do I collect data for support?**
With `Export-Diagnostics.ps1`. It replaces names of computers and users by default ([Exporting diagnostics](Exporting-Diagnostics)).

**Can a user get around it?**
A standard user cannot. A local administrator can stop the service or change the registry: the product is not tamper-proof against administrators, but Remediations and custom compliance show it ([Security model](Security-Model)).

**How do I report a bug or a vulnerability?**
Bugs as an [issue](https://github.com/sesantanajr/Intune-RebootManager/issues), vulnerabilities privately through [GitHub Security Advisories](https://github.com/sesantanajr/Intune-RebootManager/security/policy).
