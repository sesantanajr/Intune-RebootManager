# Validation

What was tested for version 2.0.0, how, and what was not. Statuses: **PASSED**, **PARTIALLY VALIDATED**, **NOT TESTED**, **BLOCKED**.

In short:

* Every change is installed, broken, repaired, upgraded from version 1.0.0 and removed on three versions of Windows, with reminders in the
  session of a real signed-in user.
* Real restarts were carried out on disposable machines: automatic, by a click, with unsaved work, by force, with two people signed in,
  without the reminder program, and with another shutdown scheduled.
* **Not done yet:** delivery through Intune to a device, an import of the new ADMX in a tenant, and a pilot on Windows 10 or 11 on x64.
  Do these with your pilot group ([before production](#before-production)).

## Environments

| Name | What it is |
|---|---|
| CI | Machines of GitHub Actions: Windows Server 2022 (build 20348), Windows Server 2025 (build 26100), Windows 11 for ARM64 (build 26200), Ubuntu 24.04. They have a signed-in user with a desktop. Every machine is new and is deleted afterwards |
| Restart proof | The same kinds of machines in temporary runs, with the installed product and automatic restarts turned on |
| Developer PC | Windows 11 Pro, x64, in Portuguese. Build, unit tests and the window with sample data. The product was not installed there, and nothing was restarted |
| Tenant | Intune admin center on 2026-12-12, with the files of version 1.0.0 |

## Results

| Area | Check | Environment | Status |
|---|---|---|---|
| Build | All projects, warnings are errors; one package for x64 and ARM64; the same files are tested and published | CI | PASSED |
| Rules | 533 unit tests: restart cycle, deadlines, postponements, calendar, exceptions, boot detection, state file, policy, images, pipe, service, reminder window | CI, developer PC | PASSED |
| Rules | 400 simulated computers with random policies, users and accidents live through 3 to 22 days each. Every step is compared with what the documentation promises | CI, developer PC; 50,000 computers on the developer PC before the release | PASSED |
| Policies | ADMX and ADML: structure, equal in both languages, value names and types of version 1.0 unchanged, limits of Intune, every value is used by the code | CI | PASSED |
| Policies | Import of the new ADMX in Intune, next to the old one | – | NOT TESTED. The ADMX of version 1.0.0, with the same structure, was imported and used in a profile ([pictures 01 to 11](docs/images/intune)) |
| Policies | Group Policy editor, in English and in Portuguese: no message, 13 categories, 102 policies ([run](https://github.com/sesantanajr/Intune-RebootManager/actions/runs/51712829425)) | Temporary run on all three systems | PASSED |
| Policies | All 102 policies enabled in the editor: the 115 values in the registry are the expected ones ([run](https://github.com/sesantanajr/Intune-RebootManager/actions/runs/51714189091)) | Temporary run: Windows Server 2025, Windows 11 for ARM64 | PASSED |
| Policies | Central Store of a domain | – | NOT TESTED |
| Installer | Installation as SYSTEM from a 32-bit process, as Intune does it; rights of the folders; detection in both kinds of PowerShell; list of installed apps | CI: all three systems | PASSED |
| Installer | Upgrade from the published version 1.0.0, also while its files are in use; return to version 1.0.0 when the upgrade fails | CI: all three systems | PASSED |
| Installer | Setup interrupted at three points, as by a power failure: the next setup or the health remediation puts the previous version back | CI: all three systems | PASSED |
| Installer | Refuses changed, incomplete and older packages before it touches anything; leaves nothing behind when a first installation fails | CI: all three systems | PASSED |
| Installer | Signed package where only signed scripts may run | CI: all three systems, with a test certificate | PASSED |
| Service | Runs as LocalSystem, is started again after it was killed, keeps the cycle; a service that hangs is found and restarted by the remediation | CI: all three systems | PASSED |
| Reminders | Notification and window in the session of the signed-in user after a simulated uptime of 130 hours | CI: all three systems | PASSED |
| Reminders | Notification, window and countdown on the screen, checked in pictures; two people signed in at the same time | Restart proof | PASSED |
| Restart | [Real restarts](#real-restarts) | Restart proof | PASSED up to the moment in which Windows goes down |
| Restart | Confirmation after the start (event 1601), another attempt after a restart that did not happen (event 1602) | Unit tests, with records of a real Windows 11 log | PARTIALLY VALIDATED. The machines of GitHub do not come back after a restart |
| Boot detection | Restart, shutdown, Fast Startup, hibernation, crash | Unit tests, with records of a real Windows 11 log | PARTIALLY VALIDATED. Not observed with the installed product |
| Scripts for Intune | Remediations and custom compliance in the 32-bit and the 64-bit PowerShell: healthy, stopped, disabled, hanging | CI: all three systems | PASSED |
| Scripts for Intune | Upload and assignment | Tenant | PARTIALLY VALIDATED with version 1.0.0: Win32 app created ([pictures 19 to 29](docs/images/intune)), custom compliance accepted ([13 to 18](docs/images/intune)). Remediations BLOCKED: the tenant had no confirmed license ([12](docs/images/intune/12-remediations-license-prereq.png)) |
| Intune | Delivery of the app and of the policy to a device | – | NOT TESTED |
| Support | Export of diagnostics without names, reset, status, configuration | CI: all three systems | PASSED |
| Accessibility | A screen reader finds the visible elements, and only these, with their names; keyboard; contrast of the colors | CI, developer PC | PARTIALLY VALIDATED. Not tried with Narrator or NVDA |
| Window | Several monitors, high resolution, touch | – | NOT TESTED by hand. The position on the screen is covered by unit tests |
| Windows Update | Computer with updates that wait for a restart | – | NOT TESTED |
| Platforms | Windows 11 for ARM64 | CI, restart proof | PASSED |
| Platforms | Windows 10 and Windows 11 on x64, with a real user | Developer PC: only unit tests and the window | NOT TESTED with the installed product. Windows Server 2025 has the same build as Windows 11 version 24H2 |
| Speed | Size, memory and start of the window compared with version 1.0.0 | Developer PC | PASSED: numbers in [ADR 0001](docs/adr/0001-runtime.md) |
| Release | Files built from the tag, checksums, attestation of origin | CI | See the [release](https://github.com/sesantanajr/Intune-RebootManager/releases/latest) |
| Release | Code signing | – | BLOCKED: needs a certificate of the publisher. You can [sign the package yourself](wiki/en-US/Building-from-Source.md#your-signature) |

Runs: [all runs of CI](https://github.com/sesantanajr/Intune-RebootManager/actions/workflows/ci.yml).

## Real restarts

Version 1.0.0 had never restarted a computer in a test, and that hid its worst defect. For version 2.0.0 this was made up for in temporary runs
on disposable machines: first the calls to Windows alone
([run](https://github.com/sesantanajr/Intune-RebootManager/actions/runs/51681925799)), then the installed product
([first](https://github.com/sesantanajr/Intune-RebootManager/actions/runs/51696566545),
[unsaved work](https://github.com/sesantanajr/Intune-RebootManager/actions/runs/51698015198),
[two people](https://github.com/sesantanajr/Intune-RebootManager/actions/runs/51702118357),
[without the reminder program](https://github.com/sesantanajr/Intune-RebootManager/actions/runs/51726573426),
[last, with all situations](https://github.com/sesantanajr/Intune-RebootManager/actions/runs/51760531692)). GitHub shows these runs as
cancelled or failed, because a machine that restarts never reports back. The proof is what each machine had sent before.

| Situation | Systems | What happened |
|---|---|---|
| The call of version 1.0.0, with a user signed in | Windows Server 2025, Windows 11 for ARM64 | Refused by Windows: error 1191. This is the defect of version 1.0.0 |
| Click on *Restart now* and on the answer to the question | Windows Server 2025, Windows 11 for ARM64 | Accepted by Windows, the machine went down |
| Deadline, app with unsaved work, `RestartBehavior` 0 and 1 | Windows Server 2025, Windows 11 for ARM64 | Accepted. The app was asked and could say no. Windows recorded a planned restart by the service on behalf of the user (event 1074) |
| Deadline, app with unsaved work, `RestartBehavior` 2 | Windows Server 2025, Windows 11 for ARM64 | Accepted. The app was told that the session ends |
| Deadline, two people signed in | Windows Server 2022, Windows Server 2025 | Both saw the notification and the countdown. The first call was refused with 1191, the second one was accepted |
| Deadline, the reminder program is missing | Windows Server 2025, Windows 11 for ARM64 | After one minute Windows itself showed the time of the restart (event 2101). Accepted at that time |
| Deadline, another program has scheduled a shutdown in a year, `RestartBehavior` 2 | Windows Server 2025, Windows 11 for ARM64 | Refused with 1190, not counted as an attempt, new countdown. After the 24 hours of waiting, which the test had moved forward, the restart took the place of that shutdown: accepted |

The log of a computer with two people signed in, with its name removed:

```text
[1201] Notification 2 (Critical) shown to <computer>\runneradmin via toast. (02:12:15.907)
[1201] Notification 2 (Critical) shown to <computer>\rm-second via toast. (02:12:15.941)
[1500] Deadline reached at 23.9 h of uptime (mode MandatoryRestart). (02:12:17.098)
[1501] Final countdown started (5 min). (02:12:17.099)
[1201] Notification 3 (FinalCountdown) shown to <computer>\runneradmin via dialog. (02:12:18.794)
[1201] Notification 3 (FinalCountdown) shown to <computer>\rm-second via dialog. (02:12:18.847)
[1600] Restart requested: Maximum uptime deadline. … force applications: False; install updates: False; attempt 1. (02:17:21.998)
[1600] Restart … sent to Windows. Calls: InitiateShutdown as signed-in user, reopen apps: error 1191;
       InitiateSystemShutdown as service: accepted. (02:17:22.051)
[1600] Restart … accepted by Windows. (02:17:22.114)
```

The tests in real sessions also found two more defects, both corrected and tried again: the first notification of a user was never sent, and
the reminder program was started again in sessions that Windows was closing.

## Reproduce the tests

```powershell
.\build\Build.ps1                                   # build and unit tests
.\build\Build-IntunePackage.ps1                     # package
.\tests\Invoke-ScriptTests.ps1 -Suite Scripts       # scripts, installer, package
.\tests\Invoke-ScriptTests.ps1 -Suite Analyzer      # PSScriptAnalyzer
python tools/generate.py --check                    # generated files
python -m unittest discover -s tests/ADMX -v        # ADMX, ADML, links, wiki
python tools/check_links.py

$env:RM_RANDOM_COMPUTERS = 50000                    # more simulated computers, about ten minutes
dotnet test tests/RebootManager.Core.Tests -c Release --filter RandomDaysTests
```

`-Suite E2E` installs, breaks and removes the real product. Use it only on a disposable computer. It refuses to run elsewhere unless
`RM_E2E_ALLOWED=1` is set.

## Before production

1. Import the ADMX, create a profile and deploy the app to a few devices of your own ([deployment guide](docs/en-US/DEPLOYMENT-GUIDE.md)).
2. Let one device go through the whole cycle, with a low `MaximumUptimeHours`, up to the restart and event 1601 after it.
3. Try your most important apps with unsaved work.
4. Then continue with the [rollout strategy](wiki/en-US/Rollout-Strategy.md): observe, remind, restart.
