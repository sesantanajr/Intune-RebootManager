# References

Sources used for design decisions, checked in December 2026. Where a behavior is **not officially documented**, the
documentation and the code say so and the product falls back to the conservative behavior.

## Microsoft Intune

| Topic | Source | Used for |
|---|---|---|
| Import custom ADMX/ADML (preview) | [Import custom ADMX and ADML administrative templates](https://learn.microsoft.com/en-us/intune/device-configuration/settings-catalog/import-custom-admx-templates) | Limits (20 files, 1 MB each, one ADML per ADMX, en-US only), no `comboBox`, re-upload rules |
| ADMX ingestion paths | [Win32 and Desktop Bridge app ADMX policy ingestion](https://learn.microsoft.com/en-us/windows/client-management/win32-and-centennial-app-policy-configuration) | `SOFTWARE\Policies\<vendor>` is allowed; `System`, `Software\Microsoft` and `Software\Policies\Microsoft` are blocked |
| Win32 apps | [Add, assign and monitor a Win32 app](https://learn.microsoft.com/en-us/intune/app-management/deployment/add-win32) | Detection script rules: exit 0 with STDOUT = detected; STDERR = not detected |
| Win32 troubleshooting | [Troubleshoot Win32 app issues](https://learn.microsoft.com/en-us/intune/app-management/deployment/troubleshoot-win32) | IME log locations |
| Return codes | [win32LobAppReturnCode (Graph)](https://learn.microsoft.com/en-us/graph/api/resources/intune-apps-win32lobappreturncode?view=graph-rest-1.0) | Return code types; the default code list is not documented as a table |
| Intune Management Extension | [Intune Management Extension](https://learn.microsoft.com/en-us/intune/device-management/tools/management-extension-windows) | 32/64-bit host behavior, logs |
| Remediations | [Use Remediations](https://learn.microsoft.com/en-us/intune/device-management/tools/deploy-remediations) | Exit 1 = issue, 2048-character output, SYSTEM context, licensing, no restarts |
| Remediation script samples | [PowerShell scripts for Remediations](https://learn.microsoft.com/en-us/intune/device-management/tools/ref-remediation-scripts) | Script structure |
| Custom compliance | [Custom compliance settings](https://learn.microsoft.com/en-us/intune/device-security/compliance/custom-settings) | Overview, troubleshooting |
| Discovery script | [Custom compliance discovery scripts](https://learn.microsoft.com/en-us/intune/device-security/compliance/create-custom-script) | `ConvertTo-Json -Compress`, 32-bit host by default |
| Compliance JSON | [Custom compliance JSON files](https://learn.microsoft.com/en-us/intune/device-security/compliance/create-custom-json) | `Rules`, operators, data types, `RemediationStrings` (`en_US` required) |
| Script security | [Script security](https://learn.microsoft.com/en-us/intune/configmgr/apps/deploy-use/learn-script-security) | Signing considerations |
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
| `InitiateShutdownW` | [InitiateShutdownW](https://learn.microsoft.com/en-us/windows/win32/api/winreg/nf-winreg-initiateshutdownw) | Restart with `SHUTDOWN_RESTART`, `SHUTDOWN_FORCE_OTHERS`, `SHUTDOWN_INSTALL_UPDATES` |
| `InitiateSystemShutdownExW` | [InitiateSystemShutdownExW](https://learn.microsoft.com/en-us/windows/win32/api/winreg/nf-winreg-initiatesystemshutdownexw) | Considered and not used |
| `AbortSystemShutdown` | [AbortSystemShutdownW](https://learn.microsoft.com/en-us/windows/win32/api/winreg/nf-winreg-abortsystemshutdownw) | Never called: the product never cancels other restarts |
| `shutdown.exe` | [shutdown](https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/shutdown) | Not used |
| `WTSQueryUserToken` | [WTSQueryUserToken](https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/nf-wtsapi32-wtsqueryusertoken) | Starting the agent in a user session (LocalSystem + SE_TCB_NAME) |
| `WTSEnumerateSessionsW` | [WTSEnumerateSessionsW](https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/nf-wtsapi32-wtsenumeratesessionsw) | Session enumeration |
| `WTSGetActiveConsoleSessionId` | [WTSGetActiveConsoleSessionId](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-wtsgetactiveconsolesessionid) | Console session |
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
| Shutdown cause events | [Identify the cause of a shutdown](https://learn.microsoft.com/en-us/troubleshoot/windows-server/system-management-components/identify-cause-of-wmi-shutdown) | Event 1074 (User32), 6008 (EventLog) |
| Kernel-Boot event 27 | [Microsoft Q&A](https://learn.microsoft.com/en-us/answers/questions/635753/(-microsoft-windows-kernel-boot), [TenForums](https://www.tenforums.com/threads/check-if-last-boot-from-hybrid-full-or-hibernate-in-windows-8-and-10.28869/) | **Not officially documented**: boot type 0x1 = Fast Startup, 0x2 = hibernate resume. When absent, a Fast Startup boot is not recognized (conservative) |
| Task Manager uptime and Fast Startup | [Microsoft Q&A](https://learn.microsoft.com/en-us/answers/questions/2563825/up-time-in-the-task-manager-is-incorrect) | Why OS uptime does not reset on shutdown with Fast Startup |
| Pending restart registry keys | [Scripting Guy: determine pending reboot status](https://devblogs.microsoft.com/scripting/determine-pending-reboot-statuspowershell-style-part-1/) | **Convention, not an API contract**: used as heuristics only |

## Notifications

| Topic | Source |
|---|---|
| Desktop toasts from an unpackaged app | [Send a local toast notification from a desktop app](https://learn.microsoft.com/en-us/windows/win32/shell/quickstart-sending-desktop-toast), [Enable desktop toast with an AppUserModelID](https://learn.microsoft.com/en-us/windows/win32/shell/enable-desktop-toast-with-appusermodelid) |
| Toast content | [App notification content](https://learn.microsoft.com/en-us/windows/apps/develop/notifications/app-notifications/app-notifications-content), [image element](https://learn.microsoft.com/en-us/uwp/schemas/tiles/toastschema/element-image) |
| Windows App SDK alternative (not used) | [App notifications quickstart](https://learn.microsoft.com/en-us/windows/apps/develop/notifications/app-notifications/app-notifications-quickstart), [AppNotificationManager.Register](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.windows.appnotifications.appnotificationmanager.register), [Deploy unpackaged apps](https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/deploy-unpackaged-apps) |
| HKCU AppUserModelId registration | [Community Toolkit ToastNotificationManagerCompat](https://github.com/CommunityToolkit/WindowsCommunityToolkit/blob/main/Microsoft.Toolkit.Uwp.Notifications/Toasts/Compat/ToastNotificationManagerCompat.cs) (implementation reference) |

## .NET

| Topic | Source |
|---|---|
| Support policy (.NET 10 LTS) | [.NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core) |
| Deployment, self-contained | [.NET application publishing](https://learn.microsoft.com/en-us/dotnet/core/deploying/) |
| Runtime identifiers | [RID catalog](https://learn.microsoft.com/en-us/dotnet/core/rid-catalog) |
| WPF | [WPF overview](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/overview/) |
