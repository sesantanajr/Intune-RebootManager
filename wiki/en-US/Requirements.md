# Requirements

Português (Brasil): [Requisitos](Requisitos)

What the computers need, what Intune or Group Policy needs, and what you need if you build the package yourself. The installer checks the requirements of the computer and says what is missing.

## Computers

| Requirement | Detail |
|---|---|
| Windows on x64 | Windows 10 version 1809 (build 17763) or later, including LTSC 2019 and LTSC 2021, and Windows 11 |
| Windows on ARM64 | Windows 11. Windows 10 on ARM cannot run 64-bit .NET Framework programs |
| .NET Framework | 4.7.2 or later. It is part of the versions of Windows above: 4.7.2 in version 1809, 4.8 or 4.8.1 in the later ones |
| Disk | 50 MB free for the installation; the programs use 2 MB |
| PowerShell | Windows PowerShell 5.1, part of Windows. No PowerShell 7 and no modules |
| Account | The service runs as LocalSystem. The reminders run with the rights of the signed-in user, never elevated |
| Network | None. There is no telemetry; only branding images on a server need access to that server ([Privacy](Privacy)) |

Not supported: 32-bit Windows and Windows 10 before version 1809. Windows Server is not a target of the product. The automatic tests also run on Windows Server 2022 and 2025, but reminders on a server make sense only in special cases ([Known limitations](Known-Limitations)).

What was tested on which system is in [VALIDATION.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/VALIDATION.md).

## Management

| To use | You need |
|---|---|
| The Win32 app | Intune, and Windows Pro, Enterprise or Education ([Intune Win32 app](Intune-Win32-App)) |
| The policies in Intune | The import of ADMX files, a preview feature that accepts English texts only ([Intune ADMX import](Intune-ADMX-Import)) |
| The policies in Group Policy | Active Directory, and the ADMX and ADML files in the Central Store ([Group Policy deployment](Group-Policy-Deployment)) |
| Remediations (optional) | Windows Enterprise E3/E5, Education A3/A5 or Windows VDA. This is a requirement of Microsoft ([Intune Remediations](Intune-Remediations)) |
| Custom compliance (optional) | Nothing else ([Intune Custom Compliance](Intune-Custom-Compliance)) |
| Another deployment tool | It has to run `Install.ps1` as SYSTEM or administrator ([Scripts reference](Scripts-Reference)) |

## Rights

* Installation, removal, repair, reset and export of diagnostics need an administrator or SYSTEM.
* `status`, `Get-Status.ps1`, `Get-Configuration.ps1`, `Test-Configuration.ps1`, `simulate` and `preview` work for every user.
* `reevaluate` needs an administrator or SYSTEM ([Diagnostics CLI](Diagnostics-CLI)).

## Build it yourself

Only necessary for your own signature, your own images in the package or your own changes: Windows, the .NET SDK 10 and, for the policies, Python 3.10 or later ([Building from source](Building-from-Source)). The release is ready to use ([Download](Download)).

## Before you deploy

1. Read the [known limitations](Known-Limitations).
2. Plan the stages: observe, remind, restart ([Rollout strategy](Rollout-Strategy)).
3. Prepare names, colors and images, if you want your own ([Branding](Branding)).
