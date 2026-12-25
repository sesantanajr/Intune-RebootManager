# Logs

Português (Brasil): [Registros de log](Registros-de-Log)

The product writes down what it decides and why: in log files that CMTrace and OneTrace can read, and, for the important events, in the Application log of Windows.

## Files

| File | Content |
|---|---|
| `J365-RebootManager-Service.log` | Cycle, starts of Windows, reminders, postponements, exceptions, countdown, restarts, errors. **Start here** |
| `J365-RebootManager-Policy.log` | The policy that was loaded, each change and each invalid value |
| `J365-RebootManager-UI.log` | What the reminder program of each session reports, as `[session N] …` |
| `J365-RebootManager-Install.log` | Installation, upgrade and removal |
| `J365-RebootManager-Repair.log` | `Repair.ps1` and `Reset-State.ps1` |

They are in `C:\ProgramData\Microsoft\IntuneManagementExtension\Logs` when this folder exists, so that *Collect diagnostics* of Intune includes them. Without it, or with `LogLocation = 1`, the three logs of the service are in `C:\ProgramData\Jornada365\RebootManager\Logs`, which only administrators can read. The scripts do not follow `LogLocation`; they use the folder of Intune whenever it exists.

## Reading

```powershell
Get-Content 'C:\ProgramData\Microsoft\IntuneManagementExtension\Logs\J365-RebootManager-Service.log' -Tail 20
```

```text
<![LOG[[1500] Deadline reached at 167.8 h of uptime (mode MandatoryRestart).]LOG]!><time="09:41:07.512+180" date="12-12-2026" component="RebootManager.Service" context="" type="2" thread="12" file="">
```

* The number in square brackets is the event; [Event IDs](Event-IDs) explains all of them.
* `type`: 1 information, 2 warning (yellow in CMTrace), 3 error (red).
* `time` is the local time with the difference to UTC in minutes.

| Question | Look for |
|---|---|
| Was a start of Windows accepted as a restart? | 1010 yes, 1011 no |
| Who postponed, for how long? | 1300 who, 1301 for how long, 1302 refused |
| Why is the restart waiting? | 1400, 1401 for exceptions; *The automatic restart waits* for the calendar and everything else. The line *Deferral* of `status` has the reason that counts now |
| Does an update wait for a restart, and how was that recognized? | *Signs of an update that waits for a restart* |
| Was the restart requested, and what did Windows answer? | 1600, 1602; the line with *Calls:* names each call and its answer |
| Did somebody see the reminder? | 1201 to 1204 |

More: [Troubleshooting](Troubleshooting).

## Settings

| Value | Default | Meaning |
|---|---|---|
| `LogLevel` | 2 | 0 errors, 1 also warnings, 2 also information, 3 everything |
| `DiagnosticMode` | 0 | 1 writes everything and saves the last decision in `Diagnostics\last-decision.json`. Turn it off afterwards |
| `LogLocation` | 0 | 0 folder of Intune when it exists, 1 always the folder of the product |
| `MaxLogSizeMB` | 5 | 1 to 100. A larger file is renamed to `<name>-<date and time>.lo_` and a new one begins |
| `LogRetentionDays` | 30 | 1 to 365. Older `.lo_` files are deleted |
| `EventLogEnabled` | 1 | 0 writes nothing into the Application log |

The logs of the scripts begin a new file at 2 MB and keep three old ones.

A log never stops the service: while another program blocks a file, the lines wait in memory (up to 1,000) and are written later. A message cannot forge an entry, because control characters and the marks of the format are removed.

## Application log of Windows

Source `Jornada365-RebootManager`. It gets the events of the cycle and of the service, not every line of the files; [Event IDs](Event-IDs) says which ones are only in the files. `LogLevel` has no influence on it.

```powershell
Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'Jornada365-RebootManager' } -MaxEvents 50 |
    Select-Object TimeCreated, Id, LevelDisplayName, Message
```

## Names in the logs

The logs contain the names of the computer and of the people who received or answered a reminder, but nothing about their documents, windows or meetings ([Privacy](Privacy)). `Export-Diagnostics.ps1` makes a copy without the names ([Exporting diagnostics](Exporting-Diagnostics)).
