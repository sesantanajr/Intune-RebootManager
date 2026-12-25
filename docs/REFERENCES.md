# References

Sources used for design decisions, checked in December 2026. Where a behavior is **not officially documented**, the
documentation and the code say so and the product falls back to the conservative behavior.

## Microsoft Intune

| Topic | Source | Used for |
|---|---|---|
| Import custom ADMX/ADML (preview) | [Import custom ADMX and ADML administrative templates](https://learn.microsoft.com/en-us/intune/device-configuration/settings-catalog/import-custom-admx-templates) | Limits (20 files, 1 MB each, one ADML per ADMX, en-US only), no `comboBox`, re-upload rules |
| ADMX ingestion paths | [Win32 and Desktop Bridge app ADMX policy ingestion](https://learn.microsoft.com/en-us/windows/client-management/win32-and-centennial-app-policy-configuration) | `SOFTWARE\Policies\<vendor>` is allowed; `System`, `Software\Microsoft` and `Software\Policies\Microsoft` are blocked |
| Win32 apps | [Add, assign and monitor a Win32 app](https://learn.microsoft.com/en-us/intune/app-management/deployment/add-win32) | Detection script rules: exit 0 with STDOUT = detected; STDERR = not detected |
| Upgrade of a Win32 app | [Win32 app supersedence](https://learn.microsoft.com/en-us/intune/app-management/deployment/configure-win32-supersedence) | Update in place with *Uninstall previous version* = No |
| Win32 troubleshooting | [Troubleshoot Win32 app issues](https://learn.microsoft.com/en-us/intune/app-management/deployment/troubleshoot-win32) | IME log locations |
| Return codes | [win32LobAppReturnCode (Graph)](https://learn.microsoft.com/en-us/graph/api/resources/intune-apps-win32lobappreturncode?view=graph-rest-1.0) | Return code types; the default code list is not documented as a table |
| Intune Management Extension | [Intune Management Extension](https://learn.microsoft.com/en-us/intune/device-management/tools/management-extension-windows) | 32/64-bit host behavior, logs |
| Remediations | [Use Remediations](https://learn.microsoft.com/en-us/intune/device-management/tools/deploy-remediations) | Exit 1 = issue, 2048-character output, SYSTEM context, licensing, no restarts |
| Remediation script samples | [PowerShell scripts for Remediations](https://learn.microsoft.com/en-us/intune/device-management/tools/ref-remediation-scripts) | Script structure |
| Custom compliance | [Custom compliance settings](https://learn.microsoft.com/en-us/intune/device-security/compliance/custom-settings) | Overview, troubleshooting |
| Discovery script | [Custom compliance discovery scripts](https://learn.microsoft.com/en-us/intune/device-security/compliance/create-custom-script) | `ConvertTo-Json -Compress`, 32-bit host by default |
| Compliance JSON | [Custom compliance JSON files](https://learn.microsoft.com/en-us/intune/device-security/compliance/create-custom-json) | `Rules`, operators, data types, `RemediationStrings` (`en_US` required) |
| Script security | [Script security](https://learn.microsoft.com/en-us/intune/configmgr/apps/deploy-use/learn-script-security) | Signing considerations |
| Restricted PowerShell | [Language modes](https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.core/about/about_language_modes) | The scripts for detection, health and compliance only use what the Constrained Language Mode allows |
| Collect diagnostics | [Collect diagnostics from an Intune managed device](https://learn.microsoft.com/en-us/intune/device-management/actions/collect-diagnostics) | The log folder of the management extension is part of the package that Intune collects |
| Device health scripts (Graph) | [deviceHealthScript](https://learn.microsoft.com/en-us/graph/api/resources/intune-devices-devicehealthscript?view=graph-rest-beta) | Run as SYSTEM / 64-bit settings |

## Group Policy

| Topic | Source |
|---|---|
| Central Store | [Create and manage the Central Store](https://learn.microsoft.com/en-us/troubleshoot/windows-client/group-policy/create-and-manage-central-store) |

## Windows APIs

| API | Source | Used for |
|---|---|---|
| `GetTickCount64` | [GetTickCount64](https://learn.microsoft.com/en-us/windows/win32/api/sysinfoapi/nf-sysinfoapi-gettickcount64) | Biased clock (includes sleep) |
| `QueryUnbiasedInterruptTime` | [QueryUnbiasedInterruptTime](https://learn.microsoft.com/en-us/windows/win32/api/realtimeapiset/nf-realtimeapiset-queryunbiasedinterrupttime), [Interrupt time](https://learn.microsoft.com/en-us/windows/win32/sysinfo/interrupt-time) | Unbiased clock (excludes sleep) |
| `InitiateShutdownW` | [InitiateShutdownW](https://learn.microsoft.com/en-us/windows/win32/api/winreg/nf-winreg-initiateshutdownw) | Every restart. `SHUTDOWN_FORCE_OTHERS` only for a forced restart: without it Windows refuses the call with error 1191 while somebody other than the caller is signed in. That is why the service calls it with the identity of the signed-in user. `SHUTDOWN_FORCE_SELF`, `SHUTDOWN_RESTARTAPPS`, `SHUTDOWN_INSTALL_UPDATES`; `SHUTDOWN_GRACE_OVERRIDE` to take the place of a shutdown that somebody else scheduled; errors 87, 1115 and 1190 |
| `InitiateSystemShutdownExW` | [InitiateSystemShutdownExW](https://learn.microsoft.com/en-us/windows/win32/api/winreg/nf-winreg-initiatesystemshutdownexw) | Second choice, when Windows refuses the first call, for example because several people are signed in. Works for a service, has no option for updates or for opening apps again |
| Answers of Windows to a restart request | [System error codes 1000 to 1299](https://learn.microsoft.com/en-us/windows/win32/debug/system-error-codes--1000-1299-) | 1115 a restart is under way, 1190 another one is scheduled (measured: the service gets this answer, the only signed-in user does not), 1191 somebody else is signed in |
| `RegisterApplicationRestart` | [RegisterApplicationRestart](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-registerapplicationrestart) | Which apps `ReopenAppsAfterRestart` can bring back |
| `AbortSystemShutdown` | [AbortSystemShutdownW](https://learn.microsoft.com/en-us/windows/win32/api/winreg/nf-winreg-abortsystemshutdownw) | Never called: the product never cancels other restarts |
| `shutdown.exe` | [shutdown](https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/shutdown) | Not used |
| `WTSQueryUserToken` | [WTSQueryUserToken](https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/nf-wtsapi32-wtsqueryusertoken) | Starting the agent in a user session (LocalSystem + SE_TCB_NAME) |
| `WTSEnumerateSessionsW` | [WTSEnumerateSessionsW](https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/nf-wtsapi32-wtsenumeratesessionsw) | Session enumeration |
| `WTSGetActiveConsoleSessionId` | [WTSGetActiveConsoleSessionId](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-wtsgetactiveconsolesessionid) | Console session |
| `WTSSendMessageW` | [WTSSendMessageW](https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/nf-wtsapi32-wtssendmessagew) | Message of Windows when no agent answers during a final countdown |
| `DisconnectNamedPipe` | [DisconnectNamedPipe](https://learn.microsoft.com/en-us/windows/win32/api/namedpipeapi/nf-namedpipeapi-disconnectnamedpipe) | A pipe instance is used again after its client has gone, so the name of the pipe is never free |
| Named pipe client identity | [GetNamedPipeClientProcessId](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-getnamedpipeclientprocessid), [GetNamedPipeClientSessionId](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-getnamedpipeclientsessionid) | IPC caller identity |
| Interactive services | [Interactive Services](https://learn.microsoft.com/en-us/windows/win32/services/interactive-services) | Why the UI never runs in session 0 |
| `SHQueryUserNotificationState` | [SHQueryUserNotificationState](https://learn.microsoft.com/en-us/windows/desktop/api/shellapi/nf-shellapi-shqueryusernotificationstate), [QUERY_USER_NOTIFICATION_STATE](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/ne-shellapi-query_user_notification_state) | Presentation and full-screen detection |
| Windows Update Agent | [ISystemInformation](https://learn.microsoft.com/en-us/windows/win32/api/wuapi/nn-wuapi-isysteminformation), [get_RebootRequired](https://learn.microsoft.com/en-us/windows/win32/api/wuapi/nf-wuapi-isysteminformation-get_rebootrequired) | Official pending-restart signal |
| Win32_OperatingSystem | [Win32_OperatingSystem](https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-operatingsystem) | `LastBootUpTime` fallback in scripts |

## Boot, shutdown and Fast Startup

| Topic | Source | Note |
|---|---|---|
| Fast Startup vs hibernation | [Distinguishing Fast Startup from wake-from-hibernation](https://learn.microsoft.com/en-us/windows-hardware/drivers/kernel/distinguishing-fast-startup-from-wake-from-hibernation) | Fast Startup is a hibernated kernel session |
| Startup and shutdown | [Delivering a great startup and shutdown experience](https://learn.microsoft.com/en-us/windows-hardware/test/weg/delivering-a-great-startup-and-shutdown-experience) | Shutdown vs restart behavior |
| Fast Startup troubleshooting | [Fast Startup causes hibernation/shutdown failures](https://learn.microsoft.com/en-us/troubleshoot/windows-client/setup-upgrade-and-drivers/fast-startup-causes-system-hibernation-shutdown-fail) | Background |
| Shutdown cause events | [Troubleshoot unexpected reboots using system event logs](https://learn.microsoft.com/en-us/troubleshoot/windows-server/performance/troubleshoot-unexpected-reboots-system-event-logs), [Event ID 41](https://learn.microsoft.com/en-us/troubleshoot/windows-client/performance/event-id-41-restart), [Identify the cause of a shutdown](https://learn.microsoft.com/en-us/troubleshoot/windows-server/system-management-components/identify-cause-of-wmi-shutdown) | 41 (Kernel-Power) and 6008 (EventLog) = unexpected; 1074 (User32) = requested, with a text in the language of Windows |
| Kernel-Power event 109 | [POWER_ACTION](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ne-winnt-power_action) | The event itself is **not officially documented**. Its number for the action follows `POWER_ACTION` (5 = restart, 4 and 6 = shutdown), checked in the logs of Windows 11 and Windows Server. When it is missing, the text of 1074 decides |
| Kernel-Boot event 27 | [Microsoft Q&A](https://learn.microsoft.com/en-us/answers/questions/635753/microsoft-windows-kernel-boot-event-id-27-disappea), [TenForums](https://www.tenforums.com/threads/check-if-last-boot-from-hybrid-full-or-hibernate-in-windows-8-and-10.28869/) | **Not officially documented**: boot type 0x1 = Fast Startup, 0x2 = hibernate resume. When absent, a Fast Startup boot is not recognized (conservative) |
| Modern Standby | [Prepare software for modern standby](https://learn.microsoft.com/en-us/windows-hardware/design/device-experiences/prepare-software-for-modern-standby), [Desktop Activity Moderator](https://learn.microsoft.com/en-us/windows/win32/w8cookbook/desktop-activity-moderator) | Services get at most one second in thirty, from Windows 11 version 24H2 possibly none; programs of the user are paused. Reason for [limitation 5](../KNOWN_LIMITATIONS.md) |
| Task Manager uptime and Fast Startup | [Microsoft Q&A](https://learn.microsoft.com/en-us/answers/questions/2563825/up-time-in-the-task-manager-is-incorrect) | Why OS uptime does not reset on shutdown with Fast Startup |
| Pending restart registry keys | [Scripting Guy: determine pending reboot status](https://devblogs.microsoft.com/scripting/determine-pending-reboot-statuspowershell-style-part-1/) | **Convention, not an API contract**: used as heuristics only |

## Notifications

| Topic | Source |
|---|---|
| Desktop toasts from an unpackaged app | [Send a local toast notification from a desktop app](https://learn.microsoft.com/en-us/windows/win32/shell/quickstart-sending-desktop-toast), [Enable desktop toast with an AppUserModelID](https://learn.microsoft.com/en-us/windows/win32/shell/enable-desktop-toast-with-appusermodelid) |
| Toast content | [App notification content](https://learn.microsoft.com/en-us/windows/apps/develop/notifications/app-notifications/app-notifications-content), [image element](https://learn.microsoft.com/en-us/uwp/schemas/tiles/toastschema/element-image) |
| Scenarios `reminder` and `urgent` | [toast element](https://learn.microsoft.com/en-us/uwp/schemas/tiles/toastschema/element-toast): `reminder` stays until the user acts, `urgent` needs Windows 11 version 22H2 and can be shown during Do not disturb |
| Windows App SDK alternative (not used) | [App notifications quickstart](https://learn.microsoft.com/en-us/windows/apps/develop/notifications/app-notifications/app-notifications-quickstart), [AppNotificationManager.Register](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.windows.appnotifications.appnotificationmanager.register), [Deploy unpackaged apps](https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/deploy-unpackaged-apps) |
| HKCU AppUserModelId registration | [Community Toolkit ToastNotificationManagerCompat](https://github.com/CommunityToolkit/WindowsCommunityToolkit/blob/main/Microsoft.Toolkit.Uwp.Notifications/Toasts/Compat/ToastNotificationManagerCompat.cs) (implementation reference) |

## .NET Framework

Why version 2.0 uses the runtime that is part of Windows: [ADR 0001](adr/0001-runtime.md).

| Topic | Source |
|---|---|
| Which version Windows brings | [Versions and dependencies](https://learn.microsoft.com/en-us/dotnet/framework/install/versions-and-dependencies), [System requirements](https://learn.microsoft.com/en-us/dotnet/framework/get-started/system-requirements), [Install on Windows and Windows Server](https://learn.microsoft.com/en-us/dotnet/framework/install/on-windows-and-server): 4.7.2 in Windows 10 version 1809, 4.8 from version 1903, 4.8.1 from Windows 11 version 22H2 |
| Support | [Lifecycle FAQ](https://learn.microsoft.com/en-us/lifecycle/faq/dotnet-framework), [Support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-framework): a component of Windows, with the support of Windows |
| ARM64 | [Application manifests, `supportedArchitectures`](https://learn.microsoft.com/en-us/windows/win32/sbscs/application-manifests#supportedarchitectures) (native from Windows 11 version 24H2, otherwise x64 emulation), [.NET Framework 4.8.1](https://learn.microsoft.com/en-us/dotnet/framework/whats-new/#introducing-net-framework-481) |
| WPF | [WPF overview](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/overview/) |
