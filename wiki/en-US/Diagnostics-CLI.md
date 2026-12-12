# Diagnostics CLI

Português (Brasil): [CLI de diagnóstico](CLI-de-Diagnostico)

`RebootManager.Diagnostics.exe` is the command-line tool for reading status, validating policy, simulating a profile and previewing the reminder window. It cannot restart the computer. This page lists every command with its options, exit codes and examples. It is installed next to the service in `C:\Program Files\Jornada365\RebootManager`.

## Usage

```powershell
$cli = 'C:\Program Files\Jornada365\RebootManager\RebootManager.Diagnostics.exe'
& $cli status
& $cli validate-policy
```

Running it without arguments, or with an unknown command, prints the help text and exits with 0.

| Command | Purpose |
|---|---|
| `status [--json]` | Cycle status from the service, falling back to the status registry key |
| `validate-policy [--file <policy.json>]` | Validate the registry policy or an example JSON file |
| `effective-policy` | Effective policy values after defaults and normalization, as JSON |
| `simulate --profile <name> [options]` | Run the real engine on a virtual clock |
| `preview --stage <stage> [options]` | Show the reminder window with sample data |
| `reevaluate` | Ask the service to re-read the policy and evaluate now (administrators) |
| `profiles` | List the reference profiles |
| `version` | Product version |

Exit codes: **0** success, **1** error or invalid policy, **2** service not reachable.

## status

```powershell
& $cli status
& $cli status --json
```

Asks the service over the named pipe. Output fields: State, Mode, Stage, Cycle, Uptime (cycle, `d.hh:mm`), Last valid boot, Deadline, Countdown ends, Snoozed until, Scheduled restart, Snoozes used and left (`unlimited` when no limit), Pending WU restart and Deferral (the reason a restart is on hold, or `-`). Times are local. With `--json` the same data is printed as JSON without the interface settings.

If the service is not reachable (stopped, not installed, pipe refused), the tool prints a message, lists the values of the status registry key as the last published status, and exits with 2. If there is no status key it prints `(none)` and also exits with 2.

## validate-policy

```powershell
& $cli validate-policy
& $cli validate-policy --file .\examples\Policies\Strict.json
```

Loads the policy from `HKLM\SOFTWARE\Policies\Jornada365\RebootManager` (or from a JSON file such as the ones in `examples/Policies`) and prints:

* the source, the number of configured values, the effective mode and the policy hash;
* every issue found, each with a severity (warnings do not make the policy invalid; errors do);
* the result: `Result: VALID`, or `Result: INVALID (no automatic restart while invalid; last-known-good is kept)`.

Exit code 0 when valid, 1 when invalid. Type and range errors, and semantic errors (for example a warning threshold that is not below the maximum uptime, a non-decreasing progressive sequence, or an invalid maintenance window) make the policy invalid. See [Troubleshooting](Troubleshooting).

## effective-policy

```powershell
& $cli effective-policy
```

Prints, as JSON, every setting after defaults and normalization, from the registry. Exit code 1 when the policy is invalid, so scripts can detect it. `Get-Configuration.ps1 -Effective` wraps this command ([Scripts reference](Scripts-Reference)).

## simulate

```powershell
& $cli simulate --profile Balanced --user AlwaysSnooze
& $cli simulate --profile Strict --user Ignore --days 10
& $cli simulate --profile Relaxed --uptime-hours 200 --json
```

Runs the same engine as the service on a virtual clock. **No restart happens; the restart in the output is simulated.**

| Option | Values | Default |
|---|---|---|
| `--profile` | Name from `profiles`: Audit, NotificationOnly, Relaxed, Balanced, Strict, Critical, SharedDevices | `Balanced` |
| `--user` | `AlwaysSnooze`, `Ignore`, `RestartAtFirstReminder` | `AlwaysSnooze` |
| `--days` | 1 to 60 | 10 |
| `--uptime-hours` | 0 to 2000; uptime of the device when the simulation starts | 0 |
| `--json` | Output JSON (profile, user, days, mode, steps) | Table |

The virtual clock starts at 2026-01-05 08:00 UTC, so results are reproducible and depend on the maintenance calendar only through the profile. The table has the columns Virtual time (UTC), Uptime, State, Stage and Event. An unknown profile prints the list of valid names and exits with 1. See [Testing and simulation](Testing-and-Simulation).

The simulation models three user behaviors: the user postpones at every reminder (`AlwaysSnooze`), never interacts (`Ignore`), or restarts at the first reminder (`RestartAtFirstReminder`). A restart request becomes a simulated new kernel session; the machine is never restarted.

## preview

```powershell
& $cli preview --stage Warning
& $cli preview --stage FinalCountdown --lang pt-BR --theme Dark
& $cli preview --stage Critical --screenshot C:\Temp\critical.png
```

Starts `RebootManager.UI.exe --preview <stage>` (it must be next to the diagnostics tool) and waits for it to exit. The window shows sample data, has no connection to the service and is labeled as a preview ("Preview: sample data, no restart will happen"); its buttons only print what would happen.

| Option | Values | Default |
|---|---|---|
| `--stage` | `Normal`, `Warning`, `Critical`, `FinalCountdown` | `Warning` |
| `--lang` | `en-US`, `pt-BR` | Resolved like the `Language` policy set to Auto (the user's display language) |
| `--theme` | `Light`, `Dark` | The theme mode of the sample settings |
| `--screenshot` | PNG file path; the window is rendered to the file (at 2x scale) and the process exits | none (the window stays open until you close it) |

The sample data uses uptimes of 121, 150, 166 and 168 hours, 0, 2, 4 and 5 snoozes used, and a countdown of 12:30 for the stages in this order. CI renders 16 screenshots (2 languages, 2 themes, 4 stages) with this command; they appear on [Notifications](Notifications).

## reevaluate

```powershell
& $cli reevaluate
```

Asks the service to re-read the policy and evaluate immediately. The service accepts it only from an administrator or LocalSystem, and it applies the normal rate limit. It prints `Re-evaluation requested.` (exit 0) or `Refused: <message>` (exit 1). `Remediate-RebootCompliance.ps1` uses this command ([Intune Remediations](Intune-Remediations)). It does not start a restart; the engine still follows the policy.

## profiles

```powershell
& $cli profiles
```

Lists each reference profile with its effective mode, warning threshold, maximum uptime and maximum snoozes. See [Reference profiles](Reference-Profiles).

## version

Prints the product version.

## Notes

* `status`, `validate-policy`, `effective-policy`, `profiles`, `simulate` and `version` are read-only.
* The tool talks to the service through the named pipe `\\.\pipe\Jornada365.RebootManager.v1`; the service checks the caller's identity ([Security model](Security-Model)).
* In scripts, use `--json` and exit codes rather than parsing the text output.
