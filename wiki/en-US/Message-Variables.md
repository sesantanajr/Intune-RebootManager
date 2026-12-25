# Message Variables

Português (Brasil): [Variáveis de mensagem](Variaveis-de-Mensagem)

The message and title policies accept variables written as `{Name}`. The agent replaces them with live values each time it renders a reminder, so a countdown or a remaining time stays current. This page lists the 15 variables, the policies that accept them, the rendering rules and the built-in texts. Leave a policy empty to use the built-in text.

## Variables

| Variable | Value |
|---|---|
| `{CompanyName}` | `CompanyName` policy |
| `{DepartmentName}` | `DepartmentName` policy |
| `{UserName}` | User name of the session that shows the reminder |
| `{ComputerName}` | Device name |
| `{UptimeDays}` | Whole days since the last valid boot (truncated total) |
| `{UptimeHours}` | Total hours since the last valid boot, truncated |
| `{UptimeMinutes}` | Total minutes since the last valid boot, truncated |
| `{LastBootDate}` | Date and time of the last valid boot, localized |
| `{Deadline}` | The deadline, localized date and time. It is always there, also in notification-only mode, in which nothing restarts by itself |
| `{RemainingTime}` | Time until the deadline |
| `{RemainingSnoozes}` | Postponements left; "No limit" when unlimited |
| `{NextSnooze}` | Duration of the next snooze; empty when no snooze is available |
| `{Countdown}` | Final countdown remaining, as `m:ss` under 10 minutes; empty when no countdown is running |
| `{SupportEmail}` | `SupportEmail` policy |
| `{SupportPhone}` | `SupportPhone` policy |

The values are rendered in the language of the interface (`Language` policy: Auto, English (United States), Portuguese (Brazil)).

## Rules

* Names are **case-sensitive**: `{CompanyName}` works, `{companyname}` does not.
* An unknown variable is shown exactly as typed (for example `{Foo}`). The policy validator reports a warning for it ([Diagnostics CLI](Diagnostics-CLI)).
* The two characters `\n` (backslash, n) in a policy value become a line break.
* Control characters are removed. A rendered text is cut at 4096 characters.
* Policy text limits: titles 200 characters, messages and footer 1024 characters, button texts 40 characters.

## Which policies accept variables

| Policy (registry value) | Where it appears | Default (en-US) |
|---|---|---|
| `NotificationTitle` | Title of the toast and headline of the window, in every stage | Title of the stage (see below) |
| `WindowTitle` | Title bar of the window and taskbar | `ApplicationDisplayName` |
| `InitialMessage` | Message in the Normal stage | See below |
| `WarningMessage` | Message in the Warning stage | See below |
| `CriticalMessage` | Message in the Critical stage | See below |
| `FinalCountdownMessage` | Message in the final countdown | See below |
| `FooterMessage` | Footer of the window | None |
| `RestartNowButtonText` | Restart button | Restart now |
| `SnoozeButtonText` | Postpone button | Postpone {duration}, for example "Postpone 4 hours" |
| `ScheduleButtonText` | Schedule button | Schedule |
| `SupportButtonText` | Support button | Get help |

The stage decides which message is used: Normal uses `InitialMessage`, Warning uses `WarningMessage`, Critical uses `CriticalMessage`, and FinalCountdown uses `FinalCountdownMessage`. The button texts are rendered with the same variables.

## Built-in texts (en-US)

| Stage | Title | Message |
|---|---|---|
| Normal | Restart recommended | Your computer has been running for {UptimeDays} days without a restart. Restart when convenient to finish updates and keep it running well. (In the first two days: "for {UptimeHours} hours".) |
| Warning | Please restart your computer | Your computer needs a restart. Save your work and restart before {Deadline}. |
| Critical (automatic restart) | Restart required | Your computer will restart automatically at {Deadline}. Save your work and restart now to choose the moment yourself. |
| Critical (notification only) | Restart required | Your computer is overdue for a restart. Save your work and restart as soon as possible. |
| FinalCountdown | Your computer will restart soon | Your computer will restart in {Countdown}. Save your work and close your apps now. |

Portuguese (Brazil) built-in texts exist for the same strings and are used when the interface language is Portuguese.

## Examples

Message for the Warning stage:

```text
{UserName}, your computer has been running for {UptimeDays} days.\nPlease restart before {Deadline}. {RemainingSnoozes} postponements left.\nQuestions? Write to {SupportEmail} or call {SupportPhone}.
```

Message for the final countdown:

```text
Restarting in {Countdown}.\nSave your work now. {CompanyName} IT.
```

Footer:

```text
{CompanyName} - {DepartmentName}
```

## Writing the value in Intune and Group Policy

* In the ADMX-backed Intune profile or the Group Policy editor, type the text as a single line. Use `\n` where you want a line break.
* In a `.reg` file or PowerShell, write the backslash literally (`\n`), not a real newline. In a `.reg` file the backslash itself must be escaped (`\\n`).

```powershell
# Lab example: set a warning message through the policy key
$key = 'HKLM:\SOFTWARE\Policies\Jornada365\RebootManager'
if (-not (Test-Path $key)) { New-Item -Path $key -Force | Out-Null }
Set-ItemProperty -Path $key -Name 'WarningMessage' -Value 'Please restart before {Deadline}.\nThank you, {CompanyName} IT.'
```

Production values come from Intune or Group Policy; direct registry writes are for lab tests only ([Testing and simulation](Testing-and-Simulation)).

## Tips

* Keep stage messages short. Users read them in a 560 px wide window ([Notifications](Notifications)).
* Use `{Countdown}` only in the final countdown message: outside a countdown it is empty.
* Preview the result with `RebootManager.Diagnostics.exe preview --stage Warning` before you deploy ([Testing and simulation](Testing-and-Simulation)).
* The `Deadline` and `RemainingTime` values are cycle-based, so they stay correct after the clock or time zone changes.
