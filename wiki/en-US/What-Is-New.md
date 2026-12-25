# What is new in version 2.0

Português (Brasil): [Novidades](Novidades)

Version 2.0.0 is the largest update so far. Service, window, policies, installer and Intune scripts were reviewed and corrected, and rewritten where necessary. Version 2.0 reads every policy value of version 1.0 and adds one; some rules for the deadline, the notice and the reminders were corrected. The complete list is in the [changelog](https://github.com/sesantanajr/Intune-RebootManager/blob/main/CHANGELOG.md). **[Download](Download)**

## Read before you upgrade

**Automatic restarts now really happen.** Version 1.0 asked Windows for the restart in a way that Windows refuses while a user is signed in (error 1191). Only `RestartBehavior = 2`, which closes apps by force, worked. If you use automatic restarts (`ManagementMode = 2`, `MandatoryRestart = 1`, `AuditMode = 0`), computers over the limit restart after the upgrade. Where version 1.0 had tried without success, the reminders start over with the minimum notice of your policy (`MinimumNoticeHours`, 4 hours by default). The visible countdown is the last part of it, and then the computer restarts.

So tell your users first, or set `ManagementMode = 1` (notify only) for the first days and see in the reports how many devices are overdue ([Rollout strategy](Rollout-Strategy)).

## In numbers

| | Version 1.0 | Version 2.0 |
|---|---|---|
| Installed size | 182 MB, 309 files | 2 MB, 17 program files |
| Download for Intune | 78 MB (x64) or 74 MB (ARM64) | 1 MB for x64 and ARM64 |
| Runtime | A copy of .NET 10 in every package | .NET Framework, part of Windows and updated by Windows Update |
| Reminder window on the screen (one computer, three starts) | 0.8 to 2.2 s | 0.4 to 0.8 s |
| Policies | 101 | 102 |
| Upgrade that fails | The service could stay stopped | The previous version comes back and runs |

Why C# on the .NET Framework, and not Rust or a newer .NET, is explained in [ADR 0001](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/adr/0001-runtime.md).

## For the people who use the computer

* The reminders arrive: in version 1.0 the first notification of a user was never sent.
* A reminder comes to the front without taking the keyboard away from the app in use.
* The time on the screen is the time of the restart, also after the last postponement.
* A restart that was scheduled can be cancelled until it begins.
* After the restart, Windows opens the apps again that support it.
* If a countdown could not be seen, for example because the computer was asleep, it is shown again, normally for at least five minutes.
* If a restart, a postponement or a schedule is not possible, the window says why.
* If other software blocks the reminder program, Windows itself tells the user when the computer restarts.

## For administrators

* **One package** for x64 and ARM64, 1 MB.
* **An installer that works like a transaction**: checks first, replaces the files, waits until the service answers, and goes back when something fails or when it was interrupted. It returns codes that Intune understands and never replaces a newer version by accident ([Upgrade and uninstall](Upgrade-and-Uninstall)).
* **Settings > Apps** lists the product.
* **Better answers**: `status` says in words whether this computer will be restarted automatically and, if not, which setting prevents it. The service log says what holds a restart that is due, who asked Windows for it, how, and what Windows answered ([Diagnostics CLI](Diagnostics-CLI), [Logs](Logs)).
* **Remediations that ask the service itself** whether it works, and repair it when it does not answer ([Intune Remediations](Intune-Remediations)).
* **A policy counts only when it is complete**: a changed one is used after it has stayed the same for ten seconds, and it ends a running countdown when it gives more time ([Deadlines and final countdown](Deadlines-and-Final-Countdown#when-the-policy-changes-during-a-countdown)).
* **Files you can verify**: checksums and a build attestation for every release ([Download](Download)).

## Policies

* New: *Reopen Applications After Restart* (`ReopenAppsAfterRestart`), on by default.
* The ADMX has a namespace with a version (`Jornada365.Policies.RebootManager.V2`) and the category *Intune Reboot Manager 2*. You can import it in Intune next to the old one and move at your own pace.
* *Configure Restart Deadline* is now called *Configure Minimum Notice*, because that is what it always set (`MinimumNoticeHours`). The deadline itself is *Configure Maximum Uptime*.
* Help texts were compared with the code and corrected in both languages.

**You do not have to change anything**: version 2.0 reads every value of version 1.0. How to move to the new templates: [Intune ADMX import](Intune-ADMX-Import#from-version-10).

## Requirements that changed

* Windows 10 from version 1809 (also LTSC 2019), or Windows 11, on x64. ARM64 needs Windows 11.
* .NET Framework 4.7.2 or later, which these versions of Windows bring ([Requirements](Requirements)).

## How to upgrade

In Intune, add version 2.0.0 as a new Win32 app that supersedes version 1.0.0 with *Uninstall previous version* = **No**. The cycle, the used snoozes, the logs and the policy are kept; the snoozes start over only where automatic restarts of version 1.0 had failed. Step by step: [Upgrade and uninstall](Upgrade-and-Uninstall).
