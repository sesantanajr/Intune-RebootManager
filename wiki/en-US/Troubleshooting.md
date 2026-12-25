# Troubleshooting

Português (Brasil): [Solução de problemas](Solucao-de-Problemas)

Start with the first checks: they name the cause in most cases. Then look up the symptom. No command on this page restarts the computer, and only the ones marked as *repair* change something.

## First checks

```powershell
& "$env:ProgramFiles\Jornada365\RebootManager\RebootManager.Diagnostics.exe" status
& "$env:ProgramFiles\Jornada365\RebootManager\RebootManager.Diagnostics.exe" validate-policy
```

| What you see | What it means |
|---|---|
| `Automatic restart: yes, …` | This computer will be restarted at its deadline, or earlier, after the last snooze |
| `Automatic restart: no (AuditMode = 1, …)` | The settings in parentheses prevent it |
| `Mode: AuditOnly` | The product only observes: no reminders, no restarts. This is the default |
| `Deferral: …` | What is holding the restart now (table [below](#the-computer-did-not-restart)) |
| `Service not reachable`, exit code 2 | The service is stopped, starting or hanging. The last known status is shown |
| `Result: INVALID` | A value is wrong. The lines above name it. The reminders go on with the last valid policy; nothing restarts automatically |

More detail is in the log `J365-RebootManager-Service.log` ([Logs](Logs)) and in the Application event log, source `Jornada365-RebootManager` ([Event IDs](Event-IDs)).

## Installation

| Symptom | Cause | What to do |
|---|---|---|
| Exit code 1603 | A file of the package does not match `manifest.json` | Download the `.intunewin` again, compare it with `SHA256SUMS.txt` and upload it again |
| Exit code 1618 | Another setup of the product is running, or a file or the service is in use | Nothing: Intune tries again |
| Exit code 1633 | Windows, architecture, .NET Framework or disk space not supported | The install log names the reason ([Requirements](Requirements)) |
| Exit code 1638 | A newer version is installed | Use the newer package, or `-AllowDowngrade` on purpose ([Upgrade and uninstall](Upgrade-and-Uninstall)) |
| Exit code 1 | Anything else, for example the new service did not answer | Read `J365-RebootManager-Install.log`. The previous version is back and runs |
| A file `RebootManager.undo` is next to the installation folder | A setup was interrupted, for example by a power failure | Nothing: the next setup or the health Remediation puts the previous version back ([Upgrade and uninstall](Upgrade-and-Uninstall)) |
| Intune says *not detected* after a successful installation | Detection script and package are from different versions, or the service was removed | Use `Detect.ps1` and `.intunewin` of the same release ([Intune Win32 app](Intune-Win32-App)) |
| Intune says *Not applicable* | The requirements of the app exclude the device | Select x64 **and** ARM64, and Windows 10 1809 as the minimum. One package serves both |

## The service

| Symptom | Cause | What to do |
|---|---|---|
| Service stopped or disabled | Somebody stopped it, or it ended because of repeated errors (event 1002) | *Repair:* run `Repair.ps1`. The health Remediation does it for you ([Intune Remediations](Intune-Remediations)) |
| The service runs but does not answer | It hangs or is still starting | Wait one minute, then *repair:* `Repair.ps1` restarts it |
| `Repair.ps1` ends with 2 | Not installed, or program files are missing or damaged | Deploy the app again |
| Event 1002 | An evaluation failed. The service tries again; after five failures in a row it ends and Windows starts it again | The event contains the error. Please [report it](https://github.com/sesantanajr/Intune-RebootManager/issues) |
| Event 1700 | The file with the cycle was damaged | Nothing: the backup is used, or a new cycle starts with the first-installation grace period |
| There is no status key in the registry | `ComplianceReporting = 0`, or no evaluation yet | Expected. `status` asks the service directly |

## The policy

| Symptom | Cause | What to do |
|---|---|---|
| `Get-Configuration.ps1` lists nothing | The profile has not arrived, or it is assigned to users | Assign it to **devices** and synchronize ([Intune ADMX import](Intune-ADMX-Import)) |
| `PolicyValid = 0`, event 1101; state `PolicyError`, or `AuditOnly` when there was no valid policy before | A value has the wrong type or is out of range, or values contradict each other (for example the warning threshold is not below the maximum uptime) | `validate-policy` names it. Correct the profile |
| Mode `AuditOnly` although you want restarts, `PolicyValid = 1` | `AuditMode` is still 1. *Not configured* does not turn it off: set *Enable Audit Mode* to **Disabled** | [Restart modes](Restart-Modes) |
| Mode `NotifyOnly` although `ManagementMode = 2` | `MandatoryRestart` is not 1 | Enable *Enable Mandatory Restart* |
| A setting has no effect | Wrong name or type. Unknown values are ignored with a warning in `J365-RebootManager-Policy.log` | Compare with the [Policy reference](Policy-Reference) |
| The ADMX import fails | Portuguese ADML, or the namespace is in use | [Intune ADMX import](Intune-ADMX-Import#problems) |

## Users do not see reminders

| Symptom | Cause | What to do |
|---|---|---|
| Nothing at all, mode `AuditOnly` or `Disabled` | By design | Move on to *Remind* ([Rollout strategy](Rollout-Strategy)) |
| Nothing yet, state `Monitoring` or `Snoozed` | The first reminder comes after 120 hours by default, or a snooze is running | Expected |
| The notification is only in the notification center | *Do not disturb* is on. Windows does not tell programs about it | `NotificationMode` 1 or 2 also opens the window. The final countdown always does ([Notifications](Notifications)) |
| The reminder waits during a presentation, a meeting or a full-screen app (the last one only with `DeferDuringFullScreen = 1`) | By design, until the last four hours before the deadline | [Exceptions and deferrals](Exceptions-and-Deferrals) |
| No reminders on Saturday and Sunday | `WeekendBehavior = 1` | [Maintenance windows](Maintenance-Windows) |
| Event 2101 | The agent could not be started in the session, or it does not answer | *Repair:* `Repair.ps1`. The service tries again every two minutes. Look also whether other security software blocks `RebootManager.UI.exe` |
| A plain message of Windows with an OK button says when the computer restarts | No agent answered during the final countdown, so Windows told the user instead (event 2101) | The same as for event 2101 |
| Only one of several users sees reminders | `SharedDeviceBehavior = 1`: only the person at the screen | [Shared and multi-user devices](Shared-and-Multi-User-Devices) |
| The window says *The service is busy and did nothing* | The click had to wait for more than ten seconds, for example because the computer is very busy. Nothing happens later either | Try again in a minute. If it stays, *repair:* `Repair.ps1` |
| The restart that the user had scheduled is gone, event 1304 | The deadline comes before that time now, for example because of a new policy or of an update that waits for a restart. Or the policy now sets audit mode or disables the product | Expected. In the first case the reminders are back, and an earlier time can be chosen |
| The window closes by itself | Nobody answered for 10 minutes (`IgnoredNotificationTimeoutMinutes`) | Expected; it comes back. The final countdown stays |

## The computer did not restart

`Deferral` in the output of `status` says what is holding it:

| Deferral | Meaning |
|---|---|
| `MaintenanceWindow`, `ActiveHours`, `Weekend` | The calendar does not allow it now ([Maintenance windows](Maintenance-Windows)) |
| `Exception:…` | Presentation, meeting, battery, critical app or another exception, until its budget is used up ([Exceptions and deferrals](Exceptions-and-Deferrals)) |
| `WaitingForUserSession` | Nobody is signed in and `NoUserBehavior = 1` |
| `RebootLoopProtection` | Event 1603: too many automatic restarts in a short time. Automatic restarts pause for 24 hours. Find out why the computer restarted so often |

| Other causes | How to recognize them |
|---|---|
| The product must not restart this computer | `Automatic restart: no (…)` |
| **An app holds the restart** | Event 1600 says *accepted by Windows*, but the computer stays on. Windows waits for an app with unsaved work. After 10 minutes event 1602 follows and, by default, a new countdown. `RestartBehavior = 2` closes apps by force ([Restart modes](Restart-Modes)) |
| Windows refused the request | Event 1602 with the last error code. The line with *Calls:* in `J365-RebootManager-Service.log` names every call that was tried. Error 1191 in it is normal when several people are signed in: the service then uses another call |
| Another program or user has scheduled a shutdown | Event 1602 with error 1190. The service tries again after the cooldown (30 minutes by default) and does not count it as an attempt. 24 hours after the first refusal the restart takes the place of that shutdown ([exception](Known-Limitations): several people signed in). Event 1074 in the **System** log names the program and the user. If people schedule shutdowns to avoid the restart, you can take away the user right *Shut down the system*: the Start menu then offers no restart, but *Restart now* of the reminder still works |
| Windows is already shutting down | Event 1604 |
| All retries are used | State `RestartPending`. Reminders go on until the next restart. Automatic restarts begin again earlier when the policy allows more attempts (`RestartRetryLimit`) or another behavior (`RestartBehavior`) |
| The boot records cannot be read | Event 1900: automatic restarts wait until the System log can be read again |

Version 1.0 could not restart a computer while a user was signed in, unless apps were forced to close. If you see event 1602 with error 1191 as the only call, [upgrade](Upgrade-and-Uninstall).

## The computer restarted unexpectedly

1. Look for event **1600** in the Application log. It says why: *Maximum uptime deadline*, *All snoozes used*, *Deadline reached with no user signed in*, *Restart scheduled by the user* or *Restart now by …*.
2. No event 1600? Then it was not this product. Event 1074 in the **System** log names the program and the user, for example Windows Update.
3. If it was this product and should not have been: check which profile gives this device `ManagementMode = 2`, `MandatoryRestart = 1` and `AuditMode = 0`.

## The time does not start again after a shutdown

*Shut down* with Fast Startup keeps Windows itself in memory, so it is not a restart. Event 1011 says so. Use *Restart*, or accept these starts with `AcceptHybridShutdown = 1` ([Boot detection and Fast Startup](Boot-Detection-and-Fast-Startup)).

If a real restart was not recognized, export the diagnostics: `events-boot.txt` contains the events that Windows recorded (Kernel-Boot 27, Kernel-General 12, Kernel-Power 41 and 109, User32 1074, EventLog 6008).

## Texts, colors and images

| Symptom | Cause |
|---|---|
| The built-in image is shown instead of yours | Event 2200 names the reason: file missing, format, size, host not in the list, or another SHA-256 ([Branding](Branding)) |
| A color is not used | The value is not in the form `#RRGGBB`, or high contrast is on in Windows, which is stronger |
| A text shows `{Something}` | The variable does not exist or is spelled differently ([Message variables](Message-Variables)) |

## Report a problem

1. Export the diagnostics ([Exporting diagnostics](Exporting-Diagnostics)). Names of computers and users are replaced. Look at the files before you share them.
2. If more detail is needed, set `DiagnosticMode = 1` for a short time, repeat the problem and export again.
3. Open an [issue](https://github.com/sesantanajr/Intune-RebootManager/issues) with the version (`RebootManager.Diagnostics.exe version`), the version of Windows, what happened and what you expected. Report vulnerabilities [privately](https://github.com/sesantanajr/Intune-RebootManager/security/policy).
