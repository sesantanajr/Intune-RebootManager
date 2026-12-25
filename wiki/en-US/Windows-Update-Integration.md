# Windows Update Integration

Português (Brasil): [Integração com o Windows Update](Integracao-com-Windows-Update)

Reboot Manager does not install updates and does not control Windows Update. It detects when Windows needs a restart to finish updates, mentions that in reminders, can start its cycle earlier, and asks Windows to install pending updates during its own restart. It never cancels a restart started by Windows Update, Intune or Configuration Manager.

## Settings

| Setting | Registry value | Default | Range |
|---|---|---|---|
| Detect pending restart | `DetectPendingRestart` | 1 | 0-1 |
| Coordinate with restart requests | `CoordinateRestartRequests` | 1 | 0-1 |
| Pending restart notification | `PendingRestartNotification` | 0 (KeepUptimeCycle) | 0 KeepUptimeCycle, 1 AdvanceCycle |
| Pending restart deadline (hours) | `PendingRestartDeadlineHours` | 72 | 1-720 |
| Prevent duplicate notifications | `PreventDuplicateNotifications` | 1 | 0-1 |

## How a pending restart is detected

The service checks, at most every 5 minutes:

| Source | Meaning in the product |
|---|---|
| `Microsoft.Update.SystemInfo` `RebootRequired` (Windows Update Agent API) | Pending restart (named source `WindowsUpdateAgent`) |
| `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired` key exists | Pending restart (`WindowsUpdateRebootRequiredKey`) |
| `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending` key exists | Pending restart (`ComponentBasedServicing`) |
| `PendingFileRenameOperations` in `HKLM\SYSTEM\CurrentControlSet\Control\Session Manager` | A hint only: written to the service log, it never triggers anything |

Only the Windows Update Agent API is an official signal. The registry keys are conventions that Microsoft does not document as an API contract, so treat them as best effort ([Known limitations](Known-Limitations)). When a pending restart is detected, the dialog adds the note "Windows updates are waiting for this restart.", and the status key publishes `PendingUpdateRestart = 1`.

## Cycle behavior

| `PendingRestartNotification` | Effect |
|---|---|
| 0, KeepUptimeCycle | A pending restart is only mentioned in the messages. The cycle follows uptime. |
| 1, AdvanceCycle | The warning phase starts immediately, and the deadline becomes the earlier of the uptime deadline and the time of detection plus `PendingRestartDeadlineHours`. The minimum notice and the grace periods still apply. |

Pending-restart detection must be enabled for either to take effect (`DetectPendingRestart = 1`).

## Coordinating the restart

With `CoordinateRestartRequests = 1` and `DetectPendingRestart = 1`:

* The service never requests a restart while Windows is already shutting down (event 1604).
* When updates are pending, the restart request carries `SHUTDOWN_INSTALL_UPDATES`, so the restart also installs them. If Windows rejects the options (`ERROR_INVALID_PARAMETER`), the request is repeated without them, and if `InitiateShutdownW` does not accept the request at all, the function that is used instead knows no options. The restart then still happens; Windows Update installs the updates in its own way.
* With `CoordinateRestartRequests = 0` the restart is requested without that flag; the other protections always apply.

The product never calls `AbortSystemShutdown`. A Windows Update, Intune or Configuration Manager restart that happens before the Reboot Manager deadline is a normal new kernel boot and counts as a valid boot, which starts a new cycle ([Boot detection and Fast Startup](Boot-Detection-and-Fast-Startup)).

## Notifications

`PreventDuplicateNotifications = 1` keeps reminders to one channel at a time (a new toast replaces the previous one, and the dialog is not combined with a toast except in `ToastAndDialog` mode); see [Notifications](Notifications). Windows Update's own notifications are controlled by Windows and are not suppressed.

## What it never does

* It does not disable Windows Update or change its settings or active hours.
* It does not install, defer or approve updates.
* It does not cancel restarts started by other tools.

## Typical choices

| Goal | Setting |
|---|---|
| Mention pending updates but follow uptime | Defaults |
| Make devices with pending updates restart sooner | `PendingRestartNotification = 1` with a `PendingRestartDeadlineHours` that fits your SLA |
| Restart without installing updates | `CoordinateRestartRequests = 0` |

The status key shows the result (`PendingUpdateRestart`), and a line in the service log names the signs whenever they change ([Status and reporting](Status-and-Reporting), [Logs](Logs)).
