# Exporting Diagnostics

Português (Brasil): [Exportando diagnósticos](Exportando-Diagnosticos)

`Export-Diagnostics.ps1` puts everything that support needs from one computer into a ZIP file and replaces names with neutral words. It is installed with the product and sends nothing: you decide who gets the file.

## Run it

In an elevated PowerShell on the computer (or as SYSTEM with your remote tool):

```powershell
& 'C:\Program Files\Jornada365\RebootManager\Scripts\Export-Diagnostics.ps1'
```

| Parameter | Effect |
|---|---|
| `-OutputDirectory <folder>` | Folder of the ZIP file. Default: `C:\ProgramData\Jornada365\RebootManager\Diagnostics` |
| `-NoAnonymize` | Keeps names and addresses. Only when your support process needs them |

The script returns the path of the file, `J365-RebootManager-Diagnostics-<date>-<time>.zip`. Exit code 0: done; 1: failed, with the reason. A part that cannot be read does not stop the others: its file then says why.

From Intune without touching the computer: the logs of the product are in the folder of the Intune Management Extension, so **Devices > (device) > Collect diagnostics** includes them. That collection is **not** anonymized.

## What is in the ZIP file

| File | Content |
|---|---|
| `log-J365-RebootManager-*` | The logs of the service, of the reminders, of the policy and of the installation, older files included ([Logs](Logs)) |
| `status.json` | The state now: what `Get-Status.ps1` shows ([Status and reporting](Status-and-Reporting)) |
| `diagnostics-status.txt`, `diagnostics-validate-policy.txt`, `diagnostics-effective-policy.txt` | What `RebootManager.Diagnostics.exe` says about the service and the policy ([Diagnostics CLI](Diagnostics-CLI)) |
| `policy.txt` | All values of the policy key, as they are in the registry |
| `installation.txt` | Registry keys of the installation, configuration of the service, damaged or missing files, versions, permissions of the folders |
| `state.json`, `state.json.bak` | The cycle and its previous copy |
| `last-decision.json` | The last decision in detail. Only with `DiagnosticMode = 1` |
| `events-product.txt` | Events of the product, 14 days ([Event IDs](Event-IDs)) |
| `events-boot.txt` | How Windows started and stopped, 30 days: events 12, 27, 41, 109, 1074, 6005, 6006 and 6008 ([Boot detection](Boot-Detection-and-Fast-Startup)) |
| `system.txt` | Version of Windows, architecture, .NET Framework, last start, time of the export |

Not collected: documents, meetings, window titles, screenshots, e-mail, browser data, passwords ([Privacy](Privacy)).

## What is replaced

| Original | In the files |
|---|---|
| Name of the computer | `<computer>` |
| Name of the domain | `<domain>` |
| Names of the users of this computer (accounts and profile folders) | `<user>` |
| E-mail addresses | `<email>` |
| IPv4 addresses | `<ipv4>` |
| Security identifiers of users | `<user-sid>` |

**Read the files before you send them.** The script only knows the names that Windows knows on this computer. It cannot recognize a name of a person, a customer or a server in a text of your policy (`policy.txt`), an IPv6 address, or a name with fewer than three letters.

## Which file answers which question

| Question | Start with |
|---|---|
| Why was the computer not restarted? | `diagnostics-status.txt`: it says in words what prevents the restart. Then events 1400, 1401 and 1602 |
| Why did the cycle start again, or not? | Events 1010 and 1011 in `events-product.txt`, next to `events-boot.txt` |
| Why does nobody see reminders? | `log-J365-RebootManager-UI.log`; events 1202, 2100 and 2101 in the service log |
| Why does a setting have no effect? | `policy.txt` and `diagnostics-validate-policy.txt` |
| Why did the installation fail? | `log-J365-RebootManager-Install.log` and `installation.txt` |

For a problem that you can repeat, turn on `DiagnosticMode` before and off afterwards: the logs then contain every step.

## Asking for help

[Troubleshooting](Troubleshooting) has the usual causes. If they do not help, open an [issue](https://github.com/sesantanajr/Intune-RebootManager/issues) with the few lines that show the problem. Issues are public: do not attach the ZIP file. Delete the file when it is no longer needed.
