# Intune ADMX Import

Português (Brasil): [Intune: importação de ADMX](Intune-Importacao-ADMX)

Intune can import ADMX and ADML files and deliver their policies to devices as registry values. This page explains how to import the Reboot Manager templates, how to move from the templates of version 1.0, and which limits of Intune matter here. The import is a **preview** feature of Microsoft Intune. It delivers settings only: the product itself is a separate app ([Intune Win32 app](Intune-Win32-App)).

## Files

They are in the `ADMX` folder of [Intune-RebootManager-2.0.0-Intune-files.zip](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0-Intune-files.zip) and in [`policies`](https://github.com/sesantanajr/Intune-RebootManager/tree/main/policies) of the repository.

| File | Size | Notes |
|---|---|---|
| `Intune-RebootManager.admx` | 60 KB | 102 computer policies, namespace `Jornada365.Policies.RebootManager.V2`, prefix `j365rm2` |
| `en-US\Intune-RebootManager.adml` | 119 KB | The only language file that Intune accepts |
| `pt-BR\Intune-RebootManager.adml` | 126 KB | For Group Policy only ([Group Policy deployment](Group-Policy-Deployment)) |

In Intune the settings appear in English. The language of the reminders does not depend on this: it follows the `Language` policy or the display language of the user.

## Import

With pictures: steps 1 and 2 of the [deployment guide](Intune-Deployment-Step-by-Step).

1. In the Intune admin center, open **Devices > Configuration > Import ADMX > Import**.
2. Upload `Intune-RebootManager.admx` and, as the ADML for the default language, `en-US\Intune-RebootManager.adml`.
3. Refresh until the status is **Available**.
4. Create a profile: **Policies > Create > New policy**, platform *Windows 10 and later*, profile type *Templates*, template *Imported Administrative templates*.
5. The settings are in *Computer Configuration > Jornada 365 > Intune Reboot Manager 2*, in 13 categories. Configure only what you need: everything else keeps the default, and the defaults only observe.
6. Assign the profile to a group of **devices**, first to a pilot group ([Rollout strategy](Rollout-Strategy)).

![Imported ADMX with status Available](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/03-admx-imported-available.png)

*The picture was taken with the files of version 1.0.0. On 25 December 2026 the files of version 2.0.0 were imported in the same tenant, next to the old ones: both are available, and a profile was made from the new templates and assigned. The arrival of the values on a device was not tested yet ([VALIDATION.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/VALIDATION.md)): start with a pilot group.*

## Not configured, enabled, disabled

| State | Effect |
|---|---|
| Not configured | Nothing is written. The default of the product applies |
| Enabled | The value you choose is written |
| Disabled | For an on/off setting, **0 is written**. *Enable Audit Mode* = Disabled writes `AuditMode` = 0 and turns the audit mode **off** |

## Which values first

| Phase | Values |
|---|---|
| Observe (default) | None |
| Remind | `AuditMode` = 0, `ManagementMode` = 1 |
| Restart automatically | `AuditMode` = 0, `ManagementMode` = 2 and `MandatoryRestart` = 1, all three |

Complete sets of values: [Reference profiles](Reference-Profiles). The JSON and REG files in `examples` document them; they are not import files for Intune.

## From version 1.0

**You do not have to do anything.** Version 2.0 of the app reads every value of version 1.0, so imported templates and profiles of version 1.0 keep working. You need the new templates only for the new setting (*Reopen Applications After Restart*) or for the corrected help texts.

The new templates have their own namespace and their own category (*Intune Reboot Manager 2*), so both versions can be in Intune at the same time:

1. Import the new files. Do not delete the old ones yet.
2. Create a new profile from *Intune Reboot Manager 2* with the same values as the old one.
3. Assign the new profile and remove the assignment of the old one.
4. Check a few devices ([below](#check-a-device)). Then delete the old profile, and after it the old ADMX.

Both templates write the same registry values. While both profiles are assigned with different values, the result is a conflict in Intune; keep the values equal or the overlap short. If the values are missing for a moment, the product returns to its defaults and only observes.

## Limits of Intune

From the Microsoft article [Import custom ADMX and ADML administrative templates](https://learn.microsoft.com/intune/device-configuration/settings-catalog/import-custom-admx-templates), which is the authority for current values:

| Limit | Effect here |
|---|---|
| At most 20 ADMX files, 1 MB each | The files are far below |
| One ADML for each ADMX, en-US only | The Portuguese texts are for Group Policy |
| No `comboBox` | The templates do not use it; a test makes sure |
| The same namespace cannot be imported twice | A new version needs a new namespace, or the old profiles and ADMX have to be deleted first. From version 2.0 on, the namespace contains the version of the templates |
| Some registry paths are blocked | `HKLM\SOFTWARE\Policies\Jornada365\RebootManager` is not one of them |
| Permissions | The *Policy and Profile Manager* role, or a role with the same rights |

## Check a device

After the device has synchronized, in PowerShell:

```powershell
Get-ItemProperty 'HKLM:\SOFTWARE\Policies\Jornada365\RebootManager'
& "$env:ProgramFiles\Jornada365\RebootManager\RebootManager.Diagnostics.exe" validate-policy
& "$env:ProgramFiles\Jornada365\RebootManager\RebootManager.Diagnostics.exe" effective-policy
```

The service uses a changed policy as soon as it has stayed the same for ten seconds, without a restart of the service or of the computer (event 1102). An invalid value makes the whole policy invalid: the reminders go on with the last valid policy, and nothing restarts automatically (event 1101).

## Problems

| Symptom | Likely cause |
|---|---|
| The import refuses the ADML | It is the pt-BR file. Use `en-US` |
| The import fails: namespace in use | The same version was imported before. Delete the profiles that use it and then the ADMX, or keep it |
| The policy does not reach the device | The profile is not assigned, is assigned to users instead of devices, or the device has not synchronized |
| `Result: INVALID` | The tool names the value and the reason. See [Troubleshooting](Troubleshooting) |

See also: [Policy reference](Policy-Reference), [Registry reference](Registry-Reference), [Known limitations](Known-Limitations).
