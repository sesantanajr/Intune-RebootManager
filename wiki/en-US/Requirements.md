# Requirements

Português (Brasil): [Requisitos](Requisitos)

This page lists what the endpoints, the management tooling and the build machine need. The binaries are self-contained, so endpoints need no .NET runtime and no extra modules.

## Endpoints

| Requirement | Detail |
|---|---|
| Operating system | Windows 10 22H2 or Windows 11 (the supported target; automated tests run on Windows Server 2025 in CI, a Windows 10/11 client with a signed-in user is not tested yet, see [VALIDATION.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/VALIDATION.md)). |
| Architecture | x64. An ARM64 build is produced by the release workflow but has not been tested on ARM64 hardware. |
| Not tested | Windows Server and Windows 10 LTSC 2019 or older. The ADMX "supported on" text mentions Windows 10 version 1809 and Windows Server 2019, but the documented target is Windows 10 22H2 and Windows 11. |
| Runtime | None to install. The service, agent and diagnostics tool are published self-contained (.NET 10, WPF runtime included). |
| Disk | The self-contained publish is about 183 MB for win-x64 (measured on the 1.0.0 package; 78 MB as a zip). |
| PowerShell | Windows PowerShell 5.1 (built in). The product scripts are written for 5.1 and run as SYSTEM. No PowerShell 7 and no external modules. |
| Service account | `LocalSystem`. The agent runs with the signed-in user's own token and is never elevated. |
| Network | None needed at run time. There is no telemetry. Remote branding images (UNC or https) are off by default and, when enabled, limited to hosts you list. |

## Management

| Scenario | Requirement |
|---|---|
| Intune | A Win32 app for installation, ADMX import for policies, optional Remediations and Custom Compliance. |
| Group Policy | Active Directory with the ADMX and both ADML folders in the Central Store (or in the local `PolicyDefinitions` folder). See [Group Policy deployment](Group-Policy-Deployment). |
| Remediations licensing | Microsoft requires Windows Enterprise E3/E5, Education A3/A5 or Windows VDA licensing for Intune Remediations. See [Intune Remediations](Intune-Remediations). |
| Intune ADMX import | A preview feature. Only the en-US ADML is accepted, files must be under 1 MB, and re-uploading the same namespace fails while it is in use. See [Intune ADMX import](Intune-ADMX-Import). |

## Build machine

Only needed if you build the package yourself. See [Building from source](Building-from-Source).

| Tool | Version |
|---|---|
| Windows | A Windows build machine for the publish and packaging scripts. |
| .NET SDK | As pinned in `global.json` (10.0.100, `rollForward` set to `latestFeature`). |
| Windows PowerShell | 5.1 for `build\Build.ps1` and `build\Build-IntunePackage.ps1`. |
| Microsoft Win32 Content Prep Tool | `IntuneWinAppUtil.exe`, downloaded from Microsoft. It is not redistributed in this repository, and no placeholder `.intunewin` file is ever created. |
| Python | 3.10 or later, standard library only, for the policy generator and the static validation. |
| Pester and PSScriptAnalyzer | Pester 5.7.1 and PSScriptAnalyzer, only to run the script tests. |

## Permissions

* Installing, uninstalling, repairing, resetting state and exporting diagnostics need Administrator or SYSTEM rights. The Intune Win32 app runs them as SYSTEM.
* `Get-Status.ps1`, `Get-Configuration.ps1` and `Test-Configuration.ps1` are read-only. Of the diagnostics tool commands, only `reevaluate` is restricted: the service accepts it from an administrator or SYSTEM only. See [Diagnostics CLI](Diagnostics-CLI).
* Standard users can read the `Assets` and `Cache` folders under `C:\ProgramData\Jornada365\RebootManager`, but not State, Logs or Diagnostics. See [Security model](Security-Model).

## Before you deploy

1. Read [Known limitations](Known-Limitations), in particular the Intune ADMX import limits and the Fast Startup caveat.
2. Decide the starting profile. Start in audit mode: [Rollout strategy](Rollout-Strategy).
3. Prepare branding images if you use them: [Branding](Branding).
