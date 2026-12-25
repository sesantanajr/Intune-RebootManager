# Privacy

Português (Brasil): [Privacidade](Privacidade)

The product works on the computer and sends nothing out: no telemetry, no account, no service of the project. This page lists what it reads and stores, for your own records. It describes the software; it is not legal advice.

## What is stored on the computer

| Data | Where | Who can read it | How long |
|---|---|---|---|
| The cycle: times of the last restart, postponements used, deadlines, restarts requested in the last 7 days. No names | `C:\ProgramData\Jornada365\RebootManager\State` | Administrators | Until the product is removed |
| Logs: decisions, reminders and answers, with the names of the computer and of the person | Folder of the Intune logs, or `Logs` of the product ([Logs](Logs)) | The folder of the product: administrators. The folder of Intune: as it is set up there | 30 days (`LogRetentionDays`) |
| Events, also with these names | Application log of Windows | As the Application log | As the Application log |
| Status: state, uptime, deadline, postponements. No names | `HKLM\SOFTWARE\Jornada365\RebootManager\Status` | Every user | Written again at each evaluation. `ComplianceReporting = 0` removes it |
| Your pictures | `…\RebootManager\Assets` and `Cache` | Every user | Until the product is removed (`Assets`: with `-RemoveAllData`) |
| Name and picture of the notifications | `HKCU\Software\Classes\AppUserModelId\Jornada365.RebootManager` of each user | That user | Until the product is removed, for people signed in at that time |
| Exports for support | `…\RebootManager\Diagnostics`, only when you create them ([Exporting diagnostics](Exporting-Diagnostics)) | Administrators | Until you delete them |

`Uninstall.ps1` keeps logs, exports and pictures; `-RemoveAllData` removes these too ([Upgrade and uninstall](Upgrade-and-Uninstall)).

## What is read to decide

| Read | Used for | Read only if |
|---|---|---|
| Records of the System log about starts and stops of Windows | To know whether it was a real restart ([Boot detection](Boot-Detection-and-Fast-Startup)) | Always |
| Who is signed in, at the computer or remotely, and whether the screen is locked | To show reminders and to choose the moment | Always |
| Whether Windows waits for a restart | The hint in the reminder and the shorter deadline | `DetectPendingRestart` (on) |
| Whether a presentation or a full-screen app is on. Not which one | To wait | `DeferDuringPresentation` (on) or `DeferDuringFullScreen` (off) |
| Whether Teams, Zoom or Webex is using the microphone, from the list that Windows keeps for its privacy settings | To wait during a meeting | `DeferDuringMeetings` (on) |
| Battery | To wait | Always. By default it counts below 20 % (`MinimumBatteryPercent`) |
| Names of the running programs, compared with your list | To wait for critical apps | `DeferDuringCriticalApps` (off) |

## What is never read

Documents, e-mail, messages, titles and contents of windows, screen, keyboard, browser, sound, picture, participants or subject of a meeting. The product stores no passwords, tokens or keys.

## Network

None is needed. Two things can use it, and only if you configure them:

* Pictures from an address of yours: `https`, only from hosts that you list, off by default ([Branding](Branding)).
* The support link: it opens in the browser or the mail program when the person clicks on it.

Intune stores what your remediations and compliance scripts return: the state, the uptime and versions, without names ([Intune Remediations](Intune-Remediations), [Custom compliance](Intune-Custom-Compliance)).

## Your part

* Tell people about the reminders before the first one appears ([Rollout strategy](Rollout-Strategy) has a text).
* Use contacts of the service desk in `SupportPhone` and `SupportEmail`, not those of a person.
* Read an export before you give it away. Text from your own policy is not made anonymous.
* If your organization does not want the microphone list to be read, set `DeferDuringMeetings = 0`.
