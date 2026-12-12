# Policy Reference

Português (Brasil): [Referência de políticas](Referencia-de-Politicas)

This page summarizes every ADMX policy of Intune Reboot Manager: the policy name as shown in the Intune or Group Policy editor, the registry value it writes, its type, the default that applies when the policy is not configured, and the accepted range. The complete generated reference, with the description, dependencies and operational impact of each policy, is [docs/en-US/POLICY-REFERENCE.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/en-US/POLICY-REFERENCE.md).

## How to read this page

* **101 policies** in 13 categories write **114 registry values** under `HKLM\SOFTWARE\Policies\Jornada365\RebootManager`. Every policy is a computer policy (class Machine).
* A policy that is not configured leaves its registry value absent. The product then uses the default listed here.
* A value with the wrong type or outside its range makes the whole policy **invalid**: the service keeps the last-known-good policy and never restarts a device automatically until the policy is fixed (see [Troubleshooting](Troubleshooting)).
* Numbers stored as `REG_SZ` are accepted and normalized; unknown values are ignored with a warning.
* Defaults only audit. An automatic restart needs three explicit settings together: `ManagementMode = 2` (Enforce), `MandatoryRestart = 1` and `AuditMode = 0` (see [Restart modes](Restart-Modes)).
* Registry locations are described in [Registry reference](Registry-Reference). Ready-made combinations of values are in [Reference profiles](Reference-Profiles).

## Categories

