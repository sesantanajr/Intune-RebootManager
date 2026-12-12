# Security Model

Português (Brasil): [Modelo de segurança](Modelo-de-Seguranca)

Intune Reboot Manager runs a LocalSystem service that can restart the computer. The design goal is that nobody except the policy owner (an Intune or Group Policy administrator) can make it restart a device on a schedule, and that no user can use it to run code or read data they could not read before. This page summarizes the assets, trust boundaries, mitigations and limits. The authoritative document is [SECURITY.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/SECURITY.md).

## Assets

* The ability to restart the device (availability, possible data loss of unsaved work).
* The cycle state and the logs (integrity of compliance reporting).
* The service's LocalSystem privileges.

## Trust boundaries

| Boundary | Control |
|---|---|
| Policy source `HKLM\SOFTWARE\Policies` | Writable only by administrators and SYSTEM. Values are typed, range-checked and validated. An invalid policy never restarts the device. |
| Named pipe (user session to service) | Described below. |
| Service to user session | The agent is started with the user's own token (`WTSQueryUserToken` and `CreateProcessAsUser`), never elevated. The service never shows UI. |
| Branding files | Local, UNC or https only; allow-listed hosts; no credentials in URLs; no redirects off the allow-list; 2 MB and 4096 px limits; header validation; optional SHA-256 pinning; copied into a protected cache. Remote download is off by default ([Branding](Branding)). |
| Data folder `C:\ProgramData\Jornada365\RebootManager` | Inheritance removed; SYSTEM and Administrators full control; Users read on `Assets` and `Cache` only. State, logs and diagnostics are not readable by standard users. |
| Binaries `C:\Program Files\Jornada365\RebootManager` | Administrator-only write. The installer verifies the SHA-256 of every package file against `manifest.json`. |

## The named pipe

* Name `\\.\pipe\Jornada365.RebootManager.v1`, created with `FirstPipeInstance`; clients refuse a server that is not in session 0.
* ACL: SYSTEM full control; Administrators and Authenticated Users read and write without `CreateNewInstance`; NETWORK denied.
* Messages: a 4-byte little-endian length followed by UTF-8 JSON, at most 64 KB, with 10 second timeouts.
* A closed set of commands: `GetStatus`, `WaitForUpdate`, `Snooze`, `RestartNow`, `ScheduleRestart`, `ReportNotification`, `ReportSignals`, `Log`, `Reevaluate`. No command accepts a path, a command line or a script.
* The caller's identity comes from the pipe handle, never from the message. Actions need an interactive user in a non-zero session; `Reevaluate` needs an administrator or SYSTEM.
* Limits: a rate limit per process (`IpcMaxRequestsPerMinute`, default 60, range 10-600) and at most 64 concurrent connections.

An interactive user can ask for a restart of their own device with Restart now, and can snooze or schedule within the policy. They cannot change policy, the deadline, the snooze limits or the mode.

## Threats and mitigations

| Threat | Example | Mitigation |
|---|---|---|
| Spoofing | A process impersonates the service pipe | `FirstPipeInstance`; clients refuse a server outside session 0 |
| Spoofing | A user claims another identity in a message | Identity comes only from the pipe handle |
| Tampering | A user edits the state to reset the cycle | State folder not writable by users; checksum; a corrupt state starts a new cycle with the grace period and never shortens it |
| Tampering | A user replaces a branding image with a malicious file | Images are copied by the service after validation and only the validated copy is used; users cannot write the cache |
| Tampering | Path traversal or reparse points | Paths are validated (no `..`, alternate data streams or device paths); reparse points are refused for state and cache |
| Repudiation | "I never got a warning" | Every notification shown, failed, closed or ignored is logged with user and channel ([Event IDs](Event-IDs)) |
| Information disclosure | Logs or diagnostics leak personal data | Logs avoid content; the diagnostics ZIP is anonymized by default; no meeting content, window titles, audio or video is read; no telemetry ([Privacy](Privacy)) |
| Denial of service | Flooding the pipe | Rate limit, 64 concurrent connections, size and time limits |
| Denial of service | Reboot loop | Six automatic restarts in 24 hours, or two early restarts in a row, block automatic restarts for 24 hours; retry limit and cooldown ([Deadlines and final countdown](Deadlines-and-Final-Countdown)) |
| Denial of service | Unexpected restart after a bad policy | An invalid policy keeps the last-known-good and disables automatic restart; three-key interlock; the policy is re-read right before restarting ([Restart modes](Restart-Modes)) |
| Elevation of privilege | Using the service to run code | No command accepts a path, command line or script; the service never downloads or executes code |
| Elevation of privilege | DLL planting in the install folder | The folder is under Program Files (administrator-only write); the publish is self-contained |

## What the product never does

* No Microsoft Defender exclusions, no antivirus changes, no UAC changes, no global execution policy changes.
* No AppLocker or WDAC bypass, no hiding, no persistence outside the documented service, folders and shortcut.
* No download and execution of code, no stored credentials, no external telemetry.
* It never disables Fast Startup or Windows Update, and never cancels Windows Update, Intune or Configuration Manager restarts.

## State integrity

`state.json` is written atomically (temporary file with write-through, then replace, keeping a `.bak`), carries a schema version and a SHA-256 of its payload, and is read back with these rules: a newer schema is refused, a corrupt file falls back to the backup, and if both fail a new cycle starts with the first-installation grace period. A damaged state can therefore delay a restart but never cause an immediate one.

## Out of scope

* **Local administrators.** They can stop or remove the service and change policy values, files or the registry. The product is **not tamper-proof** against administrators and does not claim to be. It reports a stopped or missing service through Remediations and Custom Compliance ([Intune Remediations](Intune-Remediations), [Intune Custom Compliance](Intune-Custom-Compliance)).
* Physical access, kernel attacks, and a compromised Intune tenant or GPO.

## Supply chain and repository hygiene

* No certificates, private keys, tokens or secrets are stored in the repository. CI checks that no `.intunewin`, `.pfx`, `.p12`, `.key` or `.snk` file is committed.
* `IntuneWinAppUtil.exe` is not redistributed.
* Code signing, when used, is done by the publishing organization with its own certificate outside the repository. The released executables (`.exe`) and scripts are **not code-signed**. With WDAC or AppLocker, allow them by hash or by the install path `C:\Program Files\Jornada365\RebootManager\` (writable only by administrators), or sign them with your organization's certificate before packaging. Check downloads against `SHA256SUMS.txt`.
* The install verifies every package file against `manifest.json`; a mismatch ends with exit code 1603 ([Intune Win32 app](Intune-Win32-App)).
* The release workflow creates a draft with `SHA256SUMS.txt` ([Building from source](Building-from-Source)).

## Reporting a vulnerability

Report vulnerabilities privately through [GitHub Security Advisories](https://github.com/sesantanajr/Intune-RebootManager/security/advisories/new). Do not open public issues for security problems. Include the version, the Windows build, the steps and the impact. You will receive an acknowledgement within 7 days. Supported versions: the latest release.

## Hardening checklist for administrators

1. Deploy as SYSTEM with the Win32 app, never from a user-writable location.
2. Keep `AllowRemoteBranding` off unless you need it; if on, list hosts explicitly and pin images with SHA-256.
3. Restrict who can edit the Intune profile or GPO that carries the policy: it is the control plane.
4. Monitor the health Remediation and the compliance report for stopped or removed services.
5. Review [Known limitations](Known-Limitations).
