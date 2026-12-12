# Upgrade and Uninstall

Português (Brasil): [Atualização e desinstalação](Atualizacao-e-Desinstalacao)

Upgrades install the new package over the old one and keep the restart cycle. Uninstalling removes the service, the files and the cycle state but leaves your policy alone. This page explains how an upgrade behaves, what to check, exactly what uninstall removes and keeps, and how to repair or reset an installation. None of these operations restarts the computer.

## Upgrade

1. Build the new package ([Building from source](Building-from-Source)) with a higher version. Update the Win32 app content in Intune; the detection script is stamped with the new version, so devices with an older version are detected as not installed and receive the update ([Intune Win32 app](Intune-Win32-App)).
2. Intune runs `Install.ps1` as SYSTEM on each device.

What `Install.ps1` does on an existing installation:

* verifies the package against `manifest.json` (exit code 1603 when it does not match);
* stops the service and the running user agents;
* copies the new files through a staging folder to `C:\Program Files\Jornada365\RebootManager`;
* re-applies the data folder ACLs, keeps the data folders and the cycle state `State\state.json`;
* re-registers the service and event source if needed, updates the product key (`Version`, `InstallPath`, `InstalledUtc`) and starts the service.

After an upgrade the service logs event 1800 ("Application updated from <old> to <new>; the cycle continues"). Snooze counters, deadlines and the exception budget continue. The end-to-end tests check that an upgrade keeps the cycle ([Testing and simulation](Testing-and-Simulation)).

Policy values are not touched. The Intune ADMX template is separate: updating the product does not change or re-import it. If a new version adds policies, import the new ADMX first ([Intune ADMX import](Intune-ADMX-Import)). Re-uploading the same namespace can fail while it is in use ([Known limitations](Known-Limitations)).

## Uninstall

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Uninstall.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Uninstall.ps1 -RemoveAllData
```

Exit code 0 on success (also when the product is not installed), 1 on failure.

| Item | Default uninstall | With `-RemoveAllData` |
|---|---|---|
| Service `J365RebootManager` | Stopped and deleted (a service still in use is marked for deletion) | Same |
| Running user agents | Stopped | Same |
| `C:\Program Files\Jornada365\RebootManager` | Removed | Same |
| Start menu shortcut with the toast identity | Removed | Same |
| `HKLM\SOFTWARE\Jornada365\RebootManager` and `Status` | Removed | Same |
| `State` folder (cycle state) and `Cache` folder | Removed | Whole data folder removed |
| Logs, diagnostics ZIP files, `Assets` | **Kept** | Removed |
| Event source `Jornada365-RebootManager` | Kept | Removed |
| Policy key `HKLM\SOFTWARE\Policies\Jornada365\RebootManager` | **Kept** (it belongs to Intune or Group Policy) | Kept |
| `HKCU\Software\Classes\AppUserModelId\Jornada365.RebootManager` | Not removed | Not removed |
| Windows Update, Fast Startup, Defender, UAC settings | Never changed | Never changed |

The uninstall log is written to `J365-RebootManager-Install.log` ([Logs](Logs)). The script records that policy values remain and that you must remove the Intune or GPO assignment to clear them.

Consequences:

* Because `State` is removed, a later reinstall starts a new cycle with the first-installation grace period. Snooze counts do not survive an uninstall (they survive upgrades).
* Detection returns "not detected" after uninstall, even though the policy key remains.
* If you uninstall with the policy still assigned, no software reads it; the values remain until the assignment is removed.

## Repair

`Repair.ps1` recreates missing data folders and ACLs, re-registers the event source and the service (binary path, delayed automatic start, recovery actions) and starts the service, without reinstalling and keeping the cycle state. Exit code 0 repaired or healthy, 1 failure, 2 not installed. If the binaries are missing, redeploy the Win32 app instead. Run it from the installed `Scripts` folder:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "C:\Program Files\Jornada365\RebootManager\Scripts\Repair.ps1"
```

The health Remediation calls `Repair.ps1` when the service is missing ([Intune Remediations](Intune-Remediations)).

## Reset the cycle

`Reset-State.ps1` is a support tool: it stops the service, moves `state.json` and its backup to the `Diagnostics` folder (with a `.reset-<timestamp>` suffix) and starts the service. The service starts a new cycle at the current boot with the first-installation grace period and the minimum notice, so a reset can never cause an immediate restart. Use `-WhatIf` to preview and `-Force` to skip the confirmation ([Scripts reference](Scripts-Reference)).

## Removing the product completely

1. Remove the Intune profile (ADMX) or unlink the GPO, so policy values disappear.
2. Uninstall the Win32 app (or run `Uninstall.ps1 -RemoveAllData` for a clean lab device).
3. Remove the imported ADMX file in Intune if you no longer need it.
4. Remove Remediations and the compliance policy if you created them.

## Rollback

There is no rollback command, and the sources do not describe a downgrade procedure, so test one in a lab before you rely on it. The facts that matter: `Install.ps1` replaces the files and keeps the cycle state; the detection rule treats "equal or newer" as installed, so an older package needs its own detection script (stamped with the older version) to be installed through Intune; and a service refuses a `state.json` written with a newer schema version than it knows, which is handled like a damaged state (new cycle with the first-installation grace period, see [Security model](Security-Model)).

To stop automatic restarts without removing the product, set `AuditMode = 1` or `Enabled = 0` ([Rollout strategy](Rollout-Strategy)).
