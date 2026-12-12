# Building from Source

Português (Brasil): [Compilando o código](Compilando-o-Codigo)

The repository itself holds no binaries. Each [release](https://github.com/sesantanajr/Intune-RebootManager/releases/latest) attaches four files: the `.intunewin` for x64 (Intel/AMD) and for ARM64, `Intune-RebootManager-<version>-Intune-files.zip` (ADMX/ADML and Intune scripts) and `SHA256SUMS.txt`; this page is for building them yourself. This page describes the build prerequisites, the two build scripts, the layout of their output, how to create the `.intunewin` file and how the CI and release workflows are organized. Building and packaging never restart the build machine.

## Prerequisites

| Tool | Notes |
|---|---|
| Windows build machine | The publish and packaging scripts target Windows. |
| .NET SDK | Version from `global.json` (10.0.100, roll forward `latestFeature`). |
| Windows PowerShell 5.1 | The build scripts declare `#Requires -Version 5.1`. |
| Python 3.10+ | Standard library only; policy generator and static checks. |
| Pester 5.7.1, PSScriptAnalyzer | Only for the script tests. |
| Microsoft Win32 Content Prep Tool | `IntuneWinAppUtil.exe`, from Microsoft. Not included in the repository. |

## Step 1: build and publish

```powershell
# Tests and self-contained publish for x64 (default)
.\build\Build.ps1

# Both architectures, without running tests, with an explicit version
.\build\Build.ps1 -Runtime win-x64,win-arm64 -SkipTests -Version 1.0.0
```

| Parameter | Meaning |
|---|---|
| `-Runtime` | `win-x64` (default) and/or `win-arm64` |
| `-Configuration` | `Release` (default) or `Debug` |
| `-SkipTests` | Skip the xUnit unit tests |
| `-Version` | `x.y.z`; overrides `RmVersion` in `Directory.Build.props` (currently 1.0.0) |
| `-OutputRoot` | Output folder; default `out` in the repository |

Without `-SkipTests` the script first runs the unit tests of `tests/RebootManager.Core.Tests`, then publishes the service, the diagnostics tool and the agent self-contained into `out\<rid>\bin`. Exit code 0 means success, 1 failure.

## Step 2: assemble the Intune package

```powershell
.\build\Build-IntunePackage.ps1 -Runtime win-x64 -AssetsPath C:\branding
```

| Parameter | Meaning |
|---|---|
| `-Runtime` | `win-x64` (default) or `win-arm64` |
| `-Version` | `x.y.z`; defaults to `RmVersion` |
| `-AssetsPath` | Folder with logo, banner and icon files (`png`, `jpg`, `jpeg`, `ico`) copied into the package `Assets` folder |
| `-IntuneWinAppUtilPath` | Path to `IntuneWinAppUtil.exe`; when given, the `.intunewin` is created |
| `-OutputRoot` | Output folder; default `out` |

The script needs the binaries from step 1 and fails with a message if they are missing. It creates two folders:

**`out\package-<rid>\`** (the content that is installed and wrapped into the `.intunewin`):

| Item | Content |
|---|---|
| `Install.ps1`, `Uninstall.ps1`, `Repair.ps1` | Install scripts |
| `Scripts\` | `RebootManager.Common.psm1` and the tools (`Get-Status`, `Get-Configuration`, `Test-Configuration`, `Export-Diagnostics`, `Reset-State`) |
| `bin\` | Self-contained binaries |
| `Assets\` | Branding files, only when `-AssetsPath` is given |
| `manifest.json` | Product, version, runtime, build time, commit and the SHA-256 of every file |
| `SHA256SUMS.txt` | The same hashes in `sha256sum` format |

`Install.ps1` verifies every file against `manifest.json` and exits with code 1603 if anything differs ([Intune Win32 app](Intune-Win32-App)).

**`out\intune-<rid>\`** (files you upload or paste in the Intune admin center):

| Item | Use |
|---|---|
| `Detect.ps1` | Detection script, stamped with the package version, saved as UTF-8 with BOM |
| Remediations scripts | `Detect-RebootManagerHealth.ps1`, `Remediate-RebootManagerHealth.ps1`, `Detect-RebootCompliance.ps1`, `Remediate-RebootCompliance.ps1` ([Intune Remediations](Intune-Remediations)) |
| Compliance files | `Discovery-RebootCompliance.ps1` and `RebootCompliance.json` ([Intune Custom Compliance](Intune-Custom-Compliance)) |
| `.intunewin` | Only when `-IntuneWinAppUtilPath` was given |

## Step 3: create the `.intunewin`

Either pass `-IntuneWinAppUtilPath` to the script, or run the tool yourself with the command the script prints:

```powershell
IntuneWinAppUtil.exe -c "out\package-win-x64" -s Install.ps1 -o "out\intune-win-x64" -q
```

The repository never contains a placeholder `.intunewin`. Test the package on a lab device before you upload it ([Testing and simulation](Testing-and-Simulation)).

## Size and architectures

The self-contained publish is about 183 MB for win-x64 (measured on the 1.0.0 package; 78 MB as a zip) because it includes the .NET and WPF runtimes. This is a deliberate trade-off against requiring a runtime on endpoints. The ARM64 build is produced but not tested on ARM64 hardware ([Known limitations](Known-Limitations)).

## Regenerating policies and documentation

The ADMX, ADML, C# catalog, the policy reference and the example profiles are generated from `tools/policy_catalog.py`:

```bash
python3 tools/generate.py          # regenerate
python3 tools/generate.py --check  # fail if generated files are stale (used in CI)
python3 -m unittest discover -s tests/ADMX -v
python3 tools/check_links.py
```

Do not edit the generated files by hand. See [Policy reference](Policy-Reference) and the [contributing guide](https://github.com/sesantanajr/Intune-RebootManager/blob/main/CONTRIBUTING.md).

## Continuous integration and releases

| Workflow | Trigger | What it does |
|---|---|---|
| `ci.yml` | Push and pull request (documentation-only changes are ignored) | `static` job on Ubuntu: generator check, ADMX tests, link check. `build-test` job on Windows: build with warnings as errors, xUnit tests, `Build.ps1 -SkipTests`, `Build-IntunePackage.ps1`, Pester, PSScriptAnalyzer. `e2e` job on a Windows runner: install, policy, repair, upgrade and uninstall tests in audit and notification-only modes. `screenshots` job: renders 16 preview images (2 languages x 2 themes x 4 stages). |
| `release.yml` | Manual (`workflow_dispatch`), `release` environment | The entered version must equal `RmVersion`. Builds x64 and ARM64, creates both `.intunewin` files (the Microsoft Content Prep Tool is downloaded at run time and its signature checked), zips the ADMX/ADML and Intune scripts into one `Intune-files.zip`, writes `SHA256SUMS.txt` and creates a **draft** release for you to review. |

The CI workflow on every push never builds a `.intunewin`; only the manual `package.yml` and `release.yml` workflows do. See [Testing and simulation](Testing-and-Simulation).

## Running the unit tests only

```powershell
dotnet build RebootManager.slnx -c Release
dotnet test tests/RebootManager.Core.Tests -c Release
```
