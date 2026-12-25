# Diagnostics CLI

Português (Brasil): [CLI de diagnóstico](CLI-de-Diagnostico)

`RebootManager.Diagnostics.exe` is the command-line tool for reading the status, checking a policy, simulating a profile and previewing the reminder window. **It cannot restart the computer.** It is installed next to the service in `C:\Program Files\Jornada365\RebootManager`.

```powershell
$cli = 'C:\Program Files\Jornada365\RebootManager\RebootManager.Diagnostics.exe'
& $cli status
& $cli validate-policy
```

## Commands

| Command | Purpose |
|---|---|
| `status [--json]` | Live status from the service; when it does not answer, the last published status |
| `validate-policy [--file <policy.json>]` | Checks the registry policy or a JSON file and tells whether it restarts the computer automatically |
| `effective-policy` | Effective policy values after defaults and normalization, as JSON |
| `simulate [options]` | Runs the real engine on a virtual clock with a reference profile |
| `preview [options]` | Shows the reminder window with sample data |
| `reevaluate` | Asks the service to read the policy again and evaluate now (administrators) |
| `profiles` | Lists the reference profiles |
| `version` | Product version |
| `help` | Help text, also shown without a command |

| Exit code | Meaning |
|---|---|
| 0 | Success |
| 1 | Error, invalid policy, or a mistyped command, option or value |
| 2 | The service is not reachable (`status`, `reevaluate`) |

A mistyped option is an error and names the accepted values. It is never ignored, so a script cannot test something else than it asked for.

## status

```powershell
& $cli status
& $cli status --json
```

Asks the service over the named pipe. The text output has one line for each of these: service version, last evaluation, policy (valid or INVALID), compliance, state, mode, automatic restart, stage, cycle, uptime of the cycle, last valid boot, deadline, end of the countdown, end of the snooze, scheduled restart, snoozes used and left, pending Windows Update restart, and the reason why a restart is on hold (*Deferral*). Times are local.

The line **Automatic restart** answers the most frequent question. It says either `yes, after 168 h without a restart, or earlier after the last snooze; signed-in users see a countdown of 15 min` or `no`, followed by the settings that prevent it.

With `--json` the same data is printed as JSON, without the interface settings. If the service does not answer (stopped, not installed, connection refused), the tool prints the values of the status registry key as the last published status and ends with 2. The JSON output is then an object with `ServiceReachable = false`, `Error` and `LastPublished`. See [Status and reporting](Status-and-Reporting).

## validate-policy

```powershell
& $cli validate-policy
& $cli validate-policy --file .\examples\Policies\Strict.json
```

Reads the policy from `HKLM\SOFTWARE\Policies\Jornada365\RebootManager`, or from a JSON file of up to 256 KB such as the ones in `examples/Policies`, and prints:

* the source, the number of configured values, the effective mode and the policy hash;
* whether the policy restarts the computer automatically and, if not, which settings prevent it;
* every issue with its severity. Warnings do not make a policy invalid; errors do;
* the result: `Result: VALID`, or `Result: INVALID (no automatic restart while invalid; last-known-good is kept)`.

Wrong types, values outside their range and contradictions make a policy invalid, for example a warning threshold that is not below the maximum uptime. `Test-Configuration.ps1` wraps this command ([Scripts reference](Scripts-Reference)). See also [Troubleshooting](Troubleshooting).

## effective-policy

```powershell
& $cli effective-policy
```

Prints every setting after defaults and normalization, as JSON. The exit code is 1 when the policy is invalid. `Get-Configuration.ps1 -Effective` wraps this command.

## simulate

```powershell
& $cli simulate --profile Balanced --user AlwaysSnooze
& $cli simulate --profile Strict --user Ignore --days 10
& $cli simulate --profile Relaxed --uptime-hours 200 --json
```

Runs the same engine as the service on a virtual clock. **No restart happens; the restart in the output is simulated.**

| Option | Values | Default |
|---|---|---|
| `--profile` | Audit, Relaxed, Balanced, Strict, Critical, NotificationOnly, SharedDevices | `Balanced` |
| `--user` | `AlwaysSnooze`, `Ignore`, `RestartAtFirstReminder` | `AlwaysSnooze` |
| `--days` | 1 to 60 | 10 |
| `--uptime-hours` | 0 to 2000: uptime of the device when the simulation starts | 0 |
| `--json` | JSON with profile, user, days, mode and steps | Table |

The virtual clock starts on 2026-01-05 at 08:00 UTC, so results can be reproduced. The table shows the virtual time, uptime, state, stage and event. The simulation covers the decisions only: it does not involve the service, the agent, the registry or Windows, and does not replace a pilot. See [Testing and simulation](Testing-and-Simulation).

## preview

```powershell
& $cli preview --stage Warning
& $cli preview --stage FinalCountdown --lang pt-BR --theme Dark
& $cli preview --stage Critical --screenshot C:\Temp\critical.png
```

Shows the reminder window with sample data and waits until it is closed. The window has no connection to the service and says "Preview: sample data, no restart will happen".

| Option | Values | Default |
|---|---|---|
| `--stage` | `Normal`, `Warning`, `Critical`, `FinalCountdown`, `Scheduled` | `Warning` |
| `--lang` | `en-US`, `pt-BR` | Display language of the user |
| `--theme` | `Light`, `Dark` | Theme of Windows |
| `--screenshot` | PNG file: the window is drawn to the file at twice its size, without appearing on the screen, and the tool ends | None |

All pictures of the window in this wiki were made with this command (`tools/Save-Screenshots.ps1`: two languages, two themes, five states). They are on [Notifications](Notifications).

## reevaluate

```powershell
& $cli reevaluate
```

Asks the service to read the policy again and evaluate at once. The service accepts this only from an administrator or LocalSystem. The tool prints `Re-evaluation requested.` (0), `Refused: <reason>` (1) or `Service not reachable` (2). It does not start a restart; the engine still follows the policy. A policy that has just changed is used ten seconds later. `Remediate-RebootCompliance.ps1` uses this command ([Intune Remediations](Intune-Remediations)).

## Notes

* All commands except `reevaluate` only read.
* The tool talks to the service through the named pipe `\\.\pipe\Jornada365.RebootManager.v1`; the service checks who is calling ([Security model](Security-Model)).
* In scripts, use `--json` and the exit code instead of reading the text output.
