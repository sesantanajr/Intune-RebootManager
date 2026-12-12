# Exporting Diagnostics

Português (Brasil): [Exportando diagnósticos](Exportando-Diagnosticos)

`Export-Diagnostics.ps1` collects the information support needs into one ZIP file and, by default, replaces identifying names with tokens. This page lists what the ZIP contains, what is anonymized, what is never collected and how to run and review the export. Review the ZIP before you share it; anonymization is pattern based and cannot catch every identifier.

## Run it

```powershell
# Elevated PowerShell (administrator or SYSTEM)
cd 'C:\Program Files\Jornada365\RebootManager\Scripts'
.\Export-Diagnostics.ps1
.\Export-Diagnostics.ps1 -OutputDirectory C:\Temp
.\Export-Diagnostics.ps1 -NoAnonymize        # only when your support process requires real names
```

* The ZIP is written to `C:\ProgramData\Jornada365\RebootManager\Diagnostics` unless `-OutputDirectory` is given.
* The file name is `J365-RebootManager-Diagnostics-yyyyMMdd-HHmmss.zip`.
* Exit code 0 on success, 1 on failure. The run is logged to `J365-RebootManager-Diagnostics.log` ([Logs](Logs)).
* The product has no upload function: you collect the ZIP yourself (for example from the device or with your remote tooling).

## Contents

| File in the ZIP | Content |
|---|---|
| `log-*.*` | The `J365-RebootManager-*.log` files from the Intune Management Extension logs folder and the product `Logs` folder, up to 20 MB per file |
| `status.json` | Status gathered by the common module (service, install facts and status key), the data `Get-Status.ps1` shows |
| `policy.txt` | Values under the policy key |
| `product.txt` | Values under the product key |
| `service.txt` | Service configuration (start type, account, recovery actions) |
| `events-product.txt` | Product events from the Application log, last 14 days |
| `events-boot.txt` | Boot-related System events, last 30 days: IDs 6005, 6006, 6008, 1074, 41 and `Microsoft-Windows-Kernel-Boot` 27 |
| `state.json` | The cycle state file |
| `last-decision.json` | Latest engine decision (exists when `DiagnosticMode = 1` has produced one) |
| `diagnostics-status.txt` | Output of `RebootManager.Diagnostics.exe status` |
| `diagnostics-validate.txt` | Output of `RebootManager.Diagnostics.exe validate-policy` |
| `system.txt` | Operating system name, architecture and build, last boot time, whether the export is anonymized, and the collection time (UTC) |

Files that do not exist on a device are simply missing from the ZIP. The script header lists the boot events as 6005, 6006, 6008, 1074 and Kernel-Boot 27; the export also collects Kernel-Power 41.

## Anonymization

Unless `-NoAnonymize` is used, the text of every collected file is processed and these items are replaced:

| Item | Token |
|---|---|
| Computer name | `<computer>` |
| Domain name | `<domain>` |
| User names | `<user>` |
| E-mail addresses | `<email>` |
| IPv4 addresses | `<ipv4>` |
| User SIDs | `<user-sid>` |

A test checks that these tokens replace the values in a sample ([Testing and simulation](Testing-and-Simulation)). Anonymization does not remove other content that an organization may consider sensitive, for example custom message texts, branding paths, support contacts, process names listed for exceptions or file shares in policy values. Look at `policy.txt` before sharing.

## What is never collected

The export collects no content of documents, meetings or windows, no window titles, no screenshots, no e-mail and no browsing data. See [Privacy](Privacy).

## When to use it

| Situation | Also useful |
|---|---|
| A device did not restart at the deadline | `last-decision.json` (set `DiagnosticMode = 1` first), events 1400, 1401, 1603, 1900 |
| The cycle reset unexpectedly | `events-boot.txt`, `state.json`, event 1010 and 1011 |
| Reminders are not shown | `log-*` UI log, events 2100, 2101, 1202 |
| Policy not applied | `policy.txt`, `diagnostics-validate.txt`, `J365-RebootManager-Policy.log` |

Turn `DiagnosticMode` on only while you reproduce the problem: it forces Verbose logging ([Logs](Logs)). The [Troubleshooting](Troubleshooting) page lists the checks to try before you open an issue, and issues are reported in the [repository](https://github.com/sesantanajr/Intune-RebootManager/issues).

## Handling the ZIP

* The ZIP stays in the `Diagnostics` folder, which standard users cannot read ([Security model](Security-Model)). Delete it when it is no longer needed.
* Treat a non-anonymized ZIP as personal data under your organization's rules.
* Do not post a ZIP in a public issue. Describe the problem, attach only the relevant log lines and remove anything identifying.
