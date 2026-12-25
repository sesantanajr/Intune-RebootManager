# Notifications

Português (Brasil): [Notificações](Notificacoes)

Users see a restart reminder as a Windows toast, as a reminder window, or both. The service decides when a reminder is due; the agent in the user's session decides how to show it. This page explains the four stages, the notification modes and fallbacks, the content of toasts and the window, window behavior during the final countdown, the tray icon and the settings that control them. Detected presentations, full-screen apps and meetings hold reminders until the Critical stage.

## Stages and appearance

Each stage has its own title and message ([Message variables](Message-Variables) lists the variables you can use in them).

| Stage | Built-in title (en-US) | When |
|---|---|---|
| Normal | Restart recommended | Warning phase, no snooze used, more than `WarningStageHours` (default 24) to the deadline |
| Warning | Please restart your computer | A snooze was used, or the deadline is within `WarningStageHours` |
| Critical | Restart required | The deadline is within `CriticalStageHours` (default 4), or no snooze is left |
| FinalCountdown | Your computer will restart soon | The final countdown is running |

Normal stage:

![Normal stage, en-US, light theme](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/ui/en-US-Normal-light.png)

*Preview mode with sample data.*

Warning stage:

![Warning stage, en-US, light theme](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/ui/en-US-Warning-light.png)

*Preview mode with sample data.*

Critical stage:

![Critical stage, en-US, light theme](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/ui/en-US-Critical-light.png)

*Preview mode with sample data.*

Final countdown:

![Final countdown, en-US, light theme](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/ui/en-US-FinalCountdown-light.png)

*Preview mode with sample data.*

After the user has scheduled the restart:

![Scheduled restart, en-US, light theme](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/ui/en-US-Scheduled-light.png)

*Preview mode with sample data.*

Dark theme versions use the same names with `dark` in place of `light`. You can reproduce these views on any machine with `RebootManager.Diagnostics.exe preview --stage <stage>` ([Diagnostics CLI](Diagnostics-CLI)).

## What the agent shows

The window can contain the corporate logo and banner, the title, the message, the time since the last restart, the deadline, the remaining snoozes, a progress bar, a note when Windows updates wait for the restart, a note when the automatic restart is on hold, the footer message, the support phone and e-mail, and a support link. `ShowUptime`, `ShowDeadline`, `ShowRemainingSnoozes`, `ShowProgressBar`, `ShowSupportLink` and `ShowCompanyName` (all default 1) switch the individual items off.

Buttons: **Restart now** (asks first, unless `ConfirmRestartNow = 0` and nobody else is signed in), **Remind me later** or **Postpone <duration>** (or a list of options with `AllowUserSelectedSnooze`), **Schedule** (when `AllowUserScheduledRestart = 1`), **Cancel schedule** (while a restart is scheduled) and **Get help** (when a support URL or e-mail is configured). Button texts can be replaced with `RestartNowButtonText`, `SnoozeButtonText`, `ScheduleButtonText` and `SupportButtonText` (40 characters). The support link opens only `https` URLs and `mailto:` addresses.

During the final countdown the Postpone button is not shown.

When a request is not accepted, the window says why in the language of the user, for example "There are no postponements left." If Windows did not restart after a request, the window says that too and offers the choices again.

## Notification modes

`NotificationMode` (default 3, ToastWithDialogFallback) chooses the channel.

| Value | Name | Behavior |
|---|---|---|
| 0 | ToastOnly | Toast. The dialog is used only as a fallback (see below). |
| 1 | DialogOnly | Reminder window only. |
| 2 | ToastAndDialog | Both. |
| 3 | ToastWithDialogFallback | Toast first; the reminder window if the toast fails or is disabled. |

Related settings:

| Setting | Registry value | Default |
|---|---|---|
| Enable toasts | `ToastEnabled` | 1 |
| Enable the reminder window | `DialogEnabled` | 1 |
| Fallback to the dialog | `ToastFallback` | 2 (OnFailureOrDisabled); 0 None, 1 OnFailure |
| Window position | `DialogPosition` | 0 (Center); 1 BottomRight, 2 TopRight |
| Sound | `NotificationSound` | 0 (Default); 1 Silent, 2 Alarm |
| Priority | `NotificationPriority` | 1 (High); 0 Normal, 2 Urgent |
| Avoid duplicates | `PreventDuplicateNotifications` | 1 |

How a reminder is delivered, as the agent implements it:

* The **final countdown always opens the dialog**, even when `DialogEnabled = 0`: a restart is minutes away. With the default `PreventDuplicateNotifications = 1` it is shown as a dialog only, not as a toast plus a dialog. Use `ToastAndDialog` mode to get both.
* For the other stages the dialog needs `DialogEnabled = 1`.
* A toast that fails, or toasts turned off (by the user, or by `ToastEnabled = 0`), fall back to the dialog in `ToastWithDialogFallback` and `ToastOnly` modes when `DialogEnabled = 1`: with `ToastFallback = 1` (OnFailure) only after a failure, with `2` (OnFailureOrDisabled, default) also when toasts are off. So with the defaults, `ToastEnabled = 0` gives dialog reminders.
* If no channel is available (for example `ToastEnabled = 0` with `ToastFallback = 0` or `DialogEnabled = 0`), the agent logs a warning and the reminder is only in the notification area icon.

