# Intune Custom Compliance

Português (Brasil): [Intune: Conformidade personalizada](Intune-Conformidade-Personalizada)

With custom compliance, a compliance policy of Intune can check what a script reads on the device. The two files of this product report whether Reboot Manager is installed and running, and whether the computer has been restarted within the limit. They only report: marking a device as not compliant never restarts it.

**With pictures:** step 4 of the [deployment guide](Intune-Deployment-Step-by-Step).

## Files

Both are in the `Compliance` folder of [Intune-RebootManager-2.0.0-Intune-files.zip](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0-Intune-files.zip).

| File | Use |
|---|---|
| `Discovery-RebootCompliance.ps1` | The script. Read-only; writes one line of JSON |
| `RebootCompliance.json` | The rules that Intune compares with that line |

## What is checked

| Rule | The device is compliant when | Text for the user |
|---|---|---|
| `RebootManagerInstalled` | the service program is installed | *Reboot Manager is not installed.* |
| `ServiceRunning` | the service is running | *The Reboot Manager service is not running.* |
| `WithinMaximumUptime` | the device is not overdue | *Your computer needs a restart.* |

A device in the warning period is still compliant. The script also avoids false alarms:

* A computer that started less than 15 minutes ago is not reported as *service not running*, because Windows starts the service with a delay. A disabled service is reported.
* While the product is being installed or updated, it counts as installed and running.
* The time comes from the service itself. If it does not answer, the time is estimated from its last evaluation or from the last start of Windows.

## Set up

1. **Script:** *Devices > Compliance > Scripts > Add > Windows 10 and later*. Upload `Discovery-RebootCompliance.ps1`. *Run this script using the logged on credentials* = **No**, *Enforce script signature check* = No (unless you sign it), *Run script in 64 bit PowerShell Host* = Yes or No, both work.
2. **Policy:** *Devices > Compliance > Policies > Create policy*, platform *Windows 10 and later*. In *Compliance settings > Custom Compliance* choose **Require**, select the script and upload `RebootCompliance.json`.
3. **Actions for noncompliance:** allow some days of grace, above all if Conditional Access uses compliance. An overdue device would lose access at once otherwise.
4. **Assignment:** a pilot group of devices first.

Microsoft describes the feature in [Use custom compliance settings](https://learn.microsoft.com/intune/device-security/compliance/custom-settings).

## The output of the script

```json
{"RebootManagerInstalled":true,"ServiceRunning":true,"PolicyValid":true,"WithinMaximumUptime":true,"UptimeHours":42.3,"ComplianceState":"Compliant","ManagementMode":"NotifyOnly"}
```

| Field | Type | Meaning |
|---|---|---|
| `RebootManagerInstalled` | Boolean | `RebootManager.Service.exe` is installed |
| `ServiceRunning` | Boolean | The service is running, with the exceptions above |
| `PolicyValid` | Boolean | The policy has no wrong value. `false` when the service does not answer |
| `WithinMaximumUptime` | Boolean | `false` only when `ComplianceState` is `Overdue` |
| `UptimeHours` | Double | Hours since the last restart that counts |
| `ComplianceState` | String | `Compliant`, `WarningPeriod`, `Overdue`; `Error` when the script failed |
| `ManagementMode` | String | The effective mode, for example `AuditOnly`, `NotifyOnly` or `MandatoryRestart`; `Unknown` when the service does not answer |

You can add rules for the other fields, for example `PolicyValid`, to your copy of the JSON file. Intune requires the texts in `en_US`; other languages can be added in `RemediationStrings`.

To try the script on one device, as administrator:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Discovery-RebootCompliance.ps1
```

## Good to know

* A device without Reboot Manager is not compliant because of the first rule.
* A local administrator can change the service and the registry. The result is as trustworthy as the device ([Known limitations](Known-Limitations)).
* With the 1.0.0 files, script and rules were accepted by Intune and the policy was created. The evaluation of a real device by Intune was not tested yet ([VALIDATION.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/VALIDATION.md)).

See also: [Intune Remediations](Intune-Remediations), [Status and reporting](Status-and-Reporting).
