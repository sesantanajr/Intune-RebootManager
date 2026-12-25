# Upgrade and Uninstall

Português (Brasil): [Atualização e desinstalação](Atualizacao-e-Desinstalacao)

An upgrade replaces the installed version in place and keeps the restart cycle. If anything goes wrong, the previous version comes back. Uninstalling removes the programs and the cycle but leaves your policy alone. **None of these operations restarts the computer.**

## Upgrade with Intune

1. Create a new Win32 app with the files of the new release ([Intune Win32 app](Intune-Win32-App)).
2. On the **Supersedence** page, add the app of the old version and set *Uninstall previous version* to **No**. The new version replaces the old one in place; an uninstall in between would throw the cycle away.
3. Assign the new app to a pilot group first, then to the groups of the old app. A superseding app is not installed by itself: it needs its own assignment.

You can also replace the package file and the detection script in the existing app. Then you have no pilot phase.

Coming from version 1.0? Read [What is new in version 2.0](What-Is-New) first: automatic restarts that version 1.0 could not carry out now really happen.

## What the installer does

`Install.ps1` works like a transaction. The installed version keeps running until everything is ready.

| Step | What happens | If it fails |
|---|---|---|
| 1. Check | Administrator rights, no other setup running, SHA-256 of every file in the package, Windows version, architecture, .NET Framework, disk space, no newer version installed | Nothing was changed. Exit code 1603, 1618, 1633, 1638 or 1 |
| 2. Prepare | The new files are copied to a folder next to the installation and checked again | Nothing was changed |
| 3. Switch | The way back is written down, the service and the agents stop, the files are replaced and the service is registered | The previous version is put back and started |
| 4. Confirm | The new service must start and answer within 90 seconds. Then the new version and the entry in *Settings > Apps* are registered | The previous version is put back and started |
| 5. Clean up | The old files are removed, branding images from the package are copied | Only a warning; the next setup cleans up |

**When the setup is interrupted** in step 3 or 4, for example by a power failure, the note about the way back stays next to the installation (`C:\Program Files\Jornada365\RebootManager.undo`). The next setup first puts the previous version back and then starts again. The [health Remediation](Intune-Remediations) and `Repair.ps1` put it back too. Until then, Intune does not detect the app and installs it again.

`State\state.json`, the logs and the policy are not touched. The service logs event 1800 (*Application updated from … to …; the cycle continues*). Snoozes, deadlines and the exception budget continue, unless automatic restarts of the previous version had failed on the computer: then the reminders start over with all snoozes and the whole minimum notice, and a second event 1800 says so.

```powershell
# Only check the package and this computer; nothing is changed
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install.ps1 -WhatIf
```

## Go back to an older version

`Install.ps1` refuses to replace a newer version (exit code 1638). To go back on purpose, use the package of the older version with `-AllowDowngrade`. Packages of version 1.0 do not have this check. In Intune, also use the detection script of the older version, because detection accepts the same or a newer version. All releases stay on the [Releases](https://github.com/sesantanajr/Intune-RebootManager/releases) page.

To stop automatic restarts without changing the software, set `AuditMode = 1` or `Enabled = 0` in the policy ([Rollout strategy](Rollout-Strategy)).

## Uninstall

In Intune, use the uninstall command of the app. On a single computer use *Settings > Apps > Jornada 365 Reboot Manager*, or run the script:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Uninstall.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Uninstall.ps1 -RemoveAllData
```

Exit codes: 0 removed (or was not installed), 1 failed, 1602 the user declined the administrator rights (`-Elevate`), 1618 another setup is running or files are in use. A file that another program has open does not keep the rest: the product is removed, and the file goes when the script runs again.

| Item | Uninstall | With `-RemoveAllData` |
|---|---|---|
| Service, agents, programs, Start menu shortcut, entry in *Settings > Apps*, product key | Removed | Removed |
| Cycle (`State`) and image cache (`Cache`) | Removed | Removed |
| Notification identity in the registry of signed-in users | Removed | Removed |
| Logs, diagnostics, `Assets` | **Kept** | Removed |
| Event source `Jornada365-RebootManager` | Kept | Removed |
| Policy key `HKLM\SOFTWARE\Policies\Jornada365\RebootManager` | **Kept**: it belongs to Intune or Group Policy | Kept |
| Logs in the folder of the Intune Management Extension | Kept | Kept |

Users who are not signed in during the removal keep an unused registry entry with the name and icon of the notifications (`HKCU\Software\Classes\AppUserModelId\Jornada365.RebootManager`).

A later installation starts a new cycle with the first-installation grace period. If the policy is still assigned, it applies again at once.

## Repair

`Repair.ps1` puts the previous version back when the last setup was interrupted. Otherwise it compares the installed files with the list of the package, restores permissions, event source, service and recovery actions, and starts the service. A service that runs but does not answer is restarted. The cycle is kept.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "C:\Program Files\Jornada365\RebootManager\Scripts\Repair.ps1"
```

Exit codes: 0 the service runs and answers, 1 failed, 2 not installed or files are damaged (deploy the app again), 1618 another setup is running or files are in use. The health Remediation runs this script ([Intune Remediations](Intune-Remediations)).

## Reset the cycle

`Reset-State.ps1` is for support. It stops the service, moves the cycle to the `Diagnostics` folder and starts the service. The new cycle has the first-installation grace period and the minimum notice, so a reset never causes an immediate restart ([Scripts reference](Scripts-Reference)).

## Remove the product completely

1. Remove the assignment of the Intune profile, or unlink the GPO, so that the policy values disappear.
2. Uninstall the app, on lab devices with `-RemoveAllData`.
3. Delete the profile and then the imported ADMX in Intune, if you no longer need them.
4. Delete the Remediations and the compliance policy, if you created them.

The log of installation and removal is `J365-RebootManager-Install.log` ([Logs](Logs)). The end-to-end tests cover installation, upgrade from version 1.0, failed and interrupted upgrades, repair and removal on real Windows computers ([Testing and simulation](Testing-and-Simulation)).