## Toasts

* Toasts are Windows app notifications sent through the AppUserModelID `Jornada365.RebootManager`. The installer creates a Start menu shortcut with that ID; without it Windows does not deliver desktop toasts. The agent also writes `DisplayName` and `IconUri` under `HKCU\Software\Classes\AppUserModelId\Jornada365.RebootManager` ([Registry reference](Registry-Reference)).
* A toast contains the title, the message, the company name as attribution, the logo (the banner is not used in toasts), a progress bar (uptime relative to the deadline) and the actions **Snooze** (only when snoozing is possible and never in the final countdown) and **Open**.
* The final countdown, and any stage when `NotificationPriority` is High, use the Windows toast scenario *reminder*, which stays on screen until the user acts. The toast priority is High for those settings and for the Critical stage and above.
* `NotificationPriority = 2` (Urgent) uses the scenario *urgent* on Windows 11 version 22H2 and later. Such a notification can be shown although Do not disturb is on. Windows lets the user allow or disallow that for each app, and the answer can be changed in the notification settings. Older versions of Windows do not know this scenario and get *reminder*.
* With `NotificationPriority = 0` (Normal), Normal and Warning stage toasts use the default priority and no scenario.
* `NotificationSound = 2` (Alarm) plays the reminder sound of Windows; in the final countdown it plays the alarm sound until the user reacts.
* A toast disappears when it is out of date: somebody answered the reminder in the window, the countdown started or the restart happened. Its buttons never act on an old state.
* A toast expires after 12 hours (1 hour in the final countdown). With `PreventDuplicateNotifications = 1` a new reminder replaces the previous toast.
* Do not disturb and Focus assist cannot be detected by desktop apps. Windows then delivers the toast silently to the notification center and the window does not take over. The final countdown is not affected, because it always uses the window. See [Known limitations](Known-Limitations).

## The reminder window

* 560 px wide, never modal, placed on the monitor under the mouse pointer according to `DialogPosition` (16 px margin). It is a normal window, not a modal dialog.
* **Esc** closes the choice panel or the window (when closing is allowed).
* If the user ignores the window for `IgnoredNotificationTimeoutMinutes` (default 10), it closes and the reminder is reported as ignored. This does not happen in the final countdown. `IgnoredNotificationBehavior` decides whether it consumes a snooze ([Snooze strategies](Snooze-Strategies)).
* **Schedule** offers up to six times: the first half-hour mark at least 15 minutes ahead, then 1, 2, 4 and 8 hours later, and 08:00 the next day, all before the deadline. **Cancel schedule** undoes the choice until the restart begins.
* A reminder comes to the front but does not take the keyboard, so nobody presses a button by accident while typing. Only a window that the user opens gets the keyboard.
* The window stays inside the visible area, also with large text or when the screen changes.

### Final countdown visibility

`FinalCountdownVisibility` controls what the user can do with the countdown window:

| Value | Name | Behavior |
|---|---|---|
| 0 | AlwaysVisible | Always on top, no resize, and the close button does nothing. |
| 1 (default) | AllowMinimize | Closing the window minimizes it. |
| 2 | AllowCloseAndReopen | The user can close it. |

With `UiAutoRestore = 1` (default) the agent checks every minute during the countdown and brings the window back when it is closed (or minimized, when minimizing is not allowed). Because the countdown ends in a restart regardless of the window, hiding it never stops the restart.

### Close behavior in other stages

`WindowCloseBehavior` (default 0, CloseAndRemind) makes closing the window a reminder postponement without a snooze: the reminder returns after `NotificationRepeatMinutes`. With 1 (MinimizeToTray) the window goes to the notification area instead.

## Notification area icon

While a reminder is active the agent shows an icon with the menu **Open restart reminder** and **Restart now...**. Only `.ico` files are used for `NotificationIconPath`; otherwise a default icon is used.

## Holding reminders

The agent holds reminders (it shows them later) while it detects a presentation, a full-screen app or a meeting and the matching `DeferDuring...` setting is on. The hold never applies in the Critical stage or the final countdown. See [Exceptions and deferrals](Exceptions-and-Deferrals).

## Where the agent runs

* The service starts one agent per eligible session when a reminder or a countdown is needed, with the user's own token. If the agent stops, the service relaunches it (after about 2 minutes).
* `SharedDeviceBehavior = 1` limits reminders to the console session ([Shared and multi-user devices](Shared-and-Multi-User-Devices)).
* The agent exits after 10 minutes without a connection to the service.
* The agent is single-instance per session.

### If the agent cannot run

Security software may block the agent, or somebody may end it. When it has been silent for one minute of the final countdown, Windows itself shows a plain message with an OK button in the session: the display name of the product and the time of the restart. This happens once per countdown, and event 2101 records it. The other reminders need the agent.

## Interface language

`Language` is Auto, English (United States) or Portuguese (Brazil). The built-in texts exist in both; your own texts in the message policies are shown as written, in every language. See [Branding](Branding) and [Accessibility](Accessibility).
