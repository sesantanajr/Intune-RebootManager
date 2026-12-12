# Intune Win32 App

Português (Brasil): [Intune: app Win32](Intune-App-Win32)

The product is deployed as a Win32 app that runs `Install.ps1` as SYSTEM. This page gives the exact commands, the detection script, the return codes and the settings to use, then a deployment sequence that keeps devices in audit mode until you assign policy. Always test on a lab device first; the install never restarts the computer.

**Step by step with screenshots:** step 3 of the [Deployment guide](Intune-Deployment-Step-by-Step).

![Program settings of the Win32 app](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/23-win32-program.png)

## Before you start

1. Download `Intune-RebootManager-<version>-x64-Intel-AMD.intunewin` (or `ARM64` for Arm devices) and `Intune-RebootManager-<version>-Intune-files.zip` (detection script in `Win32-app\Detect.ps1`) from the [latest release](https://github.com/sesantanajr/Intune-RebootManager/releases/latest), or build the package ([Building from source](Building-from-Source)).
2. Only if you build it yourself: create the `.intunewin` from `out\package-win-x64` with `IntuneWinAppUtil.exe -c "out\package-win-x64" -s Install.ps1 -o "out\intune-win-x64" -q`.
3. Decide whether to ship branding files in the package (`-AssetsPath`) ([Branding](Branding)).

## Commands

| Field in Intune | Value |
|---|---|
| Install command | `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install.ps1` |
| Uninstall command | `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Uninstall.ps1` |
| Install behavior | System |
| Device restart behavior | The installer never restarts the device, so "No specific action" matches its behavior |
| Detection rule | Custom detection script: `Win32-app\Detect.ps1` from the Intune files zip (the same file for x64 and ARM64; `out\intune-<rid>\Detect.ps1` if you build it yourself), run as a 64-bit process |

`-ExecutionPolicy Bypass` applies to this one process only. The product never changes the machine or user execution policy. The scripts relaunch themselves in a 64-bit PowerShell if the Intune Management Extension starts them in a 32-bit one.

## Detection script

`Detect.ps1` is stamped with the package version when you build the package. It reports "detected" only when all of these are true:

* the `J365RebootManager` service exists;
* `RebootManager.Service.exe` and `RebootManager.UI.exe` exist under `C:\Program Files\Jornada365\RebootManager`;
* the value `Version` in `HKLM\SOFTWARE\Jornada365\RebootManager` is equal to or newer than the stamped version.

Detected means: exit code 0 **and** text on STDOUT (`Jornada 365 Reboot Manager 1.0.0 detected.`). Exit 0 with no output means not detected. The script writes nothing to STDERR. Set "Run script as 32-bit process on 64-bit clients" to **No**, so the 64-bit registry view and `Program Files` are used. The script is not signed.

Because detection compares versions with "equal or newer", a newer installed version satisfies an older package and the older package is not reinstalled.

## Return codes

The scripts return only these codes:

| Script | 0 | 1 | Other |
|---|---|---|---|
| `Install.ps1` | Installed or upgraded | Failed | 1603: package verification failed (a file does not match `manifest.json`) |
| `Uninstall.ps1` | Removed, or nothing to remove | Failed | |
| `Repair.ps1` | Repaired, or already healthy | Failed | 2: product not installed |

In the Intune app, only 0 means success for these scripts. Leave the default return-code list unless your tenant standard differs.

## What the installer does

`Install.ps1` (details in [Scripts reference](Scripts-Reference)):

1. Verifies every file against `manifest.json`; stops with 1603 on any difference.
2. Stops the service and any running agents.
3. Copies the files to a staging folder, then to `C:\Program Files\Jornada365\RebootManager`.
4. Creates `C:\ProgramData\Jornada365\RebootManager` with restricted ACLs and copies branding assets.
5. Registers the event source `Jornada365-RebootManager` and the `J365RebootManager` service (LocalSystem, delayed automatic start, restart on failure).
6. Writes the product key (`Version`, `InstallPath`, `InstalledUtc`).
7. Starts the service. The service creates the toast shortcut when it runs.

It never restarts the computer, never changes policy, Defender, UAC, the execution policy or Windows Update. On an upgrade, the cycle state (`state.json`) is kept, so snoozes and deadlines continue. See [Upgrade and uninstall](Upgrade-and-Uninstall).

Without policy the product runs in **audit mode**: it logs and publishes status but shows nothing to users and restarts nothing. The install log is `J365-RebootManager-Install.log` ([Logs](Logs)).

## Suggested sequence

1. Assign the Win32 app to a pilot group with **no** policy profile. Confirm detection, the service state and `Get-Status.ps1` output ([Status and reporting](Status-and-Reporting)).
2. Import the ADMX templates and assign the Audit profile ([Intune ADMX import](Intune-ADMX-Import)).
3. Move the pilot to NotificationOnly, then to Balanced with enforcement, following [Rollout strategy](Rollout-Strategy).
4. Add Remediations and Custom Compliance when you need health reports ([Intune Remediations](Intune-Remediations), [Intune Custom Compliance](Intune-Custom-Compliance)).

## Policy before or after the app

Without policy the product only audits, so it is safe to install the app before the configuration profile reaches the device. If both are assigned at the same time, Intune decides the order; the service applies the policy as soon as it arrives.

## Updating the app

Download the `.intunewin` of the new release (or build one with a higher version) and replace the app content. Because `Install.ps1` upgrades in place, no supersedence is needed. Replace the detection script with the `Win32-app\Detect.ps1` of the same release in the same change (it is stamped with the version), so devices with an older version are detected as not up to date.

## Troubleshooting installs

| Symptom | Check |
|---|---|
| Intune reports failure with code 1603 | The package was modified after build or is incomplete; download it again, check it against `SHA256SUMS.txt` and re-upload it. `J365-RebootManager-Install.log` records the verification error (missing file, checksum mismatch or invalid path). |
| Intune reports "not detected" after a successful install | Detection runs as 32-bit, or the stamped version is higher than the installed one. |
| Intune shows the app as **Not applicable** | The requirement does not match the device: the x64 package (requirement x64) on an Arm device, or a Windows version below the minimum. Use the ARM64 package for Arm devices. |
| The app never installs on a device | It was assigned to a user group whose user did not sign in, or the device is not in the group. Assign to **device** groups: the service runs per device. |
| Service does not start | `Get-Status.ps1`, the Application Event Log (source `Jornada365-RebootManager`) and the install log. Run `Repair.ps1` as SYSTEM. |

More in [Troubleshooting](Troubleshooting).
