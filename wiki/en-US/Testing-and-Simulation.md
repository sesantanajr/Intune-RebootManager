# Testing and Simulation

Português (Brasil): [Testes e simulação](Testes-e-Simulacao)

How to try a configuration without a restart, how to test on a lab computer, and what the automatic tests of the project prove and do not prove.

## Try a configuration without any risk

```powershell
$cli = 'C:\Program Files\Jornada365\RebootManager\RebootManager.Diagnostics.exe'
& $cli simulate --profile Balanced --user AlwaysSnooze
& $cli preview --stage FinalCountdown --theme Dark
& $cli validate-policy --file .\my-policy.json
```

| Command | What it shows |
|---|---|
| `simulate` | What would happen over several days: reminders, postponements, countdown, restart. It runs the same decisions as the service on a virtual clock, with one of the [reference profiles](Reference-Profiles) and a user who always postpones, ignores or restarts at once |
| `preview` | The real reminder window with sample data, in every stage, language and theme |
| `validate-policy` | Whether values are valid and fit together |
| `effective-policy` | What applies on this computer, including defaults |

None of them can restart the computer, and none of them needs an administrator. All options: [Diagnostics CLI](Diagnostics-CLI).

## Test on a lab computer

Use a virtual machine with a snapshot, never a production computer.

1. **Install without a policy.** `status` shows `AuditOnly`: the product observes.
2. **Assign the policy the way you will do it later**, by Intune or Group Policy, and check it with `effective-policy`.
3. **Make the times short.** For example `MaximumUptimeHours` = 4, `WarningThresholdHours` = 1, `FirstInstallGraceHours` = 0, `MinimumNoticeHours` = 0 and `SnoozeSequence` = `30,15`, in the mode that only reminds. With the default notice the restart would come at least four hours after step 5.
4. **Look at the reminders:** notification, window, postponing, scheduling. *Restart now* really restarts the computer.
5. **Then enable restarts** with `AuditMode` = 0, `ManagementMode` = 2 and `MandatoryRestart` = 1, and wait for the countdown. Leave a document unsaved to see what your choice of [`RestartBehavior`](Restart-Modes) means.
6. **Try what goes wrong:** an invalid value, a stopped service, a presentation during the reminder, sleep and resume, a shutdown with Fast Startup, a second user.
7. **Update, repair and remove** the product ([Upgrade and uninstall](Upgrade-and-Uninstall)).

The events 1200, 1201, 1300, 1501, 1600 and 1601 tell the story ([Event IDs](Event-IDs)). The files in `examples/Registry` write a profile directly into the registry of a lab computer.

## The automatic tests

GitHub runs them for every change, and a release publishes exactly the package that passed them.

| Tests | What they prove |
|---|---|
| Unit tests (more than 500) | The decisions: deadlines, postponements, exceptions, retries, protection against restart loops, policy, state, recognition of restarts from real event logs, the messages between service and agent, the window |
| Random days | 400 computers with random policies live through 3 to 22 days on a virtual clock, with sleep, power failures, sign-ins, clicks, updates, new policies, wrong clocks and refusals of Windows. After every step the decision is compared with what this documentation promises, for example enough notice, a countdown that can be seen, and no restart before the time on the screen |
| ADMX and repository | Both languages have the same texts, names and ranges are right, the values of version 1.0 keep their meaning, every policy is used by the code, generated files and links are up to date |
| Scripts (Windows PowerShell 5.1) | Behavior in the 32-bit and the 64-bit PowerShell, no forbidden commands, a changed package is refused, PSScriptAnalyzer without findings |
| End to end | The real product on Windows Server 2022 and 2025 (x64) and Windows 11 (ARM64): installation as Intune does it, policy, Intune scripts, reminder in a user session, a killed and a hanging service, damaged files, update, return to the previous version after an error or an interruption, a signed package, upgrade from the real version 1.0.0, removal |
| Pictures | The window in both languages, both themes and five stages |

These tests never enable the automatic restart. Real restarts were tested separately on disposable machines ([VALIDATION.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/VALIDATION.md)).

**What they do not prove:** that your Intune tenant accepts the ADMX files, how your own settings for notifications and Focus behave, or how your programs react to a restart. That is what the lab computer and the pilot group are for ([Rollout strategy](Rollout-Strategy), [Known limitations](Known-Limitations)).

## Run the tests yourself

```powershell
.\build\Build.ps1                                # compiles and runs the unit tests
.\build\Build-IntunePackage.ps1
.\tests\Invoke-ScriptTests.ps1 -Suite Scripts
.\tests\Invoke-ScriptTests.ps1 -Suite Analyzer
python -m unittest discover -s tests/ADMX
```

The end-to-end tests (`-Suite E2E`) install the service and change the policy of the computer. They refuse to run outside GitHub unless `RM_E2E_ALLOWED` is set to 1. Do that only on a disposable virtual machine.
