# Building from Source

Português (Brasil): [Compilando o código](Compilando-o-Codigo)

You only need this page for your own signature, your own images in the package or your own changes. Everything else is in the [release](Download). Nothing here restarts or changes the computer that builds.

## You need

| | |
|---|---|
| Windows | Windows 10 version 1809 or later, or Windows 11, with Windows PowerShell 5.1 |
| .NET SDK 10 | The version in `global.json`. It only compiles; the programs run on the .NET Framework that is part of Windows |
| Python 3.10 or later | Only when you change policies or documentation |
| [Microsoft Win32 Content Prep Tool](https://github.com/microsoft/Microsoft-Win32-Content-Prep-Tool) | Only for the `.intunewin` file. It belongs to Microsoft and is not part of the repository |

## Two commands

```powershell
.\build\Build.ps1
.\build\Build-IntunePackage.ps1 -IntuneWinAppUtilPath C:\Tools\IntuneWinAppUtil.exe
```

The first one runs the unit tests and compiles. The second one creates the package. One build serves x64 and ARM64.

| Folder | Content |
|---|---|
| `out\bin` | The three programs and their libraries, 2 MB |
| `out\package` | The setup: `Install.ps1`, `Repair.ps1`, `Uninstall.ps1`, `bin`, `Scripts`, your `Assets`, and `manifest.json` with the SHA-256 of every file |
| `out\intune` | What you upload to Intune apart from the app: ADMX and ADML, detection script, custom compliance, Remediations |
| `out\release` | The same as in a release: `.intunewin`, both ZIP files and `SHA256SUMS.txt` |

Without `-IntuneWinAppUtilPath` everything except the `.intunewin` file is created.

## Your images in the package

```powershell
.\build\Build-IntunePackage.ps1 -AssetsPath C:\Brand -IntuneWinAppUtilPath C:\Tools\IntuneWinAppUtil.exe
```

The PNG, JPG and ICO files of that folder are installed in `C:\ProgramData\Jornada365\RebootManager\Assets`, where the branding policies can use them ([Branding](Branding)).

For images only, you do not have to compile: extract `Intune-RebootManager-2.0.0-Package.zip` of the [release](Download), put them in a folder named `Assets` next to `Install.ps1`, and create the `.intunewin` file from that folder with `IntuneWinAppUtil.exe -c <folder> -s Install.ps1 -o <output folder>`.

## Your signature

The release is not signed with a code signing certificate. If your organization allows only signed programs or scripts (execution policy *AllSigned*, App Control for Business, some attack surface reduction rules), sign the package with your own certificate:

```powershell
.\build\Build-IntunePackage.ps1 -SigningCertificateThumbprint <thumbprint> -IntuneWinAppUtilPath C:\Tools\IntuneWinAppUtil.exe
```

The certificate, with its private key, has to be in the certificate store of your user or of the computer. The script signs the programs, the modules and all scripts, also those for Intune, and calculates the checksums afterwards. `-TimestampServer` sets another time stamp server; an empty text signs without a time stamp, and such a signature is no longer valid when the certificate expires.

## All parameters

| Script | Parameter | Meaning |
|---|---|---|
| `Build.ps1` | `-SkipTests` | Compiles without the unit tests |
| both | `-Version x.y.z` | Another version than `RmVersion` in `Directory.Build.props` |
| both | `-OutputRoot` | Another folder than `out` |
| `Build-IntunePackage.ps1` | `-IntuneWinAppUtilPath`, `-AssetsPath`, `-SigningCertificateThumbprint`, `-TimestampServer` | See above |

Both return 0 for success and 1 for a failure.

## Change a policy

`tools/policy_catalog.py` is the only source of the policies. After a change, run:

```powershell
python tools/generate.py
```

It writes the ADMX and ADML files, the catalog in C#, the [policy reference](Policy-Reference), the traceability matrix and the examples. Do not edit those files by hand: the CI compares them.

## Publish a release

1. Set `RmVersion` in `Directory.Build.props`, add a section to `CHANGELOG.md` and describe the version in `.github/release-notes.md`, with one line for each paragraph. `python tools/check_links.py` names the download links that still have the old number.
2. Merge into `main` and wait until its CI is green.
3. Push a tag such as `v2.0.0` on that commit. GitHub does not let the workflow release a commit whose workflow files differ from those of `main`.
4. Publish the wiki with Git Bash: `tools/publish-wiki.sh` shows what would change, `tools/publish-wiki.sh --push` publishes it.

After step 3 GitHub checks that the three versions agree, builds the package once, runs [all tests](Testing-and-Simulation) with it and publishes exactly the files that were tested, with checksums and a proof of origin (attestation). If the workflow is started by hand, it creates a draft instead.

## The code

| Folder | Content |
|---|---|
| `src/RebootManager.Core` | The decisions: cycle, deadlines, postponements, policy, state, texts. No Windows API |
| `src/RebootManager.IPC` | The messages between service and agent |
| `src/RebootManager.Service` | The Windows service |
| `src/RebootManager.UI` | The agent with window, notification and tray icon (WPF) |
| `src/RebootManager.Diagnostics` | The command-line tool |
| `scripts` | Setup, support, detection, Remediations, custom compliance |
| `tests` | See [Testing and simulation](Testing-and-Simulation) |

The reasons for the runtime and for the kind of installer are recorded in [docs/adr](https://github.com/sesantanajr/Intune-RebootManager/tree/main/docs/adr). How to contribute: [CONTRIBUTING.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/CONTRIBUTING.md).
