# Group Policy Deployment

Português (Brasil): [Implantação via Group Policy](Implantacao-via-Group-Policy)

The same ADMX policies work with Active Directory Group Policy, including the Portuguese (Brazil) ADML, which Intune cannot import. This page covers copying the templates to the Central Store (or to one machine), finding the settings in the editor, and verifying that policy reaches the device. The software itself is installed separately, for example with Intune or another deployment tool ([Intune Win32 app](Intune-Win32-App) shows the exact install command).

## Files

The files are in the `ADMX` folder of `Intune-RebootManager-<version>-Intune-files.zip` in the [latest release](https://github.com/sesantanajr/Intune-RebootManager/releases/latest) (`ADMX\`, `ADMX\en-US\`, `ADMX\pt-BR\`), or in `policies\` in the repository.

| File | Destination |
|---|---|
| `policies\Intune-RebootManager.admx` | The `PolicyDefinitions` folder |
| `policies\en-US\Intune-RebootManager.adml` | `PolicyDefinitions\en-US` |
| `policies\pt-BR\Intune-RebootManager.adml` | `PolicyDefinitions\pt-BR` |

Copy **both** ADML folders so the editor works for administrators in either language. The ADMX is self-contained (no dependency on `Windows.admx` or other namespaces); it declares its own namespace (`Jornada365.Policies.RebootManager`, prefix `j365rm`).

## Central Store

1. On a domain controller or an administrative workstation with access to SYSVOL, open the Central Store of the domain: `\\<domain>\SYSVOL\<domain>\Policies\PolicyDefinitions`. Create it if it does not exist, as described in the Microsoft article on the Central Store for Group Policy administrative templates.
2. Copy `Intune-RebootManager.admx` to that folder.
3. Copy the `en-US` and `pt-BR` ADML files into the matching language subfolders.
4. Wait for SYSVOL replication to reach the domain controller used by the Group Policy Management Editor.
5. Open or reopen the editor.

## Local PolicyDefinitions (single machine or lab)

Copy the same files to `C:\Windows\PolicyDefinitions` and its language subfolders on the machine where you run `gpedit.msc`. For a standalone device this is also the way to set policy locally.

## Where the settings are

The policies are **computer** policies. In the editor open **Computer Configuration > Policies > Administrative Templates > Jornada 365 > Intune Reboot Manager**. The 13 categories below that node are listed on [Policy reference](Policy-Reference):

General Settings, Uptime Management, Restart Enforcement, Progressive Snooze, Notifications, Corporate Branding, Custom Messages, Scheduling, Exceptions, User Experience, Windows Update Integration, Logging and Diagnostics, Advanced Settings.

Each setting is Not configured (default behavior), Enabled (writes the registry values) or Disabled (an on/off setting writes 0; for example *Enable Audit Mode* = Disabled turns audit mode off).

## Create a GPO

1. Create a GPO linked to an OU that contains the target **computers**, for example a pilot OU.
2. Start with no settings (the product audits), or configure the Audit profile values ([Reference profiles](Reference-Profiles)).
3. Add enforcement settings last: `ManagementMode = Enforce`, `MandatoryRestart = 1`, `AuditMode = 0` ([Restart modes](Restart-Modes)).
4. Use security filtering or WMI filters only if you need them; the policy is read from `HKLM`, so it applies per computer.

The settings appear as registry values in `HKLM\SOFTWARE\Policies\Jornada365\RebootManager` ([Registry reference](Registry-Reference)).

## Verify on a client

```powershell
gpupdate /force
Get-ItemProperty 'HKLM:\SOFTWARE\Policies\Jornada365\RebootManager'
& 'C:\Program Files\Jornada365\RebootManager\RebootManager.Diagnostics.exe' validate-policy
& 'C:\Program Files\Jornada365\RebootManager\RebootManager.Diagnostics.exe' effective-policy
```

`Get-Configuration.ps1 -Effective` and `Test-Configuration.ps1` give the same information as scripts ([Scripts reference](Scripts-Reference)). The service picks up the change within seconds. Check `J365-RebootManager-Policy.log` for the load result ([Logs](Logs)).

## Mixed management

Group Policy and Intune ADMX policies both end up as values in the same registry key. Avoid configuring the same device from both, and where co-management applies decide which tool owns the key. Use `effective-policy` to see the values the service actually reads, and `validate-policy` to check them ([Diagnostics CLI](Diagnostics-CLI)).

## Notes

* Group Policy is not required for the product to work; without any policy it audits.
* The Portuguese ADML is only for the editor. The user interface language is chosen by the `Language` policy or the user's display language.
* There is no ADMX for user policy (all policies are Machine class).
* Policy changes never require a restart or a reinstall.
