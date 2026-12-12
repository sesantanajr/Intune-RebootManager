# Registry Reference

Português (Brasil): [Referência do registro](Referencia-do-Registro)

The product reads one policy key and writes a product key, a status key and, per user, a toast registration key. This page lists each key, who writes it and every value the product itself writes. The policy values are documented in [Policy reference](Policy-Reference). All machine keys use the 64-bit registry view; read them from a 64-bit process.

## Overview

| Key | Written by | Purpose |
|---|---|---|
| `HKLM\SOFTWARE\Policies\Jornada365\RebootManager` | Intune, Group Policy (or you, in a lab) | Policy (101 policies, 114 values) |
| `HKLM\SOFTWARE\Jornada365\RebootManager` | `Install.ps1`, the service | Installed version, install path, shortcut path |
| `HKLM\SOFTWARE\Jornada365\RebootManager\Status` | The service | Published status for scripts, Remediations and Custom Compliance |
| `HKCU\Software\Classes\AppUserModelId\Jornada365.RebootManager` | The user agent, per user | Toast display name and icon |
| Windows service `J365RebootManager` | `Install.ps1` | Service registration (start type and recovery actions are managed with `sc.exe`) |
| Event source `Jornada365-RebootManager` in the Application log | `Install.ps1` (`New-EventLog`) | Event Log source |

## Policy key

`HKLM\SOFTWARE\Policies\Jornada365\RebootManager`

* Written by the ADMX policies; the service never writes to it.
* Value names, types, defaults and ranges: [Policy reference](Policy-Reference) and the [complete generated reference](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/en-US/POLICY-REFERENCE.md).
* Policies are Machine class only. There is no user policy.
* The service watches the key and applies changes within seconds.
* A value that is absent means "Not configured": the product default applies. A value with the wrong type or outside the range makes the whole policy invalid, and no automatic restart happens until it is fixed ([Troubleshooting](Troubleshooting)). Numbers stored as `REG_SZ` are accepted and normalized.
* Environment variables inside values are never expanded.
* Because the key is under `SOFTWARE\Policies\<vendor>`, it is an allowed path for Intune ADMX ingestion ([Intune ADMX import](Intune-ADMX-Import)).

Read the effective configuration with `RebootManager.Diagnostics.exe effective-policy` or `Get-Configuration.ps1 -Effective` ([Diagnostics CLI](Diagnostics-CLI)).

## Product key

`HKLM\SOFTWARE\Jornada365\RebootManager`

| Value | Type | Written by | Content |
|---|---|---|---|
| `Version` | REG_SZ | `Install.ps1` | Installed product version, for example `1.0.0`. Used by the detection script ([Intune Win32 app](Intune-Win32-App)). |
| `InstallPath` | REG_SZ | `Install.ps1` | `C:\Program Files\Jornada365\RebootManager` |
| `InstalledUtc` | REG_SZ | `Install.ps1` | Installation or upgrade time, ISO 8601 UTC |
| `ShortcutPath` | REG_SZ | The service | Path of the Start menu shortcut that carries the toast identity (in the common Programs folder, named after `ApplicationDisplayName`) |

`Uninstall.ps1` removes this key and its `Status` subkey ([Upgrade and uninstall](Upgrade-and-Uninstall)).

## Status key

`HKLM\SOFTWARE\Jornada365\RebootManager\Status`

The service rewrites these values at each evaluation when `ComplianceReporting = 1` (default) and removes the whole subkey when it is 0. Meaning and examples are on [Status and reporting](Status-and-Reporting).

| Value | Type | Content |
|---|---|---|
| `State` | REG_SZ | Engine state (for example `Monitoring`, `Warning`, `Snoozed`, `FinalWarning`) |
| `Mode` | REG_SZ | Effective mode (`Disabled`, `AuditOnly`, `NotifyOnly`, `GracefulRestart`, `MandatoryRestart`, `ForceRestartAfterCountdown`) |
| `Stage` | REG_SZ | `None`, `Normal`, `Warning`, `Critical` or `FinalCountdown` |
| `Compliance` | REG_SZ | `Compliant`, `WarningPeriod` or `Overdue` |
| `UptimeHours` | REG_SZ | Cycle uptime in hours, two decimals, invariant culture (dot as separator) |
| `LastValidBootUtc` | REG_SZ | Start of the cycle, ISO 8601 UTC (`o` format) |
| `LastValidBootKind` | REG_SZ | How the boot was classified ([Boot detection and Fast Startup](Boot-Detection-and-Fast-Startup)) |
| `DeadlineUtc` | REG_SZ | Deadline in ISO 8601 UTC, or an empty string when none applies |
| `SnoozesUsed` | REG_DWORD | Snoozes used in this cycle |
| `SnoozesRemaining` | REG_SZ | Number remaining, or `unlimited` |
| `PendingUpdateRestart` | REG_DWORD | 1 when Windows reports a pending restart, otherwise 0 |
| `PolicyValid` | REG_DWORD | 1 when the policy is valid, otherwise 0 |
| `PolicyHash` | REG_SZ | Hash of the policy as read |
| `CycleId` | REG_SZ | Identifier of the current cycle |
| `LastEvaluationUtc` | REG_SZ | Time of the last evaluation, ISO 8601 UTC |
| `Version` | REG_SZ | Product version reported by the service |

`UptimeHours` and `SnoozesRemaining` are strings; parse them in scripts.

## Toast registration (per user)

`HKCU\Software\Classes\AppUserModelId\Jornada365.RebootManager`

| Value | Type | Written by | Content |
|---|---|---|---|
| `DisplayName` | REG_SZ | The user agent | Name shown as the toast sender (from `ApplicationDisplayName`) |
| `IconUri` | REG_SZ | The user agent | Path of the image file used as the toast icon; removed when there is no valid image |

The registration is per user and is not removed by `Uninstall.ps1` ([Upgrade and uninstall](Upgrade-and-Uninstall)).

## Other registry locations the product reads

| Location | Purpose |
|---|---|
| `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired` | Pending restart detection ([Windows Update integration](Windows-Update-Integration)) |
| `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending` | Pending restart detection |
| `HKLM\SYSTEM\CurrentControlSet\Control\Session Manager` value `PendingFileRenameOperations` | Pending restart heuristic only |
| `HKCU\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone` | Meeting detection heuristic ([Exceptions and deferrals](Exceptions-and-Deferrals)) |

## Lab changes

For lab tests only, you can write the policy key directly. Production values must come from Intune or Group Policy.

```powershell
# Lab: read what the service sees
Get-ItemProperty 'HKLM:\SOFTWARE\Policies\Jornada365\RebootManager' -ErrorAction SilentlyContinue
Get-ItemProperty 'HKLM:\SOFTWARE\Jornada365\RebootManager\Status'
```

Policy changes made this way are overwritten the next time Intune or Group Policy applies. The `.reg` examples are described in [Reference profiles](Reference-Profiles).
