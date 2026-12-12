# Validation

Status of version 1.0.0 (released 2026-12-12). Every **PASSED** line names the
environment and the evidence. Nothing here was validated on a physical or virtual Windows 10/11 client, and **no real restart was
ever executed**: that was a deliberate rule of the development process.

Statuses: **PASSED**, **FAILED**, **NOT TESTED**, **BLOCKED**, **PARTIALLY VALIDATED**.

Environments:

* **Linux dev**: Ubuntu, .NET SDK 10.0.404 (`EnableWindowsTargeting`), Python 3. Builds the Windows projects; runs only
  platform-independent code.
* **CI Windows**: GitHub-hosted `windows-2025` runner (Windows Server 2025, Windows PowerShell 5.1), run
  [49000456734](https://github.com/sesantanajr/Intune-RebootManager/actions/runs/49000456734) on commit `d735dbe`, plus the earlier
  runs listed under *Defects found*. A CI runner is a server SKU without an interactive user session.
* The branch history was later rewritten only to correct the commit author; every tree is identical. The CI runs keep the
  original hashes: `d735dbe` is now `ba70aaa`, and the run numbers below refer to the original commits.
* **CI Linux**: `ubuntu-24.04` runner, same run.

## Results

| Area | Check | Environment | Status | Evidence |
|---|---|---|---|---|
| Build | 6 projects, warnings as errors | Linux dev, CI Windows | PASSED | `dotnet build RebootManager.slnx -c Release`: 0 warnings, 0 errors |
| Core logic | xUnit: state machine, snooze, deadlines, calendar, exceptions, boot tracker, state store, policy validation, branding, templates, localization, simulator | Linux dev, CI Windows | PASSED | 127 passed, 0 failed |
| Policies | ADMX/ADML well-formed, en-US and pt-BR parity, IDs, value names, ranges, size under 1 MB, no `comboBox`, generator up to date | Linux dev, CI Linux | PASSED | `python3 -m unittest discover -s tests/ADMX` (15 OK), `python3 tools/generate.py --check` |
| Policies | Every registry value consumed by code (traceability) | Linux dev, CI Linux | PASSED | [docs/TRACEABILITY.md](docs/TRACEABILITY.md): 114 values, 0 without consumer |
| Policies | Import into a real Intune tenant | Intune admin center, 2026-12-12 | PASSED | ADMX + en-US ADML imported with status Available; a profile from *Imported Administrative templates* was created with the 8 Balanced settings, no assignment. Screenshots: `docs/images/intune/01` to `11`. Delivery to a device (CSP) was not tested |
| Policies | Group Policy Central Store with GPMC | - | NOT TESTED | |
| Scripts | Parse, ASCII only, comment help, no PowerShell 7 syntax, forbidden commands absent, functional checks of the common module | CI Windows | PASSED | Pester static and functional: 92 passed, 0 failed |
| Scripts | PSScriptAnalyzer | CI Windows | PASSED | 0 errors; remaining warnings: `PSUseSingularNouns` on internal helper names |
| Scripts | Run locally on the dev machine | Linux dev | BLOCKED | No PowerShell on the dev machine (installing it was not possible); covered by CI Windows instead |
| Package | `Build.ps1` + `Build-IntunePackage.ps1`: self-contained win-x64, manifest with SHA-256, stamped detection script, no `.intunewin` | CI Windows | PASSED | 318 files, 183 MB (78 MB zipped) |
| Package | `.intunewin` creation with the Microsoft tool | CI windows-2025 (workflow *Intune package*, run 49002300680) | PASSED | Tool downloaded at run time, Microsoft Authenticode signature checked; `Install.intunewin` 82 MB |
| Package | Upload of the release `.intunewin` to Intune as a Win32 app | Intune admin center, 2026-12-12 | PARTIALLY VALIDATED | `Intune-RebootManager-1.0.0-win-arm64.intunewin` (73.74 MiB; the same file is now published as `Intune-RebootManager-1.0.0-ARM64.intunewin`, SHA-256 unchanged) uploaded with the documented commands, ARM64 requirement and `Detect-win-arm64.ps1`; Intune finished processing the content, app created without assignment. Screenshots: `docs/images/intune/19` to `29`. The x64 package was not uploaded (same steps). Installation on a device through Intune: NOT TESTED |
| Install | Install as LocalSystem service, Win32 detection script, data folder ACL, status in audit mode | CI Windows | PASSED | E2E `tests/E2E/Install.E2E.Tests.ps1`: 14 passed, 0 failed |
| IPC | Status over the named pipe from an administrator process | CI Windows | PASSED | E2E |
| IPC | Agent in a user session (CreateProcessAsUser, interactive-user checks, snooze and restart requests) | - | NOT TESTED | CI runners have no interactive user session |
| Policy changes | NotificationOnly profile applied live, never an automatic restart mode; invalid policy reported, service keeps running | CI Windows | PASSED | E2E |
| Remediations | Health detection, compliance discovery output | CI Windows | PASSED | E2E (scripts run locally on the runner) |
| Compliance | Custom compliance discovery script and policy in Intune | Intune admin center, 2026-12-12 | PARTIALLY VALIDATED | Script uploaded and `RebootCompliance.json` accepted by the portal validation (3 rules listed); policy created without assignment. Evaluation on a device: NOT TESTED |
| Remediations | Deployment through Intune Remediations | Intune admin center, 2026-12-12 | BLOCKED | *Create* disabled in the documentation tenant: Windows license verification is not enabled (screenshot `12`). Not changed, because it is a tenant setting |
| Operations | Repair restarts a stopped service; anonymized diagnostics export; reinstall keeps the cycle; tampered package refused (1603); uninstall keeps policies | CI Windows | PASSED | E2E |
| User interface | Rendering of the reminder window: 4 stages x 2 languages x light/dark | CI Windows | PASSED | Preview mode with sample data, [docs/images/ui](docs/images/ui) |
| User interface | Toast delivery, notification area icon, focus and keyboard flow in a real session, multi-monitor, high-DPI hardware | - | NOT TESTED | Implemented; needs a Windows 10/11 VM with a signed-in user |
| Accessibility | Screen readers (Narrator, NVDA), high contrast in a real session | - | NOT TESTED | UI Automation names, keyboard access, high-contrast colors and live regions are implemented, not verified with assistive technology |
| Boot detection | Classification of 1074 / 6008 / Kernel-Boot 27, tick rollback, sleep and resume | Linux dev | PARTIALLY VALIDATED | Unit tests with simulated events; on the runner only the first observation ran. Real restarts, shutdowns with Fast Startup, sleep and hibernation: NOT TESTED |
| Restart | Automatic restart (Graceful, Mandatory, ForceAppsAfterCountdown), `InitiateShutdownW` flags, reboot-loop protection on a device | - | NOT TESTED | Decision logic covered by unit tests and the simulator; the call itself was never executed |
| Windows Update | Pending-restart detection on a device with pending updates | - | NOT TESTED | |
| Simulator | `simulate --profile Balanced --user AlwaysSnooze` timeline | Linux dev | PASSED | Warning at 120 h, 5 progressive snoozes, final countdown, simulated restart near 135.8 h |
| Platforms | Windows 10 22H2 and Windows 11 clients | - | NOT TESTED | Only Windows Server 2025 runners were used |
| Platforms | ARM64 | - | NOT TESTED | |
| Docs | Relative links in README, docs and wiki (98 files) | Linux dev, CI Linux | PASSED | `python3 tools/check_links.py`: 0 broken |
| Release | Code signing | - | BLOCKED | Needs the publishing organization's certificate (never stored in this repository) |
| Release | Draft release workflow | - | NOT TESTED | Manual, needs approval in the `release` environment; not run |

No check is currently **FAILED**.

## Defects found by the Windows runs and fixed

| Defect | Found by | Fix |
|---|---|---|
| The pipe server impersonated the client before reading, which Windows does not allow: every connection was dropped | E2E, run 48997031465 | `9e8e563` |
| LSA name lookup inside Identification-level impersonation threw outside the catch filter: empty response, nothing logged | E2E, run 48998331746 | `baf07f2` |
| `icacls /inheritance:r ... /T` left files with an empty DACL: after Repair or reinstall even SYSTEM could not read the state | E2E, run 48997031465 | `8f3ee83` |
| `$version` and the validated `-Version` parameter are the same variable in PowerShell | CI, run 48995998584 | `245ff8e` |
| Traceability matrix depended on local `bin`/`obj` folders | CI Linux, run 48995998584 | `245ff8e` |
| `Invoke-ScriptAnalyzer -Path` accepts one path | CI, run 48996358494 | `bccefa5` |

A review of the documentation against the code (`91a8a08`, `f3f668e`) also corrected the ADMX/ADML explanations (dialog
position, final countdown visibility, meeting and presentation detection, toast priority, banner, icon, duplicate notifications,
snooze persistence, supported-on text) and aligned two behaviors with the documented intent: the final countdown always opens
the window, and toasts disabled by policy fall back to the window.

## How to reproduce

```bash
dotnet build RebootManager.slnx -c Release
dotnet test tests/RebootManager.Core.Tests -c Release
python3 tools/generate.py --check
python3 -m unittest discover -s tests/ADMX -v
python3 tools/check_links.py
```

On Windows (Windows PowerShell 5.1, Pester 5.7.1): `.\build\Build.ps1`, `.\build\Build-IntunePackage.ps1` and
`Invoke-Pester tests/Pester`. The E2E suite installs a service: run it only on a disposable VM with `RM_E2E_ALLOWED=1`.

## Before production

1. Pilot on Windows 10 22H2 and Windows 11 VMs in audit mode, then NotificationOnly, with a real signed-in user.
2. On a disposable VM, enable an automatic restart profile and confirm the countdown, the restart and the boot confirmation.
3. Import the ADMX in a test tenant; deploy the Win32 app, Remediations and Custom Compliance to a pilot group.
4. Screen reader pass with Narrator and NVDA.
5. Sign the binaries and scripts with your organization's certificate.
