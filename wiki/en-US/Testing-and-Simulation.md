# Testing and Simulation

Português (Brasil): [Testes e simulação](Testes-e-Simulacao)

The repository has several layers of automated tests and two tools for trying a configuration without risk: the simulator and the preview. This page explains what each layer proves, what it does not prove, how to run it, and how to test a configuration safely on a lab device before you assign it. Passing tests are evidence about the code and the files; they are not a substitute for a pilot on real devices.

## What is tested, and what that proves

The status of every item (PASSED, NOT TESTED, BLOCKED, PARTIALLY VALIDATED) is in [VALIDATION.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/VALIDATION.md). Not tested yet: the notifications and the window in a real Windows 10/11 user session, a real automatic restart, installation through Intune on a device and ARM64 hardware.

| Layer | Where | What it covers | Limits |
|---|---|---|---|
| Unit tests (xUnit) | `tests/RebootManager.Core.Tests` | The engine and the Core library: state machine and scenarios (audit, notify-only, enforcement, invalid policy, Fast Startup, snooze arithmetic, deadlines, exceptions, retries, reboot-loop protection), policy loading and validation, state store, templates and localization | The Core library calls no Windows API, so Windows behavior (services, toasts, pipe, shutdown) is not exercised |
| Pester, static | `tests/Pester/Scripts.Static.Tests.ps1` | Scripts parse, are ASCII only, have comment-based help, use no PowerShell 7-only operators and none of the forbidden commands (for example `Restart-Computer`, `Set-ExecutionPolicy`, `Add-MpPreference`, `Invoke-Expression`, `DownloadString`, `AbortSystemShutdown`, `wuauserv`) | Source inspection only; not a Windows functional test |
| Pester, functional | `tests/Pester/Scripts.Functional.Tests.ps1` | Anonymization, CMTrace lines, manifest tampering and path traversal checks, behavior of the scripts on a machine without the product. No administrator and no install needed | Does not install the service |
| ADMX tests (Python) | `tests/ADMX/test_policies.py` | File sizes below 1 MB, namespace and prefix, machine class and vendor key, unique registry values, categories, string references in both languages, the same IDs in both ADML files, no `comboBox`, ranges, generated files up to date, every registry value consumed by code, valid JSON profiles, compliance rules, ASCII PowerShell, no secrets and no `.intunewin` committed | **XML validation is not an Intune import confirmation**: a given tenant can still reject a file ([Intune ADMX import](Intune-ADMX-Import)) |
| End-to-end (Pester) | `tests/E2E/Install.E2E.Tests.ps1`, in CI on a Windows runner | Install as a service, policy changes (including an invalid value), Intune scripts against the installed product, repair, diagnostics export (anonymized), upgrade keeps the cycle, a tampered package fails with 1603, uninstall keeps the policy key and detection becomes empty | Runs only audit and notification-only policies; **automatic restart is never enabled** and uptime is far below every threshold, so no restart can be requested |
| Screenshots | CI job `screenshots` | Renders 16 preview images (2 languages, 2 themes, 4 stages) with the real window and sample data | Documentation images only |

Static and XML tests are not Windows functional tests. The CI pipeline also builds with warnings as errors and runs PSScriptAnalyzer ([Building from source](Building-from-Source)).

## Run the checks yourself

On any machine with Python 3.10 or later:

```bash
python3 tools/generate.py --check
python3 -m unittest discover -s tests/ADMX -v
python3 tools/check_links.py
```

On a Windows build machine:

```powershell
dotnet test tests/RebootManager.Core.Tests -c Release
Import-Module Pester -RequiredVersion 5.7.1
Invoke-Pester -Path tests/Pester -Output Detailed
```

The end-to-end tests install a service. They refuse to run outside CI unless the environment variable `RM_E2E_ALLOWED=1` is set, and you should set it only on a **disposable lab VM**:

```powershell
$env:RM_E2E_ALLOWED = '1'
Invoke-Pester -Path tests/E2E -Output Detailed
```

## The simulator

`RebootManager.Diagnostics.exe simulate` runs the same engine as the service on a virtual clock and prints what would happen over a number of days. No restart is ever sent; a restart becomes a simulated new boot.

```powershell
$cli = 'C:\Program Files\Jornada365\RebootManager\RebootManager.Diagnostics.exe'
& $cli profiles
& $cli simulate --profile Balanced --user AlwaysSnooze --days 10
& $cli simulate --profile Strict --user Ignore
& $cli simulate --profile Critical --user RestartAtFirstReminder --uptime-hours 100 --json
```

Use it to answer:

* When is the first reminder, and when does the countdown start? (Balanced with `AlwaysSnooze`: about 135.5 hours of uptime, as in [How the restart cycle works](How-the-Restart-Cycle-Works).)
* What happens to a device that is already past the warning threshold (`--uptime-hours`)?
* How do two profiles differ for the same user behavior?

The simulator uses the reference profiles; to test your own values, validate them with `validate-policy` ([Diagnostics CLI](Diagnostics-CLI)). The unit test `Progressive_snoozes_follow_sequence_then_final_countdown_and_restart` checks the Balanced arithmetic.

## The preview

```powershell
& $cli preview --stage Warning
& $cli preview --stage FinalCountdown --theme Dark --lang en-US
```

Opens the real reminder window with sample data and no connection to the service; the buttons only print what would happen. Use it to review texts, branding, themes and languages ([Branding](Branding), [Message variables](Message-Variables), [Accessibility](Accessibility)). Screenshots for the stages are on [Notifications](Notifications).

## Test on a lab device

Use a virtual machine with a snapshot, joined to a test group.

1. **Install without policy.** Run `.\Install.ps1` from an elevated PowerShell or as SYSTEM, the way the Win32 app does (use `-NoStart` if you want to look first). Confirm `Get-Status.ps1` shows `AuditOnly`.
2. **Validate the configuration.** Write the policy through your real channel (Intune or GPO), then run `validate-policy` and `effective-policy`.
3. **Lower the thresholds for the test.** To see reminders quickly, use a lab-only policy with small values (for example a short maximum uptime and warning threshold within the allowed ranges, and a short snooze sequence) in NotificationOnly mode. Do not use the final countdown with enforcement on a machine you cannot afford to restart.
4. **Watch the logs.** Service and UI logs, and events 1200, 1201, 1300-1302 ([Logs](Logs), [Event IDs](Event-IDs)).
5. **Test enforcement only on the VM.** Set the three keys (`AuditMode = 0`, `ManagementMode = 2`, `MandatoryRestart = 1`) and let the cycle reach the deadline. Check events 1501, 1600, 1601.
6. **Test the unhappy paths**: an invalid value (the validator reports it and no automatic restart happens), a meeting or presentation exception, sleep and resume, a Fast Startup shutdown, a second user signing in.
7. **Test the lifecycle**: upgrade, repair, uninstall, reinstall ([Upgrade and uninstall](Upgrade-and-Uninstall)).

For lab policy you can write the registry directly (`.reg` examples in `examples/Registry` are UTF-16LE and for lab use only); production policy comes from Intune or Group Policy ([Reference profiles](Reference-Profiles), [Registry reference](Registry-Reference)).

## Before production

* Run the lab plan above on each hardware model and Windows build in scope, including a device with Fast Startup enabled.
* Pilot with audit, then notification-only, then enforcement ([Rollout strategy](Rollout-Strategy)).
* Keep in mind what the repository cannot prove: how your toast and focus settings behave, a real restart on a Windows 10/11 client, ARM64 hardware, and Windows Server ([Known limitations](Known-Limitations)).
