# Privacy

Português (Brasil): [Privacidade](Privacidade)

Intune Reboot Manager works on the device and sends nothing out. This page lists what data the product reads and stores, what it deliberately does not read, what the optional network features do and how to handle diagnostics. It is a technical description, not legal advice; check it against your own privacy obligations.

## Summary

| Question | Answer |
|---|---|
| Telemetry | None. No data is sent to Jornada 365 or any third party. |
| Central dashboard | None. Reporting is local, plus what you collect through Intune ([Status and reporting](Status-and-Reporting)). |
| Network access | None required. Only the optional remote branding images are downloaded, and only from hosts you list ([Branding](Branding)). |
| Stored credentials | None. |
| Content of documents, e-mail, windows, meetings, audio, video | Never read. |

## Data the product processes on the device

| Data | Where it is used or stored | Why |
|---|---|---|
| Boot times, uptime, snooze counters, deadlines, exception budget | `State\state.json`, status key | The restart cycle ([How the restart cycle works](How-the-Restart-Cycle-Works)) |
| Shutdown and restart evidence from the System log (events 1074, 6008, Kernel-Boot 27) | Read by the service; the classification is stored in the state | Boot validation ([Boot detection and Fast Startup](Boot-Detection-and-Fast-Startup)) |
| Computer name, signed-in user names and session IDs | Logs, agent messages, message variables such as `{UserName}` and `{ComputerName}` | Showing messages, logging who received a reminder ([Message variables](Message-Variables)) |
| Notification history (shown, failed, closed, ignored) with user and channel | Logs and Application Event Log | Audit trail ([Event IDs](Event-IDs)) |
| Whether a presentation or full-screen application is active in the session | Held in memory and sent to the service as flags, valid for 3 minutes | Exceptions ([Exceptions and deferrals](Exceptions-and-Deferrals)) |
| Whether a known meeting application is using the microphone | A single flag. The agent reads the Windows microphone consent records for the user; it does not read audio, video, titles or participants | Meeting exception (heuristic) |
| Power state (battery or AC, charge level) | Read by the service | Battery exceptions |
| Active remote desktop session | Read by the service | RDP exception |
| Names of running processes | Read by the service only when critical applications are enabled and a list is configured; only the configured names are matched | Critical application exception |
| Windows pending restart state | Read by the service | Windows Update integration |
| Branding images and their hash | `Cache` folder | Reminder appearance |

The IPC `Log` command lets the agent write messages to the UI log through the service. The messages are the agent's own notification and error events.

## What is never collected

No screenshots, no window titles, no document content, no keystrokes, no browsing history, no e-mail, no meeting content, no audio and no video. The meeting heuristic uses only whether a known meeting application holds the microphone, as described in [Known limitations](Known-Limitations).

## Logs and Event Log

Logs and events contain the computer name and sign-in user names where a message mentions a session or a user, and they record notification outcomes per user. They do not contain content. They are stored under `C:\ProgramData\Jornada365\RebootManager\Logs` or the Intune Management Extension logs folder, and in the Application log. Retention is controlled by `LogRetentionDays` (default 30) and `MaxLogSizeMB` ([Logs](Logs)). Standard users cannot read the product `Logs` folder.

## Diagnostics export

`Export-Diagnostics.ps1` anonymizes computer, domain and user names, e-mail addresses, IPv4 addresses and user SIDs by default. It does not know your organization's other sensitive values; review the ZIP, especially `policy.txt`, before you share it. See [Exporting diagnostics](Exporting-Diagnostics).

## Network features

| Feature | Default | Details |
|---|---|---|
| Remote branding (`AllowRemoteBranding`) | Off | `https` only, only hosts in `AllowedBrandingHosts`, no credentials, redirects re-checked, 15 second timeout |
| UNC branding paths | Allowed when the policy points to one | Read with the computer account |
| Support link | Opens only when the user clicks it | `https` URL or `mailto:` address you configure |

Opening the support link starts the user's browser or mail client; that is a user action and not telemetry.

## Shared devices

On shared devices there is one cycle per device. Reminders are shown to the sessions that exist at the time and log entries name each user ([Shared and multi-user devices](Shared-and-Multi-User-Devices)).

## Your responsibilities

* Tell users that reminders exist and what they do.
* Decide who may access logs and diagnostics ZIP files.
* Choose retention that matches your policies.
* If you use Intune Remediations or Custom Compliance, remember that Intune stores their output ([Intune Remediations](Intune-Remediations), [Intune Custom Compliance](Intune-Custom-Compliance)).
