# Intune deployment step by step

Português (Brasil): [Implantação no Intune passo a passo](Implantacao-no-Intune-Passo-a-Passo)

This guide deploys Intune Reboot Manager with Microsoft Intune, using 29 screenshots taken in a real tenant on 12 December 2026.
The objects in the screenshots were created **without any assignment**, so they reached no device. The account, tenant name
and unrelated objects of that tenant are blurred or replaced.

What you will create:

| Order | Intune object | Where | Required |
|---|---|---|---|
| 1 | Imported ADMX (`Intune-RebootManager.admx` + en-US ADML) | Devices > Configuration > Import ADMX | Yes |
| 2 | Configuration profile from the imported template | Devices > Configuration > Policies | Yes |
| 3 | Win32 app (`Install.intunewin`) | Apps > Windows | Yes |
| 4 | Custom compliance script and compliance policy | Devices > Compliance | Optional |
| 5 | Remediations (health and uptime) | Devices > Scripts and remediations | Optional |

Start with a pilot group and with the profile in audit mode (see [Rollout strategy](Rollout-Strategy)).
The values below are the **Balanced** reference profile, which restarts the device automatically after 7 days.

## Before you start

1. Download the files of [release 1.0.0](https://github.com/sesantanajr/Intune-RebootManager/releases/tag/v1.0.0)
   (direct links below). The `.intunewin` was built in GitHub Actions with the Microsoft Win32 Content Prep Tool, downloaded
   from Microsoft during the build and checked for a valid Microsoft signature; the tool is not part of this repository.

   | File | Use |
   |---|---|
   | [Intune-RebootManager.admx](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/Intune-RebootManager.admx) | ADMX, step 1 |
   | [Intune-RebootManager.adml](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/Intune-RebootManager.adml) | ADML en-US, step 1 |
   | [Intune-RebootManager-1.0.0-win-x64.intunewin](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/Intune-RebootManager-1.0.0-win-x64.intunewin) | Win32 app, x64 devices, step 3 |
   | [Intune-RebootManager-1.0.0-win-arm64.intunewin](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/Intune-RebootManager-1.0.0-win-arm64.intunewin) | Win32 app, Arm64 devices, step 3 |
   | [Detect-win-x64.ps1](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/Detect-win-x64.ps1) | Detection script of the Win32 app, step 3 |
   | [Discovery-RebootCompliance.ps1](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/Discovery-RebootCompliance.ps1) | Custom compliance discovery script, step 4 |
   | [RebootCompliance.json](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/RebootCompliance.json) | Custom compliance rules, step 4 |
   | [Detect-RebootManagerHealth.ps1](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/Detect-RebootManagerHealth.ps1) | Remediation: agent health, detection, step 5 |
   | [Remediate-RebootManagerHealth.ps1](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/Remediate-RebootManagerHealth.ps1) | Remediation: agent health, remediation, step 5 |
   | [Detect-RebootCompliance.ps1](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/Detect-RebootCompliance.ps1) | Remediation: uptime, detection, step 5 |
   | [Remediate-RebootCompliance.ps1](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/Remediate-RebootCompliance.ps1) | Remediation: uptime, remediation, step 5 |
   | [SHA256SUMS.txt](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/SHA256SUMS.txt) | SHA-256 of every file |

2. You need the Intune Administrator role (or a custom role that can manage configuration, apps and compliance).
3. Remediations need Windows license verification to be enabled in the tenant (step 5).

## Step 1: import the ADMX

*Devices > Configuration > Import ADMX > Import.*

Upload `Intune-RebootManager.admx` and, as the ADML for the default language, `en-US/Intune-RebootManager.adml`. Intune
accepts only one ADML per import, in English. The pt-BR ADML is for Group Policy (Central Store).

![ADMX and ADML selected in the import wizard](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/01-admx-import-files.png)

Select **Next**, check the summary and select **Create**.

![Review + create of the ADMX import](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/02-admx-import-review.png)

The upload takes a few seconds. Select **Refresh** until the status is **Available**.

![Intune-RebootManager.admx with status Available](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/03-admx-imported-available.png)

If the import fails, see [Intune ADMX import](Intune-ADMX-Import) (namespace already in use, file size,
ADML language).

## Step 2: create the configuration profile

*Devices > Configuration > Policies > Create > New Policy.* Platform **Windows 10 and later**, profile type
**Templates**, template **Imported Administrative templates**.

![Create a profile: Windows 10 and later, Templates, Imported Administrative templates](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/04-profile-create-imported-templates.png)

**Basics**: give the profile a name and a description that say which reference profile it applies.

![Profile basics](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/05-profile-basics.png)

**Configuration settings**: open *Computer Configuration > Jornada 365 > Intune Reboot Manager*. The settings are grouped
in categories, the same as in the Group Policy editor.

![Categories of the imported template](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/06-profile-categories.png)

Use the filter box to find each setting, open it, choose **Enabled** (or **Disabled**) and the value, then select **OK**.
Balanced profile:

| Setting | State | Value | Registry value |
|---|---|---|---|
| Enable Audit Mode | **Disabled** | | `AuditMode` = 0 |
| Select Management Mode | Enabled | Enforce (restart at the deadline) | `ManagementMode` = 2 |
| Enable Mandatory Restart | Enabled | | `MandatoryRestart` = 1 |
| Configure Maximum Uptime | Enabled | 168 | `MaximumUptimeHours` |
| Configure Initial Warning Threshold | Enabled | 120 | `WarningThresholdHours` |
| Configure Snooze Sequence | Enabled | 480,240,120,60,30 | `SnoozeSequence` |
| Configure Maximum Snoozes | Enabled | 5 | `MaximumSnoozes` |
| Configure Final Countdown | Enabled | 15 | `FinalCountdownMinutes` |

Automatic restarts need all three: Audit Mode disabled, Management Mode = Enforce and Mandatory Restart enabled. With any
one of them missing the product only notifies. For a pilot, leave **Enable Audit Mode** enabled first.

![Select Management Mode set to Enforce](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/07-profile-management-mode-enforce.png)

![Configure Maximum Uptime set to 168 hours](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/08-profile-maximum-uptime.png)

Every setting shows its registry value, default, range, dependencies and operational impact in the help text. The full
list of 101 settings is in the [Policy reference](Policy-Reference); the other six reference profiles
are in [Reference profiles](Reference-Profiles).

**Scope tags**: keep *Default* unless your tenant uses scope tags.

**Assignments**: add your pilot device group. The screenshot shows the documentation profile with **no group**.

![Assignments step with no groups selected](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/09-profile-assignments-none.png)

**Review + create**: check that all settings are listed, then select **Create**.

![Review + create with the eight Balanced settings](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/10-profile-review.png)

![The new profile in the policy list](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/11-profile-created.png)

## Step 3: add the Win32 app

*Apps > Windows > Create*, app type **Windows app (Win32)**, then **Select**.

![Select app type: Windows app (Win32)](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/19-win32-app-type.png)

**App information**: select **Select app package file** and choose the `.intunewin` of the device architecture
(`Intune-RebootManager-1.0.0-win-x64.intunewin` or `-win-arm64`). Intune reads the setup file (`Install.ps1`) and the size.
The screenshots use the arm64 package.

![App package file: Intune-RebootManager-1.0.0-win-arm64.intunewin](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/20-win32-package-file.png)

Fill in the name, description, publisher (*Jornada 365* or your organization) and version. The information URL and the
logo are optional; the logo is `assets/branding/app-icon-256.png`.

![App information](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/21-win32-app-information.png)

![Developer and logo](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/22-win32-app-information-logo.png)

**Program**:

| Field | Value |
|---|---|
| Install command | `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install.ps1` |
| Uninstall command | `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Uninstall.ps1` |
| Installation time required | 60 minutes (default) |
| Install behavior | **System** |
| Device restart behavior | **No specific action** (the installer never restarts the device; the default is *App install may force a device restart*) |
| Return codes | Keep the default list. The scripts return 0 (success), 1 (failure) and 1603 (package verification failed) |

`-ExecutionPolicy Bypass` applies to that one process only; the product never changes the machine execution policy.

![Program: install and uninstall commands, System, No specific action](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/23-win32-program.png)

![Default return codes](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/24-win32-return-codes.png)

**Requirements**: *Check operating system architecture* = **Yes**, then tick the architecture of the package
(**x64** for the x64 package, **ARM64** for the arm64 package). Minimum operating system **Windows 10 1809**.

![Requirements: ARM64 and Windows 10 1809](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/25-win32-requirements.png)

**Detection rules**: *Rules format* = **Use a custom detection script**, script file `Detect-win-x64.ps1` (or
`Detect-win-arm64.ps1`) from the release. *Run script as 32-bit process on 64-bit clients* = **No**. *Enforce script
signature check* = **No** unless you sign the script. The script reports "detected" only when the service and binaries
exist and the installed version is 1.0.0 or newer.

![Detection rules: custom detection script](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/26-win32-detection-script.png)

**Dependencies** and **Supersedence**: none for 1.0.0.

**Assignments**: add the pilot device group under **Required**. The screenshot shows the documentation app with **no
assignment**.

![Assignments: no assignments](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/27-win32-assignments-none.png)

**Review + create**: check the summary and select **Create**. Intune uploads the package (about a minute for 75-80 MB);
keep the page open until the notification says the upload is complete.

![Review + create](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/28-win32-review.png)

![The app created: Assigned = No](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/29-win32-created.png)

More details (return codes, what the installer does, updates): [Intune Win32 app](Intune-Win32-App).

## Step 4 (optional): custom compliance

Custom compliance marks a device as not compliant when the agent is missing, the service is stopped or the uptime is over
the limit. It never restarts anything.

### 4a. Discovery script

*Devices > Compliance > Scripts > Add > Windows 10 and later.*

![Basics of the discovery script](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/13-compliance-script-basics.png)

**Settings**: upload `Discovery-RebootCompliance.ps1`.

![Discovery-RebootCompliance.ps1 loaded](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/14-compliance-script-upload.png)

Keep **Run this script using the logged on credentials = No**, **Enforce script signature check = No** (unless you sign
the script) and **Run script in 64 bit PowerShell Host = Yes**.

![Options of the discovery script](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/15-compliance-script-options.png)

Select **Next** and **Create**. The script can take a minute to appear in the list.

### 4b. Compliance policy

*Devices > Compliance > Policies > Create policy*, platform **Windows 10 and later**, profile type **Windows 10/11
compliance policy**. In **Compliance settings > Custom Compliance** choose **Require**, select the discovery script and
upload `RebootCompliance.json`. Intune validates the JSON and lists the three rules.

![Custom Compliance with the discovery script and RebootCompliance.json](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/16-compliance-policy-custom-json.png)

Rules in `RebootCompliance.json`:

| Setting | Operator | Value |
|---|---|---|
| RebootManagerInstalled | IsEquals | True |
| ServiceRunning | IsEquals | True |
| WithinMaximumUptime | IsEquals | True |

**Actions for noncompliance**: keep *Mark device noncompliant* and add a grace period if your Conditional Access policies
use compliance. **Assignments**: the pilot device group (none in the screenshot).

![Review + create of the compliance policy](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/17-compliance-policy-review.png)

![Compliance policy created, no devices because it has no assignment](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/18-compliance-policy-created.png)

More details: [Intune custom compliance](Intune-Custom-Compliance).

## Step 5 (optional): remediations

*Devices > Scripts and remediations > Remediations > Create.* Two script packages are provided:

| Package | Detection script | Remediation script | What the remediation does |
|---|---|---|---|
| Agent health | `Detect-RebootManagerHealth.ps1` | `Remediate-RebootManagerHealth.ps1` | Restores and starts the service (never reinstalls; reports when the Win32 app must be redeployed) |
| Uptime | `Detect-RebootCompliance.ps1` | `Remediate-RebootCompliance.ps1` | Asks the service to evaluate now, so the user gets the current reminder. It never restarts the device |

Run both as SYSTEM in 64-bit PowerShell. A daily schedule is enough.

Remediations need Windows license verification. If **Create** is disabled, enable *Tenant administration > Connectors and
tokens > Windows data* (or confirm your licenses) first. In the documentation tenant this setting is off, so the button
is disabled.

![Remediations: Create is disabled until Windows license verification is enabled](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/12-remediations-license-prereq.png)

More details: [Intune remediations](Intune-Remediations).

## Step 6: check a pilot device

On a device of the pilot group, after the next Intune sync:

```powershell
# Policy values received from Intune
Get-ItemProperty 'HKLM:\SOFTWARE\Policies\Jornada365\RebootManager'
# Service and effective state
Get-Service J365RebootManager
& 'C:\Program Files\Jornada365\RebootManager\RebootManager.Diagnostics.exe' status
```

Logs: `C:\ProgramData\Jornada365\RebootManager\Logs` (CMTrace format) and the event log *Application*, source
`Jornada365-RebootManager`. See [Troubleshooting](Troubleshooting).

## Removing the objects

Delete them in reverse order: assignments, compliance policy, discovery script, Win32 app, configuration profile, then
the imported ADMX (Intune refuses to delete an ADMX that a profile still uses).
