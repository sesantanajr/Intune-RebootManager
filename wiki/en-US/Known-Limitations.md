# Known Limitations

Português (Brasil): [Limitações conhecidas](Limitacoes-Conhecidas)

This page lists what the product does not do, what depends on behavior Microsoft does not document, and what has not been tested. Read it before a rollout so the limits are decisions, not surprises. The source list is [KNOWN_LIMITATIONS.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/KNOWN_LIMITATIONS.md); the notes under each item are mitigations and pointers.

## Summary

| # | Limitation | Area |
|---|---|---|
| 1 | Not tamper-proof against local administrators | Security |
| 2 | Intune ADMX import accepts only the en-US ADML | Deployment |
| 3 | Intune ADMX import is a preview feature | Deployment |
| 4 | Fast Startup detection depends on an undocumented event | Boot detection |
| 5 | The shutdown type comes from localized event text | Boot detection |
| 6 | Meeting detection is a heuristic | Exceptions |
| 7 | Focus assist and Do not disturb are not detectable | Notifications |
| 8 | Toasts need an AppUserModelID | Notifications |
| 9 | Pending restart detection is partly heuristic | Windows Update |
| 10 | Other tools' restarts are never cancelled | Restarts |
| 11 | One cycle per device | Shared devices |
| 12 | No telemetry and no central dashboard | Reporting |
| 13 | Large self-contained package | Packaging |
| 14 | ARM64 is untested | Platform |
| 15 | Windows Server and LTSC 2019 or older are untested | Platform |

## Details

### 1. Not tamper-proof against local administrators

A local administrator can stop or delete the service and change the registry or the files. The product does not hide or protect itself. It reports a stopped or missing service through Remediations and Custom Compliance ([Intune Remediations](Intune-Remediations), [Intune Custom Compliance](Intune-Custom-Compliance)). See [Security model](Security-Model).

### 2. Intune ADMX import accepts only the en-US ADML

The Portuguese (Brazil) ADML works with Group Policy (Central Store or local `PolicyDefinitions`). In Intune the settings appear in English; the end-user interface is still localized by the `Language` policy or the user's display language ([Intune ADMX import](Intune-ADMX-Import), [Group Policy deployment](Group-Policy-Deployment)).

### 3. Intune ADMX import is a preview feature

Re-uploading the same namespace fails while it is in use: delete the old file or use a new namespace version. The 1.0.0 files were imported into a real tenant on 2026-12-12, but Microsoft can change the preview feature: test the import in a pilot tenant or group.

### 4. Fast Startup detection depends on Kernel-Boot event 27

Microsoft does not officially document this event. When it is missing or unreadable, a Fast Startup boot is not recognized as a restart, which is the conservative outcome: the cycle continues ([Boot detection and Fast Startup](Boot-Detection-and-Fast-Startup)).

### 5. The shutdown type comes from the text of event 1074

The text is localized. A word list covers English, Portuguese, Spanish, German, French, Italian and Dutch. An unknown cause is accepted as a full boot, because a new kernel session really started.

### 6. Meeting detection is a heuristic

A known meeting application (Teams, Zoom, Webex) currently using the microphone counts as a meeting. Other applications, or a meeting without microphone use, are not detected. No content, title, audio or video is read ([Exceptions and deferrals](Exceptions-and-Deferrals), [Privacy](Privacy)).

### 7. Focus assist and Do not disturb are not detectable

Desktop apps cannot detect them. Toasts are then delivered silently to the notification center. With the default `ToastWithDialogFallback` mode the dialog is not shown in that case, because Windows reports the toast as delivered. If you must be sure that users see a window, use `DialogOnly` or `ToastAndDialog` ([Notifications](Notifications)). The final countdown uses the window by default.

### 8. Toasts need an AppUserModelID

The service creates a Start menu shortcut and the agent registers the ID under HKCU. If both fail, the toast fails and the dialog fallback is used. Elevated processes cannot show toasts; the agent is never elevated ([Registry reference](Registry-Reference)).

### 9. Pending restart detection is partly heuristic

`Microsoft.Update.SystemInfo.RebootRequired` is official. The `RebootRequired` and `RebootPending` registry keys and the `PendingFileRenameOperations` value are conventions that Windows components use; they are not a documented contract ([Windows Update integration](Windows-Update-Integration)).

### 10. Windows Update, Intune and Configuration Manager restarts are never cancelled

They may restart the device before the Reboot Manager deadline. That restart counts as a valid boot and starts a new cycle.

### 11. One cycle per device

On shared devices every signed-in user sees the same cycle (or only the console user, by policy) ([Shared and multi-user devices](Shared-and-Multi-User-Devices)).

### 12. No telemetry and no central dashboard

Reporting is local (registry status, logs, Event Log) and through Intune Remediations and Custom Compliance ([Status and reporting](Status-and-Reporting)).

### 13. Self-contained publish size

About 183 MB for win-x64 (measured on the 1.0.0 package; 78 MB as a zip), because the .NET and WPF runtimes are included ([Building from source](Building-from-Source)).

### 14. ARM64

ARM64 builds are produced by the release workflow but have not been tested on ARM64 hardware.

### 15. Windows Server and Windows 10 LTSC 2019 or older

They are not tested. The supported target is Windows 10 22H2 and Windows 11 ([Requirements](Requirements)). The supported-on text inside the ADMX mentions Windows 10 version 1809 or later and Windows Server 2019 or later; the platforms the project targets are Windows 10 22H2 and Windows 11 (automated tests run on Windows Server 2025 in CI; see [VALIDATION.md](https://github.com/sesantanajr/Intune-RebootManager/blob/main/VALIDATION.md)).

## Related behavior that is by design

* A restart the user schedules or requests is not deferred by exceptions or the calendar.
* Exceptions are limited by a per-cycle budget so they cannot postpone a restart forever.
* An invalid policy blocks automatic restarts, even if the last-known-good policy would have allowed one.
* Remediations never restart a device.

## Reporting a gap

Open an issue in the [repository](https://github.com/sesantanajr/Intune-RebootManager/issues) with your Windows build, the behavior you saw and the relevant log lines. Security issues go through GitHub Security Advisories, not public issues ([Security model](Security-Model)).
