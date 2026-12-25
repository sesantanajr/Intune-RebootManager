# Accessibility

Português (Brasil): [Acessibilidade](Acessibilidade)

The reminder window and the toasts are built to work with keyboard, screen readers, high contrast and scaled displays. This page describes what the product implements, how themes and contrast are handled, and what to check before a rollout. It describes implemented behavior only. It is not a conformance statement: no test with people who use assistive technologies has been done.

## Keyboard and screen readers

| Area | Behavior |
|---|---|
| Keyboard | Buttons are standard WPF controls, reachable with Tab. **Esc** closes the choice panel (snooze or schedule options) or the window when closing is allowed. |
| Automation names | Controls carry an automation ID and a name, so UI Automation clients (Narrator, NVDA, JAWS, test tools) can identify them. The progress bar has an automation name. |
| Headings | The title is exposed as a level 1 heading. |
| Hidden elements | Buttons and texts that do not apply at the moment are not announced (Windows 10 version 1903 and later). |
| Live regions | The countdown and the result text (for example "Reminder postponed.") are announced through a polite live region. The countdown is announced **once per minute**, not every second, so it does not flood a screen reader. |
| Focus | The window is not modal and does not block other applications. A reminder comes to the front without taking the keyboard, so nobody presses a button by accident while typing. When a question or a list opens, its first button gets the focus. |
| Help text | *Restart now* carries the warning about unsaved work, and about other people who are signed in. |
| Language | Texts are English (United States) or Portuguese (Brazil), per `Language` ([Message variables](Message-Variables)). |

Toasts use the standard Windows notification text and button elements, which Windows exposes to assistive technologies.

## Themes and contrast

`ThemeMode` selects System (default), Light or Dark. The window follows the system setting when set to System, and the title bar follows the theme.

| Condition | Behavior |
|---|---|
| Light and Dark | Both themes are styled; text on your accent colors is adjusted to keep a contrast ratio of at least 4.5:1, and stage colors are kept at least 3:1 against the background. |
| Windows high contrast | The window uses the system colors and **ignores** the color policies (`PrimaryColor`, `SecondaryColor`, `WarningColor`, `CriticalColor`). |
| Stage cues | The stage is communicated by the title and message text as well as by color, so color is not the only indicator. |

Dark theme example (final countdown):

![Final countdown, en-US, dark theme](https://raw.githubusercontent.com/sesantanajr/Intune-RebootManager/main/docs/images/ui/en-US-FinalCountdown-dark.png)

*Preview mode with sample data.*

## Display scaling and monitors

* The agent declares per-monitor DPI awareness (PerMonitorV2), so the window stays sharp when moved between monitors with different scaling.
* On multi-monitor setups the window opens on the monitor under the mouse pointer, at the position configured by `DialogPosition` (center, bottom right or top right) ([Notifications](Notifications)).
* The window is 560 device-independent pixels wide, so it scales with the display scaling factor. On a small screen or with large text the text scrolls and the buttons stay in view.

## Motion and sound

* The progress bar shows uptime relative to the deadline and does not rely on animation to convey meaning.
* `NotificationSound` can be Default, Silent or Alarm. Choose Silent where sound is not appropriate; the reminder window and the countdown remain visible.

## Limits

* Focus assist and Do not disturb settings of Windows cannot be detected; toasts then arrive silently ([Known limitations](Known-Limitations)).
* The announcement of the countdown once per minute is intentional. Users who need more frequent updates can read the timer in the window.
* Custom texts from your policies are shown as written. Keep them short and avoid relying on color words or on layout (for example "the red button").

## Testing checklist

1. Run `RebootManager.Diagnostics.exe preview --stage FinalCountdown --theme Dark` and `--theme Light`, and with `--lang pt-BR` if you use Portuguese ([Diagnostics CLI](Diagnostics-CLI)).
2. Enable Windows high contrast and open the preview again to confirm the system colors.
3. Run Narrator and check the title, the buttons, the countdown announcements and the result text.
4. Test at 125, 150 and 200 percent scaling and on a second monitor with a different scale.
5. Navigate with the keyboard only, including Esc.
6. Verify your custom logo with both themes ([Branding](Branding)).
