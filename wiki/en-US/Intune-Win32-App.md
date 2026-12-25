# Intune Win32 App

Português (Brasil): [Intune: app Win32](Intune-App-Win32)

Reboot Manager is deployed as a Win32 app that runs `Install.ps1` as SYSTEM. This page lists the settings of the app, how detection works and what the return codes mean. It never restarts the computer, and without a policy the product only observes: the app can be installed before the policies arrive.

**With pictures:** step 3 of the [deployment guide](Intune-Deployment-Step-by-Step).

## Files

| File | Use |
|---|---|
| **[Intune-RebootManager-2.0.0.intunewin](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0.intunewin)** | The app package, for x64 and ARM64 |
| `Win32-app\Detect.ps1` in [Intune-RebootManager-2.0.0-Intune-files.zip](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0-Intune-files.zip) | The detection script. Use the one of the same release: it contains the version |

To add your own images or signature, build the package yourself ([Building from source](Building-from-Source), [Branding](Branding)).

## Settings of the app

| Field in Intune | Value |
|---|---|
| App type | Windows app (Win32) |
| Installer type, Uninstaller type | Command line |
| Install command | `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install.ps1` |
| Uninstall command | `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Uninstall.ps1` |
| Allow available uninstall | Keep the default; it has no effect with a *Required* assignment. If you offer the app as *Available for enrolled devices*, *No* prevents users from removing it in the Company Portal |
| Install behavior | System |
| Device restart behavior | No specific action |
| Return codes | Keep the default list |
| Operating system architecture | x64 **and** ARM64 |
| Minimum operating system | Windows 10 1809 |
| Detection rules | Use a custom detection script: `Detect.ps1` |
| Run script as 32-bit process | No (the script works in both) |
| Enforce script signature check | No, unless you sign the script |
| Supersedence | Only when an older version is deployed: *Uninstall previous version* = **No** ([Upgrade and uninstall](Upgrade-and-Uninstall)) |
| Assignment | Required, for a group of **devices** |
| End user notifications | *Hide all toast notifications*, if Intune should not tell the users about the installation |

![Program settings of the Win32 app](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/23-win32-program.png)

`-ExecutionPolicy Bypass` applies to that one process only. The product never changes the execution policy of the computer.

## Return codes

| Code | Meaning | In Intune |
|---|---|---|
| 0 | Installed; the service runs and answers | Success |
| 1 | Failed. The previous version is back and runs | Failed |
| 1603 | The package is damaged | Failed |
| 1618 | Another setup of the product is running, or files or the service are in use | Retry |
| 1633 | Windows version, architecture, .NET Framework or disk space not supported | Failed |
| 1638 | A newer version is installed | Failed |

`Uninstall.ps1` returns 0, 1 or 1618. The reason of a failure is in `J365-RebootManager-Install.log`, next to the logs of Intune.

## Detection

`Detect.ps1` reports the app as installed when all of this is true:

* no setup is unfinished;
* the service `J365RebootManager` exists, points to the installed program and is not disabled;
* the service, the reminder window and the diagnostics tool are there and have at least the version of the script.

It then writes `Jornada 365 Reboot Manager 2.0.0 detected.` Otherwise it writes nothing, which Intune takes as *not detected*. A newer version also counts as installed. The script works in the 32-bit and the 64-bit PowerShell, and without a signature also where App Control or AppLocker restricts PowerShell. It does not ask whether the service is running: that is the task of the [health Remediation](Intune-Remediations).

## What happens on the device

1. The package and the computer are checked: checksums, Windows, .NET Framework, disk space.
2. The new files are prepared while an installed version keeps running.
3. The service stops, the files are replaced, and the service is registered with its recovery actions.
4. The installer waits until the new service answers. If it does not, the previous version is put back. If the setup is interrupted, the next one does that first.

Details and the way back: [Upgrade and uninstall](Upgrade-and-Uninstall). The product also appears in *Settings > Apps*.

## Check a device

```powershell
Get-Service J365RebootManager
& "$env:ProgramFiles\Jornada365\RebootManager\RebootManager.Diagnostics.exe" status
```

## Suggested order

1. Assign the app to a pilot group **without** a policy. It observes.
2. Import the ADMX and assign the first profile ([Intune ADMX import](Intune-ADMX-Import), [Reference profiles](Reference-Profiles)).
3. Go on in stages: observe, remind, restart ([Rollout strategy](Rollout-Strategy)).
4. Add [Remediations](Intune-Remediations) and [custom compliance](Intune-Custom-Compliance) if you need them.

If something does not work: [Troubleshooting](Troubleshooting#installation).
