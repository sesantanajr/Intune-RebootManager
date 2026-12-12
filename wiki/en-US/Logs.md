# Logs

Português (Brasil): [Registros de log](Registros-de-Log)

The product writes its logs in CMTrace format so they open in CMTrace, OneTrace and the Intune Management Extension tooling, and it writes selected events to the Windows Application log. This page lists the log files and their location, the line format, rotation and retention, the log levels, and the Event Log behavior. Use [Event IDs](Event-IDs) to interpret the numbers in the lines.

## Files and locations

| File | Written by | Content |
|---|---|---|
| `J365-RebootManager-Service.log` | The service | Cycle, boot, snooze, restart, exception and agent events |
| `J365-RebootManager-UI.log` | The service, on behalf of the user agents (the agent sends its messages through the pipe) | Notification events and agent messages |
| `J365-RebootManager-Policy.log` | The service | Policy loading, changes and validation issues |
| `J365-RebootManager-Install.log` | `Install.ps1`, `Uninstall.ps1` | Install and uninstall steps |
| `J365-RebootManager-Repair.log` | `Repair.ps1`, `Reset-State.ps1` | Repair and reset steps |
| `J365-RebootManager-Diagnostics.log` | `Export-Diagnostics.ps1` | Diagnostics export steps |

Location is controlled by `LogLocation` (default 0, IntuneLogsWithFallback):

| Value | Folder |
|---|---|
| 0 | `C:\ProgramData\Microsoft\IntuneManagementExtension\Logs` when it exists, otherwise `C:\ProgramData\Jornada365\RebootManager\Logs` |
| 1 | `C:\ProgramData\Jornada365\RebootManager\Logs` always |

In the product folder, standard users have no access to `Logs` ([Security model](Security-Model)).

## Line format

CMTrace format with the component name and a type (illustrative line):

```text
<![LOG[[1010] Valid boot (ColdBootAfterRestart) ...]LOG]!><time="14:03:21.482+180" date="01-05-2026" component="RebootManager.Service" context="" type="1" thread="12" file="">
```

* The text starts with the event ID in square brackets when the entry has one (`[1010]`). A correlation identifier can follow as `(cid ...)`.
* `type` is 1 for information (and verbose), 2 for warning and 3 for error, which CMTrace shows as normal, yellow and red lines.
* Component names: `RebootManager.Service`, `RebootManager.UI`, `RebootManager.Policy`.
* Control characters in messages are removed, so one entry is one line.

## Levels

`LogLevel` (default 2, Information):

| Value | Name | Writes |
|---|---|---|
| 0 | Error | Errors |
| 1 | Warning | Errors and warnings |
| 2 | Information | Plus information |
| 3 | Verbose | Plus verbose detail (evaluation steps, calendar results) |

`DiagnosticMode = 1` forces Verbose, also logs IPC requests and writes the latest decision to `Diagnostics\last-decision.json` ([Exporting diagnostics](Exporting-Diagnostics)). Turn it off after troubleshooting: it increases log volume.

## Rotation and retention

| Setting | Registry value | Default | Range |
|---|---|---|---|
| Maximum size per file | `MaxLogSizeMB` | 5 | 1-100 |
| Retention of rotated files | `LogRetentionDays` | 30 | 1-365 |

When a write would push a file over its maximum size, the file is renamed to `<name>-yyyyMMddHHmmss.lo_` and a new file starts. Rotated `.lo_` files older than the retention period are deleted. The installer and support scripts rotate their own logs at 2 MB and keep three `.lo_` files.

## Windows Application log

`EventLogEnabled` (default 1) writes events to the Application log with source `Jornada365-RebootManager`, registered by `Install.ps1`. Event IDs are in the range 1000 to 2200 ([Event IDs](Event-IDs)).

Which entries reach the Application log:

* Engine events and a few service events (service start, stop, invalid policy, application update) are written to both the log file and the Application log. Verbose entries never go to the Application log.
* Other events, such as policy loaded (1100) or changed (1102), IPC rejections (2000), agent launches (2100, 2101), branding problems (2200) and state recovery details (1700), are written to the log files only. The table in [Event IDs](Event-IDs) states which is which.

Read events with:

```powershell
Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'Jornada365-RebootManager' } -MaxEvents 50 |
    Select-Object TimeCreated, Id, LevelDisplayName, Message
```

## Reading the logs

1. Open the file in CMTrace or OneTrace (lines are colored by type).
2. Filter by the event ID in brackets, for example `[1600]` for restart requests.
3. Follow one cycle through `[1010]` (valid boot), `[1200]` (warning threshold), `[1300]`-`[1303]` (snoozes and scheduling), `[1501]` (countdown), `[1600]`-`[1602]` (restart).
4. For policy problems read `J365-RebootManager-Policy.log` first.

```powershell
# Last 20 lines of the service log, in the default location
Get-Content 'C:\ProgramData\Microsoft\IntuneManagementExtension\Logs\J365-RebootManager-Service.log' -Tail 20
```

If the file is not there, the product `Logs` folder is used (check `LogLocation`).

## Privacy

Logs can contain the computer name and sign-in user names (for example in agent and session messages). They do not contain document, window, meeting or e-mail content. `Export-Diagnostics.ps1` anonymizes names, domains, e-mail addresses, IPv4 addresses and user SIDs by default ([Privacy](Privacy)).
