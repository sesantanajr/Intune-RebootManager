# FAQ

Português (Brasil): [Perguntas frequentes](Perguntas-Frequentes)

Short answers to the questions administrators ask most, each with a pointer to the page that explains it. The answers describe what the product does today; where Microsoft behavior is undocumented, the answer says so.

## General

**Does installing the product restart devices?**
No. Without policy it only audits. An automatic restart needs `ManagementMode = 2` (Enforce), `MandatoryRestart = 1` and `AuditMode = 0` together ([Restart modes](Restart-Modes)).

**Does it need internet access?**
No. It has no telemetry and downloads nothing. Only optional remote branding images are fetched, from hosts you list ([Privacy](Privacy), [Branding](Branding)).

**Which Windows versions are supported?**
Windows 10 22H2 and Windows 11. Windows Server, LTSC 2019 or older and ARM64 are untested ([Requirements](Requirements), [Known limitations](Known-Limitations)).

**Is a .NET runtime required on the endpoints?**
No. The binaries are self-contained, which makes the package about 183 MB for win-x64 (measured on the 1.0.0 package; 78 MB as a zip) ([Building from source](Building-from-Source)).

**Where are the binaries?**
Download the [latest release](https://github.com/sesantanajr/Intune-RebootManager/releases/latest): one `.intunewin` (`x64-Intel-AMD` for almost every PC, `ARM64` for Arm devices) and `Intune-RebootManager-<version>-Intune-files.zip` with the ADMX/ADML and the Intune scripts. Follow the [Deployment guide with screenshots](Intune-Deployment-Step-by-Step). You can also build the package yourself ([Building from source](Building-from-Source)).

**Is it supported by Microsoft?**
No. It is an independent open-source project (MIT) for the Jornada 365 community, not affiliated with Microsoft.

## Deployment

**Which Intune features are used?**
A Win32 app for installation, ADMX import for policy, and optionally Remediations and Custom Compliance ([Intune Win32 app](Intune-Win32-App), [Intune ADMX import](Intune-ADMX-Import), [Intune Remediations](Intune-Remediations), [Intune Custom Compliance](Intune-Custom-Compliance)).

**Can I use Group Policy instead?**
Yes. Copy the ADMX and both ADML folders to the Central Store ([Group Policy deployment](Group-Policy-Deployment)).

**Why are the Intune settings in English only?**
Intune's ADMX import accepts only the en-US ADML. The user interface of the product is still localized ([Intune ADMX import](Intune-ADMX-Import)).

**Can I use the example `.reg` or JSON files in production?**
No. They are documentation and lab aids, not Intune import files ([Reference profiles](Reference-Profiles)).

**Are the scripts signed?**
No. Code signing, if you need it, is done by your organization with its own certificate ([Security model](Security-Model)).

**Do Remediations need special licensing?**
Microsoft documents Windows Enterprise E3/E5, Education A3/A5 or Windows VDA licensing for Intune Remediations. Check Microsoft's current documentation ([Intune Remediations](Intune-Remediations)).

## Behavior

**How is uptime measured?**
From the last valid boot with a monotonic clock. Changing the clock or time zone never moves a deadline. Sleep counts as uptime by default (`UptimeCalculation = 0`) ([Boot detection and Fast Startup](Boot-Detection-and-Fast-Startup)).

**What about Fast Startup?**
"Shut down" with Fast Startup keeps the same kernel session, so by default it does not reset the cycle. The product never disables Fast Startup. You can accept those boots with `AcceptHybridShutdown` or `BootValidationMode = 2`, knowing that updates may then not be applied ([Boot detection and Fast Startup](Boot-Detection-and-Fast-Startup)).

**What counts as a restart?**
Any new kernel session: a restart, a full shutdown (when `AcceptFullShutdown = 1`, default), a crash or power loss. A restart by Windows Update, Intune or Configuration Manager counts too.

**Can users postpone forever?**
No. Snoozes are limited in number and duration and never go beyond the start of the final countdown. The absolute deadline always applies ([Snooze strategies](Snooze-Strategies)).

**What does the default Balanced timeline look like?**
First reminder at 120 hours of uptime, deadline at 168 hours, five snoozes (8 h, 4 h, 2 h, 1 h, 30 min), a 15 minute countdown. A user who postpones every time reaches the countdown at about 135.5 hours ([How the restart cycle works](How-the-Restart-Cycle-Works)).

**Is there a way to stop restarts quickly?**
Set `AuditMode = 1` or `Enabled = 0` in the policy. The service applies it within seconds ([Rollout strategy](Rollout-Strategy)).

**What happens if the policy is invalid?**
The service keeps the last-known-good policy for display, reports `PolicyValid = 0` and does not restart automatically until the policy is fixed ([Troubleshooting](Troubleshooting)).

**Does it cancel Windows Update restarts?**
No. It never cancels restarts started by Windows Update, Intune or Configuration Manager, and never calls `AbortSystemShutdown` ([Windows Update integration](Windows-Update-Integration)).

**Do the Remediations restart the device?**
Never. The compliance remediation only asks the service to evaluate now ([Intune Remediations](Intune-Remediations)).

**What if nobody is signed in at the deadline?**
By default (`NoUserBehavior = 0`) the device restarts without a countdown. Set `NoUserBehavior = 1` to wait for a user ([Deadlines and final countdown](Deadlines-and-Final-Countdown)).

**Will it restart during a meeting or presentation?**
Presentations and meetings (a heuristic based on known meeting apps using the microphone) defer the automatic restart within a per-cycle budget of 120 minutes by default. Reminders are held below the Critical stage ([Exceptions and deferrals](Exceptions-and-Deferrals)).

**Can I restrict restarts to a night window?**
Yes, with a maintenance window; the absolute deadline can override it unless `DeadlinePrecedence = 1` ([Maintenance windows](Maintenance-Windows)).

**Does it work on shared computers?**
There is one cycle per device and all sessions can be notified; the SharedDevices profile adds a night window ([Shared and multi-user devices](Shared-and-Multi-User-Devices)).

**Can I change the texts and logo?**
Yes: company name, colors, logo, banner, icon, message texts with 15 variables and support contacts ([Branding](Branding), [Message variables](Message-Variables)).

**Is it accessible?**
The window supports keyboard navigation, screen readers, high contrast and per-monitor DPI ([Accessibility](Accessibility)).

## Operations

**Where are the logs?**
`J365-RebootManager-*.log` in the Intune Management Extension logs folder, or the product `Logs` folder, plus the Application log source `Jornada365-RebootManager` ([Logs](Logs), [Event IDs](Event-IDs)).

**How do I see the state of a device?**
`Get-Status.ps1`, `RebootManager.Diagnostics.exe status`, or the status registry key ([Status and reporting](Status-and-Reporting)).

**How do I test a profile without risk?**
Use `RebootManager.Diagnostics.exe simulate` and `preview` ([Testing and simulation](Testing-and-Simulation)).

**How do I collect diagnostics for support?**
`Export-Diagnostics.ps1`, which anonymizes names by default ([Exporting diagnostics](Exporting-Diagnostics)).

**How do I upgrade or remove it?**
Install the new package over the old one; uninstall with `Uninstall.ps1`. Policy values are never removed by the product ([Upgrade and uninstall](Upgrade-and-Uninstall)).

**Can an administrator disable it?**
Yes. A local administrator can stop the service or edit the registry; the product is not tamper-proof against administrators ([Security model](Security-Model)).

**How do I report a vulnerability or a bug?**
Vulnerabilities privately through GitHub Security Advisories; bugs as repository issues ([Security model](Security-Model)).
