# Download

Português (Brasil): [Baixar](Baixar)

**Version 2.0.0** for Windows 10 (version 1809 or later) and Windows 11 on x64, and Windows 11 on ARM64. Nothing else has to be installed on the devices ([Requirements](Requirements)).

| File | Size | What it is |
|---|---|---|
| **[Intune-RebootManager-2.0.0.intunewin](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0.intunewin)** | 1 MB | The Win32 app for Intune. One file for x64 and ARM64 |
| **[Intune-RebootManager-2.0.0-Intune-files.zip](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0-Intune-files.zip)** | under 0.1 MB | Everything else for Intune: ADMX and ADML, detection script, remediations, custom compliance |
| [Intune-RebootManager-2.0.0-Package.zip](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0-Package.zip) | 1 MB | The same app as plain files |
| [SHA256SUMS.txt](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/SHA256SUMS.txt) | | Checksums of the three files |

[Release page](https://github.com/sesantanajr/Intune-RebootManager/releases/tag/v2.0.0) · [All versions](https://github.com/sesantanajr/Intune-RebootManager/releases) · [What is new](What-Is-New)

## Which files do I need?

| You want to | Download | Then read |
|---|---|---|
| Deploy with Intune | The `.intunewin` and `Intune-files.zip` | [Intune deployment step by step](Intune-Deployment-Step-by-Step) |
| Configure with Group Policy | `Intune-files.zip` (folder `ADMX`) | [Group Policy deployment](Group-Policy-Deployment) |
| Deploy with Configuration Manager or another tool | `Package.zip` | [Scripts reference](Scripts-Reference) |
| Try it on one computer | `Package.zip`, then `Install.ps1` as administrator | [Testing and simulation](Testing-and-Simulation) |
| Upgrade from version 1.0 | The `.intunewin` and `Intune-files.zip` | [What is new](What-Is-New), [Upgrade and uninstall](Upgrade-and-Uninstall) |
| Build and sign it yourself | The source code | [Building from source](Building-from-Source) |

## What is inside

```text
Intune-RebootManager-2.0.0-Intune-files.zip
  ADMX\            Intune-RebootManager.admx, en-US\ and pt-BR\ (ADML)
  Win32-app\       Detect.ps1, the detection script of the Win32 app
  Remediations\    Two pairs of scripts: health and time without a restart
  Compliance\      Script and rules for custom compliance
  README.txt       Where each file goes

Intune-RebootManager-2.0.0-Package.zip
  Install.ps1, Uninstall.ps1, Repair.ps1
  bin\             Service, reminder window, diagnostics tool
  Scripts\         Support tools
  manifest.json    SHA-256 of every file; Install.ps1 checks it
```

## Verify the download

```powershell
Get-FileHash .\Intune-RebootManager-2.0.0.intunewin -Algorithm SHA256   # compare with SHA256SUMS.txt
gh attestation verify .\Intune-RebootManager-2.0.0.intunewin --repo sesantanajr/Intune-RebootManager
```

The checksum proves that the file arrived undamaged. The attestation proves where it comes from: that the release workflow of this repository built it, and from which commit. It needs the [GitHub CLI](https://cli.github.com).

Windows marks files from the internet. If you want to start the scripts of `Package.zip` by hand, unblock the zip before you extract it:

```powershell
Unblock-File .\Intune-RebootManager-2.0.0-Package.zip
```

The programs and scripts are not code-signed. Organizations that only allow signed code can [build and sign](Building-from-Source) the package with their own certificate.

## Older versions

Version 1.0.0 stays on the [Releases](https://github.com/sesantanajr/Intune-RebootManager/releases/tag/v1.0.0) page for reference. Do not use it for new deployments: it cannot restart a computer while a user is signed in, unless apps are forced to close.
