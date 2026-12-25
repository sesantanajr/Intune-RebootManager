# Security model

Português (Brasil): [Modelo de segurança](../pt-BR/MODELO-DE-SEGURANCA.md)

The product contains a service that runs as LocalSystem and can restart the computer. Two rules follow from that:

* **Only the owner of the policy decides about automatic restarts**: the administrator of Intune or of Group Policy.
* **Nobody gets more rights through the service**: it cannot be used to run a program, to read a file or to change a setting.

To report a vulnerability, use the [private form](../../SECURITY.md#reporting-a-vulnerability).

## Who can do what

| Who | Can | Cannot |
|---|---|---|
| Owner of the policy | Decide about reminders, deadlines and automatic restarts | – |
| Signed-in person | See reminders, restart the computer now, postpone and schedule as far as the policy allows | Change the policy, the deadline or the number of postponements; write to the folders of the product; read its cycle, logs and exports |
| Somebody in the network | Nothing. The product opens no port, and its pipe refuses callers from the network | – |
| Local administrator | Everything on this computer, also stop or remove the product | See [limits](#limits) |

## Safe by default

* Without a policy the product only observes.
* Automatic restarts need three settings at the same time: `ManagementMode = 2`, `MandatoryRestart = 1`, `AuditMode = 0`.
* An invalid policy never restarts a computer. The reminders go on with the last valid one until it is corrected.
* The service reads the policy before every decision. An automatic restart that the policy no longer allows does not happen, not even
  in the last second of the countdown.
* After six automatic restarts within 24 hours, or two in a row right after a start of Windows when the next would come as early, the
  product waits for 24 hours.

## Boundaries

| Boundary | Protection |
|---|---|
| Policy, `HKLM\SOFTWARE\Policies` | Only administrators and SYSTEM can write there. Each value is checked for type and range |
| Pipe between service and reminders | Local callers only. The identity comes from Windows, not from the message. A fixed list of commands without paths, command lines or scripts. 64 KB for each message, 10 seconds, 16 connections for each session, a limit of requests for each program. A second program cannot take the name of the pipe, and the clients refuse a server that is not a service |
| Reminder program | Started by the service with the rights of the signed-in person, never elevated. The service itself shows nothing on the screen |
| Data, `C:\ProgramData\Jornada365\RebootManager` | SYSTEM and administrators only; users read `Assets` and `Cache`. The folder, and the folder `Jornada365` above it, are used only if SYSTEM or the administrators own them and they are not links, so nobody can prepare them before the installation. The setup removes links and permissions of others inside |
| Programs, `C:\Program Files\Jornada365\RebootManager` | Only administrators can write there. The installer compares each file with the SHA-256 in `manifest.json`, refuses unknown files and registers the path of the service in quotation marks |
| Your pictures | Copied by the service after a check: PNG, JPEG or ICO, 2 MB, 4096 pixels, no links. Pictures from the web are off by default; with them, `https` only, only hosts of your list, also after a redirect, and a SHA-256 if you want |

## Threats

| Threat | Answer |
|---|---|
| A program pretends to be the service, or a person pretends to be somebody else | See the pipe above |
| A person changes the cycle to escape the restart | They cannot write there. The file has a checksum and a copy; if both are damaged, a new cycle begins with a grace period, never with an immediate restart |
| "I never got a warning" | Each reminder that was shown, failed, closed or ignored is recorded, with the name of the person and the channel, as well as each scheduled and cancelled restart |
| Logs or exports reveal personal data | No contents are recorded. An export replaces names and addresses ([Privacy](../../wiki/en-US/Privacy.md)) |
| A program floods the pipe | The limits above. The deadline and the restart do not depend on the pipe |
| The service stops working and nobody notices | Repeated errors are events in the Application log and end the process, so that Windows starts it again. The health remediation asks the service itself |
| A wrong library or program is loaded with the rights of the service | The folder is writable for administrators only, every library that is not part of Windows is in the package and in its list, the path is in quotation marks |

## What the product never does

* It creates no exclusions in Microsoft Defender and changes neither UAC nor the execution policy.
* It downloads no code, runs no code from elsewhere, stores no credentials and sends no telemetry.
* It does not hide, and it leaves nothing outside its service, its folders, its registry keys and one shortcut.
* It does not switch off Fast Startup or Windows Update, and it never cancels a restart of Windows Update, Intune or Configuration
  Manager.

## Limits

* **Local administrators can switch it off.** They can stop or remove the service and change its values. The product does not pretend
  to prevent this. The health remediation and custom compliance show it.
* Whoever controls your Intune tenant or your Group Policy controls the restarts.
* **Whoever may run a program can also keep its file open**, and then Windows lets nobody replace it. Somebody who does this on purpose
  can delay an upgrade and, in the moment in which files are replaced, keep the product stopped until their program ends. The log names
  the file. The next try of Intune, or the health remediation, puts everything in order.
* Physical access and attacks on the kernel of Windows are not covered.

## Files of a release

* A workflow of GitHub Actions builds, tests and publishes them from a tag of this repository. Each file has an attestation that ties it to
  the workflow and the commit: `gh attestation verify <file> --repo sesantanajr/Intune-RebootManager`.
* `SHA256SUMS.txt` has the checksums.
* The programs and scripts are **not code-signed**. Where a signature is required, build the package with your own certificate
  ([how](../../wiki/en-US/Building-from-Source.md#your-signature)). With App Control or AppLocker you can also allow them by hash.
* The repository contains no certificates, keys or tokens, and `IntuneWinAppUtil.exe` is not passed on. CI checks for forgotten files.

## Checklist for administrators

1. Install through Intune or another tool that runs as SYSTEM, never from a folder that users can write to.
2. Limit who can edit the profile or the Group Policy object of Reboot Manager. That is where restarts are allowed.
3. Check a policy before you assign it: `RebootManager.Diagnostics.exe validate-policy --file <file>`.
4. Assign the health remediation ([Intune Remediations](../../wiki/en-US/Intune-Remediations.md)).
5. Leave `AllowRemoteBranding` off. If you need it, list the hosts and pin the pictures with their SHA-256.
6. Use the latest version. Only that one gets security fixes.
