# Group Policy Deployment

Português (Brasil): [Implantação via Política de Grupo](Implantacao-via-Group-Policy)

The same 102 policies work with Active Directory, and there the texts are also available in Portuguese, which Intune does not accept. This page covers the templates, the first Group Policy object and what to know when Intune is in use as well. The product itself is installed separately.

## Files

They are in the `ADMX` folder of [Intune-RebootManager-2.0.0-Intune-files.zip](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0-Intune-files.zip) and in [`policies`](https://github.com/sesantanajr/Intune-RebootManager/tree/main/policies) of the repository.

| File | Copy to |
|---|---|
| `Intune-RebootManager.admx` | `PolicyDefinitions` |
| `en-US\Intune-RebootManager.adml` | `PolicyDefinitions\en-US` |
| `pt-BR\Intune-RebootManager.adml` | `PolicyDefinitions\pt-BR` |

`PolicyDefinitions` is the Central Store of your domain, `\\<domain>\SYSVOL\<domain>\Policies\PolicyDefinitions`. In PowerShell, from the extracted folder:

```powershell
$store = "\\$env:USERDNSDOMAIN\SYSVOL\$env:USERDNSDOMAIN\Policies\PolicyDefinitions"
Copy-Item .\ADMX\* $store -Recurse -Force
```

If your domain has no Central Store, do not create one only for this: [Microsoft describes](https://learn.microsoft.com/troubleshoot/windows-client/group-policy/create-and-manage-central-store) what else belongs into it. Use `C:\Windows\PolicyDefinitions` on the computer on which you edit the policies instead; the same folder serves `gpedit.msc` on a single test computer.

The templates need no other templates. They have their own namespace (`Jornada365.Policies.RebootManager.V2`) and prefix (`j365rm2`). The Local Group Policy Editor of Windows Server 2022, Windows Server 2025 and Windows 11 opens them in both languages without a message, and on the last two all 102 policies were enabled in the editor and wrote the right values. The Central Store of a domain was not tried ([VALIDATION.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/VALIDATION.md)).

## Create the Group Policy object

1. Create an object and link it to an organizational unit with the **computers** of the pilot group. All policies are computer policies.
2. Open **Computer Configuration > Policies > Administrative Templates > Jornada 365 > Intune Reboot Manager 2**. There are 13 categories; the text of each policy names the registry value, the default and what it depends on.
3. Begin with *Not configured* everywhere: the product then only observes. Which policies come next: [Rollout strategy](Rollout-Strategy) and [Reference profiles](Reference-Profiles).
4. Install the product with your tool for software, as SYSTEM: `powershell.exe -NoProfile -ExecutionPolicy Bypass -File Install.ps1` from the complete folder of the package ([Intune Win32 app](Intune-Win32-App) has the requirements and exit codes).

*Disabled* is not *Not configured*: for an on/off policy it writes 0. *Enable Audit Mode* = Disabled turns the audit mode off.

## Check a computer

```powershell
gpupdate /target:computer
```

```powershell
& 'C:\Program Files\Jornada365\RebootManager\RebootManager.Diagnostics.exe' effective-policy
```

Use `gpupdate` without `/boot`: that option may restart the computer. The service uses a changed policy as soon as it has stayed the same for ten seconds. `gpresult /r /scope computer` shows whether the object reached the computer; [Policy reference](Policy-Reference) and [Registry reference](Registry-Reference) list the values.

## Upgrade the templates from version 1.0

Copy the new files over the old ones: they have the same names. The settings in your Group Policy objects stay, because the registry values have not changed. In the editor they are now in the category *Intune Reboot Manager 2*, and *Configure Restart Deadline* is now called *Configure Minimum Notice*, because that is what it always set. You do not have to do this before you upgrade the product ([Upgrade and uninstall](Upgrade-and-Uninstall)).

## Group Policy and Intune together

Both write into the same key, `HKLM\SOFTWARE\Policies\Jornada365\RebootManager`, and the product cannot tell who wrote a value. Decide for one of them on each computer. A mixture was not tested.

## If something is missing

| You see | Reason |
|---|---|
| No *Jornada 365* in the editor | The ADMX file is not in the folder that the editor uses. With a Central Store it ignores the local folder |
| An error about a resource or string | The ADML file does not belong to the ADMX file, or it is in the wrong language folder |
| The values do not reach the computer | The object is linked to users instead of computers, or filtered |
| The mode stays *AuditOnly* | *Enable Audit Mode* must be **Disabled** (*Not configured* means audit), and *Select Management Mode* must not be *Audit only* |
| The mode is *NotifyOnly*, but you want automatic restarts | *Select Management Mode* must be *Enforce (restart at the deadline)* and *Enable Mandatory Restart* must be **Enabled**. `RebootManager.Diagnostics.exe status` says which one is missing |
