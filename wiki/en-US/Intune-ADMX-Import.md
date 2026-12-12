# Intune ADMX Import

Português (Brasil): [Intune: importação de ADMX](Intune-Importacao-ADMX)

Intune can import custom ADMX and ADML files and deliver their policies to devices as registry values. This page explains how to import the Reboot Manager templates, the limits of the Intune feature that affect this product, and how to re-upload after a change. The import is a preview feature in Microsoft Intune. The 1.0.0 files were imported into a real tenant on 2026-12-12 (status *Available*); the portal steps with screenshots are in the [Deployment guide with screenshots](Intune-Deployment-Step-by-Step).

## Files to upload

| File | Size | Notes |
|---|---|---|
| `policies/Intune-RebootManager.admx` | about 59 KB | Namespace `Jornada365.Policies.RebootManager`, prefix `j365rm`, 101 machine policies |
| `policies/en-US/Intune-RebootManager.adml` | about 115 KB | The only language file Intune accepts |

The ADML for Portuguese (Brazil), `policies/pt-BR/Intune-RebootManager.adml`, cannot be imported in Intune. It works with Group Policy ([Group Policy deployment](Group-Policy-Deployment)). In Intune the settings appear in English; the user interface of the product is still localized by the `Language` policy or by the user's display language.

Files are in the [repository](https://github.com/sesantanajr/Intune-RebootManager/tree/main/policies) and in the `ADMX` folder of `Intune-RebootManager-<version>-Intune-files.zip` attached to the [latest release](https://github.com/sesantanajr/Intune-RebootManager/releases/latest) (`ADMX\Intune-RebootManager.admx`, `ADMX\en-US\` and `ADMX\pt-BR\`).

## Steps

Step by step with screenshots: steps 1 and 2 of the [Deployment guide](Intune-Deployment-Step-by-Step).

![Imported ADMX with status Available](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/intune/03-admx-imported-available.png)

1. In the Intune admin center, go to **Devices > Configuration > Import ADMX**.
2. Upload `Intune-RebootManager.admx`, then its `Intune-RebootManager.adml` (en-US).
3. Wait until the import status shows success.
4. Create a configuration profile from the imported template. The ADMX groups the policies under the parent categories **Jornada 365 > Intune Reboot Manager**, in 13 categories.
5. Configure the settings you need, assign the profile to a device group and monitor it ([Rollout strategy](Rollout-Strategy)).

Menu names change over time; the Microsoft article [Import custom ADMX and ADML administrative templates](https://learn.microsoft.com/en-us/intune/device-configuration/settings-catalog/import-custom-admx-templates) is the authority.

## Limits that matter for this product

These come from the Microsoft documentation and are summarized in [REFERENCES.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/REFERENCES.md). Check the Microsoft page for the current values.

| Limit | Effect |
|---|---|
| At most 20 files, 1 MB each | The ADMX and ADML are well below 1 MB. |
| One ADML per ADMX | Upload only the en-US ADML. |
| en-US ADML only | No Portuguese strings in Intune. |
| No `comboBox` element | The templates do not use it (a repository test enforces this). |
| Preview feature | Behavior and menus can change. |
| Registry path | Policies must live under `SOFTWARE\Policies\<vendor>` (here `HKLM\SOFTWARE\Policies\Jornada365\RebootManager`). Microsoft blocks `System`, `Software\Microsoft` and `Software\Policies\Microsoft`. |

## Re-uploading after a change

Re-uploading the same namespace fails while the template is in use by a profile. Options:

1. Remove the assignment, delete the profile, delete the imported file, then import again.
2. Or use a new namespace version instead of re-uploading the old one (the limitations list names both options). This means editing the ADMX locally, so keep a record of the change.

Plan template changes for a quiet period and test them on a pilot tenant or group first.

## Validate before and after

* The repository validates the XML (size, namespace, categories, string references in both languages, ranges and the absence of `comboBox`) with `python3 -m unittest discover -s tests/ADMX -v`. This is **not** an Intune import confirmation ([Testing and simulation](Testing-and-Simulation)).
* On a pilot device, run `RebootManager.Diagnostics.exe effective-policy` and `validate-policy` to confirm that values arrived and are valid ([Diagnostics CLI](Diagnostics-CLI)).
* Check `HKLM\SOFTWARE\Policies\Jornada365\RebootManager` ([Registry reference](Registry-Reference)) and the policy log `J365-RebootManager-Policy.log` ([Logs](Logs)).

## What an assigned policy changes

* Settings you leave **Not configured** are absent from the registry, and the built-in default applies.
* Enabling a setting writes the registry values documented in [Policy reference](Policy-Reference). Disabling a setting is not the same as Not configured: for an on/off setting it writes 0 (for example *Enable Audit Mode* = Disabled writes `AuditMode` = 0 and turns audit mode off). Not configured writes nothing, so the product default applies.
* The service re-reads the policy within seconds; no restart or reinstall is needed.
* If a value is invalid (wrong type or out of range), the whole policy is invalid and no automatic restart happens ([Troubleshooting](Troubleshooting)).

## Which profile to start with

Use the [reference profiles](Reference-Profiles) as a guide. The JSON files in `examples/Policies` document the values; they are not Intune import files.

A first assignment normally configures nothing, which keeps the default audit mode, or the Audit profile explicitly. Add `ManagementMode`, `MandatoryRestart` and `AuditMode` last ([Restart modes](Restart-Modes)).

## Known limitations

See [Known limitations](Known-Limitations) items on the ADMX import (en-US only, preview, re-upload).
