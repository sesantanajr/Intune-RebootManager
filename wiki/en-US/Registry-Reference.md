# Registry Reference

Português (Brasil): [Referência do registro](Referencia-do-Registro)

Every registry key that the product reads or writes. All keys of `HKLM` are in the 64-bit view: read them from a 64-bit process.

| Key | Written by | Purpose |
|---|---|---|
| `HKLM\SOFTWARE\Policies\Jornada365\RebootManager` | Intune or Group Policy | The policy. The product only reads it |
| `HKLM\SOFTWARE\Jornada365\RebootManager` | Installer, service | The installed product |
| `HKLM\SOFTWARE\Jornada365\RebootManager\Status` | Service | The current state, for scripts and reports |
| `HKLM\SOFTWARE\Jornada365\RebootManager\KernelSession` | Service | Recognizes a real start of Windows |
| `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Jornada365.RebootManager` | Installer | The entry in *Settings > Apps* |
| `HKLM\SYSTEM\CurrentControlSet\Services\J365RebootManager` | Installer, through Windows | The service |
| `HKCU\Software\Classes\AppUserModelId\Jornada365.RebootManager` | Agent, for each user | Name and icon of the notifications |

## Policy

`HKLM\SOFTWARE\Policies\Jornada365\RebootManager`

* The [policy reference](Policy-Reference) lists the 115 values with type, default and range.
* A missing value means *not configured*: the default applies. An empty or missing key means that the product only observes.
* A changed policy is used as soon as it has stayed the same for ten seconds, so a half-written one never counts. If Windows does not report the change, the service finds it at the next evaluation (15 minutes by default).
* Numbers are expected as `REG_DWORD`. `REG_QWORD` and a whole number as text are accepted as well. Environment variables in texts are not expanded.
* A value of the wrong type or outside its range makes the policy invalid. The reminders go on with the last valid policy, and the product never restarts the computer by itself until the value is corrected. Unknown values are ignored with a warning in the log.

What applies on a computer: `RebootManager.Diagnostics.exe effective-policy` ([Diagnostics CLI](Diagnostics-CLI)).

## Product

`HKLM\SOFTWARE\Jornada365\RebootManager`

| Value | Type | Content |
|---|---|---|
| `Version` | REG_SZ | Installed version, for example `2.0.0`. Written last, when everything else is in place; the [detection script](Intune-Win32-App) reads it |
| `InstallPath` | REG_SZ | `C:\Program Files\Jornada365\RebootManager` |
| `InstalledUtc` | REG_SZ | Time of the installation or update (UTC, ISO 8601) |
| `ShortcutPath` | REG_SZ | Shortcut in the Start menu that Windows needs for the notifications |

The subkey `KernelSession` is volatile: Windows discards it when it really shuts down or restarts, and keeps it during sleep, hibernation and Fast Startup. That is how the service recognizes a new start without relying on the clock ([Boot detection and Fast Startup](Boot-Detection-and-Fast-Startup)).

## Status

`HKLM\SOFTWARE\Jornada365\RebootManager\Status`

The service writes these values at every evaluation. With `ComplianceReporting` = 0 it removes the key. The meaning of the values is on [Status and reporting](Status-and-Reporting).

| Value | Type | Content |
|---|---|---|
| `State` | REG_SZ | `Disabled`, `AuditOnly`, `Monitoring`, `Warning`, `Snoozed`, `DeferredByException`, `FinalWarning`, `RestartPending`, `RestartInitiated` or `PolicyError` |
| `Mode` | REG_SZ | `Disabled`, `AuditOnly`, `NotifyOnly`, `GracefulRestart`, `MandatoryRestart` or `ForceRestartAfterCountdown` |
| `Stage` | REG_SZ | `None`, `Normal`, `Warning`, `Critical` or `FinalCountdown` |
| `Compliance` | REG_SZ | `Compliant`, `WarningPeriod` or `Overdue` |
| `UptimeHours` | REG_SZ | Hours since the last restart that counts, for example `42.35` |
| `LastValidBootUtc` | REG_SZ | Time of that restart |
| `LastValidBootKind` | REG_SZ | How that start was classified, for example `ColdBootAfterRestart` |
| `DeadlineUtc` | REG_SZ | The deadline. The computer restarts at that moment only in the modes with automatic restarts |
| `SnoozesUsed` | REG_DWORD | Postponements used |
| `SnoozesRemaining` | REG_SZ | Postponements left, or `unlimited` |
| `PendingUpdateRestart` | REG_DWORD | 1 when Windows waits for a restart |
| `PolicyValid` | REG_DWORD | 1 when the policy is valid |
| `PolicyHash` | REG_SZ | Fingerprint of the policy, to compare computers |
| `CycleId` | REG_SZ | Identifier of the current cycle |
| `LastEvaluationUtc` | REG_SZ | Time of the last evaluation |
| `Version` | REG_SZ | Version of the running service |

Times are UTC in ISO 8601 format, and numbers in texts use a dot, on every language of Windows.

```powershell
Get-ItemProperty 'HKLM:\SOFTWARE\Jornada365\RebootManager\Status' |
    Select-Object State, Mode, Stage, Compliance, UptimeHours, DeadlineUtc, SnoozesRemaining, PolicyValid
```

The key shows the last evaluation. For the live answer of the service use `Get-Status.ps1` or `RebootManager.Diagnostics.exe status`.

## Apps list

`HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Jornada365.RebootManager`

The usual values: `DisplayName` (*Jornada 365 Reboot Manager*), `DisplayVersion`, `Publisher`, `DisplayIcon`, `InstallLocation`, `InstallDate`, `EstimatedSize`, `UninstallString`, `QuietUninstallString`, `URLInfoAbout`, `HelpLink`. Inventory tools, also the one of Intune, read them.

## Notifications of a user

`HKCU\Software\Classes\AppUserModelId\Jornada365.RebootManager`

| Value | Type | Content |
|---|---|---|
| `DisplayName` | REG_SZ | Name of the sender, from `ApplicationDisplayName` |
| `IconUri` | REG_SZ | Path of the icon, if one is configured |

## What the product only reads

| Location | Why |
|---|---|
| `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired` | Pending restart of Windows Update ([Windows Update integration](Windows-Update-Integration)) |
| `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending` | Pending restart of Windows components |
| `HKLM\SYSTEM\CurrentControlSet\Control\Session Manager`, `PendingFileRenameOperations` | Hint that files wait for a restart. Only written to the service log |
| `HKCU\…\CapabilityAccessManager\ConsentStore\microphone` | Microphone in use, a sign of a meeting ([Exceptions and deferrals](Exceptions-and-Deferrals)) |
| `HKCU\…\Themes\Personalize` | Light or dark theme of the user |

## After the removal

`Uninstall.ps1` removes the product key with its subkeys, the entry in the apps list, the service and the notification entries of the users who are signed in. It never touches the policy: Intune and Group Policy own it ([Upgrade and uninstall](Upgrade-and-Uninstall)).