| Category | Policies | Registry values |
|---|---|---|
| [General Settings](#general-settings) | 6 | 6 |
| [Uptime Management](#uptime-management) | 6 | 6 |
| [Restart Enforcement](#restart-enforcement) | 10 | 10 |
| [Progressive Snooze](#progressive-snooze) | 8 | 9 |
| [Notifications](#notifications) | 9 | 9 |
| [Corporate Branding](#corporate-branding) | 15 | 19 |
| [Custom Messages](#custom-messages) | 10 | 11 |
| [Scheduling](#scheduling) | 8 | 9 |
| [Exceptions](#exceptions) | 11 | 11 |
| [User Experience](#user-experience) | 3 | 8 |
| [Windows Update Integration](#windows-update-integration) | 5 | 5 |
| [Logging and Diagnostics](#logging-and-diagnostics) | 7 | 7 |
| [Advanced Settings](#advanced-settings) | 3 | 4 |

## General Settings

| Policy | Registry value | Type | Default | Range |
|---|---|---|---|---|
| Enable Reboot Manager | `Enabled` | REG_DWORD | Enabled (1) | 0-1 |
| Enable Audit Mode | `AuditMode` | REG_DWORD | Enabled (1) | 0-1 |
| Select Management Mode | `ManagementMode` | REG_DWORD | Notify only (no automatic restart) (1) | 0 = AuditOnly, 1 = NotifyOnly, 2 = Enforce |
| Configure Policy Evaluation Interval | `EvaluationIntervalMinutes` | REG_DWORD | 15 | 5-240 |
| Configure Application Language | `Language` | REG_DWORD | Automatic (user display language) (0) | 0 = Auto, 1 = EnUs, 2 = PtBr |
| Configure Boot Validation Mode | `BootValidationMode` | REG_DWORD | Full boot only (new kernel session) (0) | 0 = FullBootOnly, 1 = RestartOrFullShutdown, 2 = RestartOrShutdown |

## Uptime Management

| Policy | Registry value | Type | Default | Range |
|---|---|---|---|---|
| Configure Maximum Uptime | `MaximumUptimeHours` | REG_DWORD | 168 | 4-8760 |
| Configure Initial Warning Threshold | `WarningThresholdHours` | REG_DWORD | 120 | 1-8760 |
| Configure Uptime Calculation | `UptimeCalculation` | REG_DWORD | Include sleep and hibernation (0) | 0 = IncludeSleep, 1 = ExcludeSleep |
| Accept Full Shutdown | `AcceptFullShutdown` | REG_DWORD | Enabled (1) | 0-1 |
| Accept Hybrid Shutdown | `AcceptHybridShutdown` | REG_DWORD | Disabled (0) | 0-1 |
| Configure First Installation Grace Period | `FirstInstallGraceHours` | REG_DWORD | 24 | 0-720 |

## Restart Enforcement

| Policy | Registry value | Type | Default | Range |
|---|---|---|---|---|
| Enable Mandatory Restart | `MandatoryRestart` | REG_DWORD | Disabled (0) | 0-1 |
| Configure Restart Deadline | `MinimumNoticeHours` | REG_DWORD | 4 | 0-168 |
| Configure Final Countdown | `FinalCountdownMinutes` | REG_DWORD | 15 | 5-240 |
| Configure Restart Behavior | `RestartBehavior` | REG_DWORD | Mandatory (retry, apps may block) (1) | 0 = Graceful, 1 = Mandatory, 2 = ForceAppsAfterCountdown |
| Configure Behavior When No User Is Logged On | `NoUserBehavior` | REG_DWORD | Restart at the deadline (0) | 0 = RestartAtDeadline, 1 = WaitForUser |
| Configure Overdue Device Behavior | `OverdueBehavior` | REG_DWORD | Minimum notice with remaining snoozes (0) | 0 = GraceThenCountdown, 1 = FinalCountdownAfterGrace |
| Configure Post-Resume Grace Period | `PostResumeGraceMinutes` | REG_DWORD | 30 | 5-1440 |
| Configure Post-Logon Grace Period | `PostLogonGraceMinutes` | REG_DWORD | 30 | 5-1440 |
| Configure Restart Retry Limit | `RestartRetryLimit` | REG_DWORD | 3 | 0-10 |
| Configure Restart Failure Cooldown | `RestartRetryCooldownMinutes` | REG_DWORD | 30 | 5-1440 |

## Progressive Snooze

| Policy | Registry value | Type | Default | Range |
|---|---|---|---|---|
| Enable Snooze | `SnoozeEnabled` | REG_DWORD | Enabled (1) | 0-1 |
| Configure Snooze Strategy | `SnoozeStrategy` | REG_DWORD | Progressive (0) | 0 = Progressive, 1 = Fixed, 2 = DeadlineOnly, 3 = NoSnooze, 4 = AuditOnly |
| Configure Snooze Sequence | `SnoozeSequence` | REG_SZ | "480,240,120,60,30" | up to 200 characters |
| Configure Maximum Snoozes | `MaximumSnoozes` | REG_DWORD | 5 | 0-20 |
| Configure Minimum Snooze Duration | `MinimumSnoozeMinutes` | REG_DWORD | 15 | 5-240 |
| Allow User Selected Snooze | `AllowUserSelectedSnooze` | REG_DWORD | Disabled (0) | 0-1 |
| Configure Ignored Notification Behavior | `IgnoredNotificationBehavior` | REG_DWORD | Remind again (no snooze consumed) (0) | 0 = RemindAgain, 1 = ConsumeSnooze |
|  | `IgnoredNotificationTimeoutMinutes` | REG_DWORD | 10 | 1-240 |
| Configure Notification Repeat Interval | `NotificationRepeatMinutes` | REG_DWORD | 30 | 5-1440 |

## Notifications

| Policy | Registry value | Type | Default | Range |
|---|---|---|---|---|
| Configure Notification Mode | `NotificationMode` | REG_DWORD | Toast with dialog fallback (3) | 0 = ToastOnly, 1 = DialogOnly, 2 = ToastAndDialog, 3 = ToastWithDialogFallback |
| Enable Toast Notifications | `ToastEnabled` | REG_DWORD | Enabled (1) | 0-1 |
| Enable WPF Notifications | `DialogEnabled` | REG_DWORD | Enabled (1) | 0-1 |
| Configure Toast Fallback | `ToastFallback` | REG_DWORD | When it fails or notifications are disabled (2) | 0 = None, 1 = OnFailure, 2 = OnFailureOrDisabled |
| Configure Notification Position | `DialogPosition` | REG_DWORD | Center (0) | 0 = Center, 1 = BottomRight, 2 = TopRight |
| Configure Notification Sound | `NotificationSound` | REG_DWORD | Default (0) | 0 = Default, 1 = Silent, 2 = Alarm |
| Configure Notification Priority | `NotificationPriority` | REG_DWORD | High (1) | 0 = Normal, 1 = High, 2 = Urgent |
| Configure Window Behavior | `WindowCloseBehavior` | REG_DWORD | Close and remind later (0) | 0 = CloseAndRemind, 1 = MinimizeToTray |
| Configure Final Countdown Visibility | `FinalCountdownVisibility` | REG_DWORD | Allow minimize (1) | 0 = AlwaysVisible, 1 = AllowMinimize, 2 = AllowCloseAndReopen |

## Corporate Branding

| Policy | Registry value | Type | Default | Range |
|---|---|---|---|---|
| Configure Company Name | `CompanyName` | REG_SZ | empty (built-in text or image) | up to 100 characters |
| Configure Department Name | `DepartmentName` | REG_SZ | empty (built-in text or image) | up to 100 characters |
| Configure Application Display Name | `ApplicationDisplayName` | REG_SZ | "Reboot Manager" | up to 64 characters |
| Configure Company Logo | `LogoPath` | REG_SZ | empty (built-in text or image) | up to 1024 characters |
| Configure Corporate Banner | `BannerPath` | REG_SZ | empty (built-in text or image) | up to 1024 characters |
| Configure Notification Icon | `NotificationIconPath` | REG_SZ | empty (built-in text or image) | up to 1024 characters |
| Configure Primary Color | `PrimaryColor` | REG_SZ | "#0F6CBD" | up to 7 characters |
| Configure Secondary Color | `SecondaryColor` | REG_SZ | "#0A3D73" | up to 7 characters |
| Configure Status Colors | `WarningColor` | REG_SZ | "#F7B500" | up to 7 characters |
|  | `CriticalColor` | REG_SZ | "#C42B1C" | up to 7 characters |
| Configure Theme | `ThemeMode` | REG_DWORD | System (0) | 0 = System, 1 = Light, 2 = Dark |
| Configure Corporate Support URL | `SupportUrl` | REG_SZ | empty (built-in text or image) | up to 512 characters |
| Configure Support Email | `SupportEmail` | REG_SZ | empty (built-in text or image) | up to 254 characters |
| Configure Support Phone | `SupportPhone` | REG_SZ | empty (built-in text or image) | up to 40 characters |
| Configure Remote Branding Resources | `AllowRemoteBranding` | REG_DWORD | Disabled (0) | 0-1 |
|  | `AllowedBrandingHosts` | REG_SZ | empty (built-in text or image) | up to 512 characters |
| Configure Branding Resource Hash | `LogoSha256` | REG_SZ | empty (built-in text or image) | up to 64 characters |
|  | `BannerSha256` | REG_SZ | empty (built-in text or image) | up to 64 characters |
|  | `IconSha256` | REG_SZ | empty (built-in text or image) | up to 64 characters |

## Custom Messages

| Policy | Registry value | Type | Default | Range |
|---|---|---|---|---|
| Configure Notification Title | `NotificationTitle` | REG_SZ | empty (built-in text or image) | up to 200 characters |
|  | `WindowTitle` | REG_SZ | empty (built-in text or image) | up to 200 characters |
| Configure Initial Message | `InitialMessage` | REG_SZ | empty (built-in text or image) | up to 1024 characters |
| Configure Warning Message | `WarningMessage` | REG_SZ | empty (built-in text or image) | up to 1024 characters |
| Configure Critical Message | `CriticalMessage` | REG_SZ | empty (built-in text or image) | up to 1024 characters |
| Configure Final Countdown Message | `FinalCountdownMessage` | REG_SZ | empty (built-in text or image) | up to 1024 characters |
| Configure Footer | `FooterMessage` | REG_SZ | empty (built-in text or image) | up to 1024 characters |
| Configure Restart Button Text | `RestartNowButtonText` | REG_SZ | empty (built-in text or image) | up to 40 characters |
| Configure Snooze Button Text | `SnoozeButtonText` | REG_SZ | empty (built-in text or image) | up to 40 characters |
| Configure Scheduling Button Text | `ScheduleButtonText` | REG_SZ | empty (built-in text or image) | up to 40 characters |
| Configure Support Button Text | `SupportButtonText` | REG_SZ | empty (built-in text or image) | up to 40 characters |

## Scheduling

| Policy | Registry value | Type | Default | Range |
|---|---|---|---|---|
| Enable Maintenance Windows | `MaintenanceWindowEnabled` | REG_DWORD | Disabled (0) | 0-1 |
| Configure Allowed Days | `AllowedDays` | REG_SZ | "Mon,Tue,Wed,Thu,Fri,Sat,Sun" | up to 40 characters |
| Configure Allowed Start Time | `MaintenanceStartTime` | REG_SZ | "22:00" | up to 5 characters |
| Configure Allowed End Time | `MaintenanceEndTime` | REG_SZ | "05:00" | up to 5 characters |
| Configure Active Hours | `ActiveHoursStart` | REG_DWORD | 8 | 0-23 |
|  | `ActiveHoursEnd` | REG_DWORD | 17 | 0-23 |
| Allow User Scheduled Restart | `AllowUserScheduledRestart` | REG_DWORD | Enabled (1) | 0-1 |
| Configure Deadline Precedence | `DeadlinePrecedence` | REG_DWORD | The deadline wins (0) | 0 = DeadlineWins, 1 = WindowsAndExceptionsFirst |
| Configure Weekend Behavior | `WeekendBehavior` | REG_DWORD | Normal (0) | 0 = Normal, 1 = PauseReminders |

## Exceptions

| Policy | Registry value | Type | Default | Range |
|---|---|---|---|---|
| Defer During Presentation | `DeferDuringPresentation` | REG_DWORD | Enabled (1) | 0-1 |
| Defer During Full Screen Applications | `DeferDuringFullScreen` | REG_DWORD | Disabled (0) | 0-1 |
| Defer During Active Meetings | `DeferDuringMeetings` | REG_DWORD | Enabled (1) | 0-1 |
| Defer During Remote Desktop Sessions | `DeferDuringRdp` | REG_DWORD | Disabled (0) | 0-1 |
| Defer When Running On Battery | `DeferOnBattery` | REG_DWORD | Disabled (0) | 0-1 |
| Configure Minimum Battery Level | `MinimumBatteryPercent` | REG_DWORD | 20 | 0-100 |
| Defer During Critical Applications | `DeferDuringCriticalApps` | REG_DWORD | Disabled (0) | 0-1 |
| Configure Process Exclusion List | `CriticalProcesses` | REG_SZ | empty (built-in text or image) | up to 1024 characters |
| Configure Maximum Exception Duration | `MaximumExceptionMinutes` | REG_DWORD | 120 | 0-1440 |
| Configure Locked Session Behavior | `LockedSessionBehavior` | REG_DWORD | Defer while locked (1) | 0 = ContinueCountdown, 1 = DeferWhileLocked |
| Configure Shared Device Behavior | `SharedDeviceBehavior` | REG_DWORD | Notify all sessions (0) | 0 = NotifyAllSessions, 1 = NotifyConsoleOnly, 2 = DeferWhileMultipleUsers |

## User Experience

| Policy | Registry value | Type | Default | Range |
|---|---|---|---|---|
| Configure Dialog Content | `ShowCompanyName` | REG_DWORD | Enabled (1) | 0-1 |
|  | `ShowUptime` | REG_DWORD | Enabled (1) | 0-1 |
|  | `ShowDeadline` | REG_DWORD | Enabled (1) | 0-1 |
|  | `ShowRemainingSnoozes` | REG_DWORD | Enabled (1) | 0-1 |
|  | `ShowSupportLink` | REG_DWORD | Enabled (1) | 0-1 |
|  | `ShowProgressBar` | REG_DWORD | Enabled (1) | 0-1 |
| Require Restart Now Confirmation | `ConfirmRestartNow` | REG_DWORD | Enabled (1) | 0-1 |
| Restore Notification Agent Automatically | `UiAutoRestore` | REG_DWORD | Enabled (1) | 0-1 |

## Windows Update Integration

| Policy | Registry value | Type | Default | Range |
|---|---|---|---|---|
| Detect Windows Update Pending Restart | `DetectPendingRestart` | REG_DWORD | Enabled (1) | 0-1 |
| Coordinate With Existing Restart Requests | `CoordinateRestartRequests` | REG_DWORD | Enabled (1) | 0-1 |
| Configure Pending Restart Notification | `PendingRestartNotification` | REG_DWORD | Keep the uptime cycle (0) | 0 = KeepUptimeCycle, 1 = AdvanceCycle |
| Configure Pending Restart Deadline | `PendingRestartDeadlineHours` | REG_DWORD | 72 | 1-720 |
| Prevent Duplicate Restart Notifications | `PreventDuplicateNotifications` | REG_DWORD | Enabled (1) | 0-1 |

## Logging and Diagnostics

| Policy | Registry value | Type | Default | Range |
|---|---|---|---|---|
| Configure Log Level | `LogLevel` | REG_DWORD | Information (2) | 0 = Error, 1 = Warning, 2 = Information, 3 = Verbose |
| Configure Log Location | `LogLocation` | REG_DWORD | Intune logs folder with fallback (0) | 0 = IntuneLogsWithFallback, 1 = ProductFolder |
| Configure Log Retention | `LogRetentionDays` | REG_DWORD | 30 | 1-365 |
| Configure Maximum Log Size | `MaxLogSizeMB` | REG_DWORD | 5 | 1-100 |
| Enable Windows Event Logging | `EventLogEnabled` | REG_DWORD | Enabled (1) | 0-1 |
| Enable Diagnostic Mode | `DiagnosticMode` | REG_DWORD | Disabled (0) | 0-1 |
| Enable Local Compliance Reporting | `ComplianceReporting` | REG_DWORD | Enabled (1) | 0-1 |

## Advanced Settings

| Policy | Registry value | Type | Default | Range |
|---|---|---|---|---|
| Configure Visual Stage Thresholds | `WarningStageHours` | REG_DWORD | 24 | 1-168 |
|  | `CriticalStageHours` | REG_DWORD | 4 | 1-48 |
| Configure Boot Time Tolerance | `BootTimeToleranceSeconds` | REG_DWORD | 120 | 30-900 |
| Configure IPC Rate Limit | `IpcMaxRequestsPerMinute` | REG_DWORD | 60 | 10-600 |

## Related pages

* [Intune ADMX import](Intune-ADMX-Import) and [Group Policy deployment](Group-Policy-Deployment): how the policies reach the device.
* [Snooze strategies](Snooze-Strategies), [Deadlines and final countdown](Deadlines-and-Final-Countdown), [Exceptions and deferrals](Exceptions-and-Deferrals), [Maintenance windows](Maintenance-Windows), [Notifications](Notifications), [Branding](Branding): what each group of policies does.
* [Message variables](Message-Variables): the 15 variables accepted by the message policies.
