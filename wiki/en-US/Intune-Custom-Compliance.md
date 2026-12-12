# Intune Custom Compliance

Português (Brasil): [Intune: Conformidade personalizada](Intune-Conformidade-Personalizada)

Intune custom compliance lets a compliance policy evaluate settings that a discovery script reads from the device. The product ships a discovery script and a rules file so you can report whether Reboot Manager is installed, running and within the maximum uptime. This page describes the files, the JSON output, the shipped rules, how to upload them and what is not evaluated. It only reports; it never restarts a device.

## Files

| File | Where |
|---|---|
| `Discovery-RebootCompliance.ps1` | The `Compliance` folder of `Intune-RebootManager-<version>-Intune-files.zip` in the [latest release](https://github.com/sesantanajr/Intune-RebootManager/releases/latest) (or `scripts/Compliance` in the repository) |
| `RebootCompliance.json` | Same locations |

Microsoft's article [Use custom compliance settings](https://learn.microsoft.com/en-us/intune/device-security/compliance/custom-settings) describes how to create the policy and upload both files.

## Discovery script

The script returns **one line** of compressed JSON (`ConvertTo-Json -Compress`) and is read-only. Intune runs custom compliance discovery scripts as SYSTEM in a 32-bit host by default, so the script reads the registry through the 64-bit view explicitly and uses `ProgramW6432` for the install path.

Example output:

```json
{"RebootManagerInstalled":true,"ServiceRunning":true,"PolicyValid":true,"WithinMaximumUptime":true,"UptimeHours":42.3,"ComplianceState":"Compliant","ManagementMode":"NotifyOnly"}
```

| Field | Type | Meaning |
|---|---|---|
| `RebootManagerInstalled` | Boolean | `RebootManager.Service.exe` exists under `Program Files\Jornada365\RebootManager` |
| `ServiceRunning` | Boolean | The service `J365RebootManager` exists and is running |
| `PolicyValid` | Boolean | Status value `PolicyValid` equals 1 (false when the status key is missing) |
| `WithinMaximumUptime` | Boolean | True unless `Compliance` in the status key is `Overdue`. Without status the script compares the operating system's last boot time with `MaximumUptimeHours` (168 when not configured). |
| `UptimeHours` | Number | Uptime in hours, one decimal. Cycle uptime from the status key, or the operating system uptime when there is no status. |
| `ComplianceState` | String | `Compliant`, `WarningPeriod` or `Overdue` from the status key; `NotEvaluated` when there is no status; `Error` when the script fails |
| `ManagementMode` | String | The status value `Mode` (the effective mode, for example `AuditOnly`, `NotifyOnly` or `MandatoryRestart`); `Unknown` when there is no status |

The field is named `ManagementMode`, but it carries the **effective mode** published as `Mode`, not the `ManagementMode` policy value ([Restart modes](Restart-Modes)).

## Rules file

`RebootCompliance.json` contains three rules. Each is a Boolean `IsEquals` rule with operand `true`:

| Setting | Non-compliance title (en_US) | Description (en_US) |
|---|---|---|
| `RebootManagerInstalled` | Reboot Manager is not installed. | Contact your IT support so the Reboot Manager app can be installed on this device. |
| `ServiceRunning` | The Reboot Manager service is not running. | Restart your computer. If the problem continues, contact your IT support. |
| `WithinMaximumUptime` | Your computer needs a restart. | Your computer has been running longer than your organization allows. Save your work and restart it. |

Every rule carries a `MoreInfoUrl` that points to this page, and a `RemediationStrings` entry in `en_US`, which Intune requires. Add other languages by adding entries to `RemediationStrings`.

The discovery script also returns `PolicyValid`, `UptimeHours`, `ComplianceState` and `ManagementMode`. **The shipped rules do not evaluate them.** Add rules for them in your own copy of the file if you need them, keeping the data type in line with the discovery output (Boolean, number or string).

## Set up

The portal steps with screenshots are step 4 of the [Deployment guide](Intune-Deployment-Step-by-Step).

1. In *Devices > Compliance > Scripts*, add `Discovery-RebootCompliance.ps1` for Windows 10 and later with **Run this script using the logged on credentials = No**, **Enforce script signature check = No** (unless you sign it) and **Run script in 64 bit PowerShell Host = Yes**.
2. Create a compliance policy for Windows 10 and later. In *Compliance settings > Custom Compliance* choose **Require**, select the discovery script and upload `RebootCompliance.json`.
3. Assign the policy to a pilot group.
4. Set the actions for noncompliance (notification, then later actions) according to your standards. Give the device time before an action that blocks access, because a device is "overdue" only after the deadline of the cycle ([Deadlines and final countdown](Deadlines-and-Final-Countdown)).

Test the script by hand before you upload it:

```powershell
& 'C:\Program Files\Jornada365\RebootManager\Scripts\Get-Status.ps1' -AsJson
# Discovery output as Intune will see it (run in an elevated 64-bit PowerShell):
.\Discovery-RebootCompliance.ps1
```

## Design notes

* `WithinMaximumUptime` is false only when the cycle is `Overdue`, that is, when uptime is past the maximum. A device in the warning period is still compliant.
* Without the status key (product not installed, or `ComplianceReporting = 0`), the fallback uses the operating system uptime. With Fast Startup that value may not reset on shutdown, so it can overestimate the uptime. Use the cycle status when you can ([Status and reporting](Status-and-Reporting)).
* A device where the product is not installed reports `RebootManagerInstalled = false` and is noncompliant on the first rule.
* Compliance data is only as trustworthy as the device: a local administrator can change the registry or the service ([Known limitations](Known-Limitations)).

## See also

* [Intune Remediations](Intune-Remediations): detection and repair scripts.
* [Registry reference](Registry-Reference): the Status key values read by the script.
