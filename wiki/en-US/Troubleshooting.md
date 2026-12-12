# Troubleshooting

Português (Brasil): [Solução de problemas](Solucao-de-Problemas)

Most problems fall into a few groups: the product is not running, the policy is not what you expect, users see nothing, or the device did not restart (or restarted unexpectedly). This page gives a short first-checks list, then symptom tables with causes drawn from how the product works. Every check is read-only unless stated.

## First checks

```powershell
cd 'C:\Program Files\Jornada365\RebootManager\Scripts'
.\Get-Status.ps1                # service, state, mode, stage, deadline, compliance
.\Test-Configuration.ps1        # validate the policy: exit 0 valid, 1 invalid
.\Get-Configuration.ps1 -Effective
Get-Content 'C:\ProgramData\Microsoft\IntuneManagementExtension\Logs\J365-RebootManager-Service.log' -Tail 40
```

If the log is not in the IME folder, it is in `C:\ProgramData\Jornada365\RebootManager\Logs` ([Logs](Logs)). Application log events from the source `Jornada365-RebootManager` complement it ([Event IDs](Event-IDs)). For a deeper look, set `DiagnosticMode = 1` temporarily and run `Export-Diagnostics.ps1` ([Exporting diagnostics](Exporting-Diagnostics)).

## The product is not running

| Symptom | Likely cause | What to do |
|---|---|---|
| `Get-Status.ps1` exits with 2 | Not installed | Check Intune assignment and install log `J365-RebootManager-Install.log` |
| Intune shows the app as failed with code 1603 | Package verification failed (a file does not match `manifest.json`) | Download the `.intunewin` again, check it against `SHA256SUMS.txt` (`Get-FileHash <file> -Algorithm SHA256`) and re-upload it; see the install log |
| Intune shows "not detected" after install | Detection ran as 32-bit, or the installed version is older than the stamped version | Set "Run script as 32-bit process" to No; use the `Win32-app\Detect.ps1` of the same release as the `.intunewin` ([Intune Win32 app](Intune-Win32-App)) |
| Intune shows the app as "Not applicable" | The x64 package on an Arm device, or Windows below the minimum version | Use the ARM64 package for Arm devices; check the app requirements ([Intune Win32 app](Intune-Win32-App)) |
| Service stopped or disabled | Stopped by an administrator, failed to start | Run `Repair.ps1` (exit 2 means not installed); the health Remediation restores start type and recovery actions ([Intune Remediations](Intune-Remediations)) |
| Service exists but binaries are missing | Files deleted | Redeploy the Win32 app; `Repair.ps1` does not reinstall |
| "Initialization failed" in the service log (event 1001, Error) | Service could not start its components | Read the message in the log; run `Repair.ps1`; check the data folder ACLs |
| No status key | `ComplianceReporting = 0`, or no evaluation yet | Check the policy; wait for the first evaluation after service start |

## The policy is not applied or is invalid

| Symptom | Likely cause | What to do |
|---|---|---|
| `Get-Configuration.ps1` shows nothing | The profile or GPO has not arrived, or targets users instead of devices | Policies are computer policies; check assignment to a device group and the Intune sync ([Intune ADMX import](Intune-ADMX-Import), [Group Policy deployment](Group-Policy-Deployment)) |
| Status shows `PolicyValid = 0`, state `PolicyError` | A value has the wrong type or is out of range, or a semantic rule failed (for example the warning threshold is not below the maximum uptime, or a progressive sequence is not strictly decreasing) | Run `Test-Configuration.ps1`; read `J365-RebootManager-Policy.log` (event 1101); fix the source. The last-known-good policy stays active for display, and no automatic restart happens |
| Mode is `AuditOnly` though you set enforcement | `AuditMode` is still 1, `ManagementMode` is 0 or `SnoozeStrategy` is 4 | See the effective mode order in [Restart modes](Restart-Modes) |
| Mode is `NotifyOnly` though you set `ManagementMode = 2` | `MandatoryRestart` is 0 | Set `MandatoryRestart = 1` |
| A setting seems ignored | Wrong value name or type, or the value is in a different registry key | Compare with [Policy reference](Policy-Reference); unknown values are ignored with a warning in the Policy log |
| The ADMX import fails in Intune | Limits of the preview feature (only en-US ADML, 1 MB, re-upload of the same namespace) | [Intune ADMX import](Intune-ADMX-Import), [Known limitations](Known-Limitations) |
| Settings show in English in Intune | Intune accepts only the en-US ADML | Expected; the user interface language follows the `Language` policy |

## Users do not see reminders

| Symptom | Likely cause | What to do |
|---|---|---|
| Nothing is shown and the mode is `AuditOnly` or `Disabled` | Audit mode shows nothing by design | Move to NotificationOnly ([Rollout strategy](Rollout-Strategy)) |
| Nothing is shown yet | The device is below the warning threshold (default 120 hours), or a snooze is running | `Get-Status.ps1`: state `Monitoring` or `Snoozed` |
| No toast, but the window is expected | `ToastFallback = 0` or `DialogEnabled = 0` while toasts are off, or Windows Focus assist or Do not disturb (the toast counts as delivered) | Keep `ToastFallback = 2` and `DialogEnabled = 1`, or use `NotificationMode = 1` (DialogOnly); Focus assist cannot be detected ([Notifications](Notifications)) |
| Toast sender name or icon is wrong | The Start menu shortcut with the toast identity is missing, or the name changed | Check `ShortcutPath` in the product key; the service (re)creates the shortcut when it starts |
| No agent in the session | The agent could not start (events 2100, 2101), the executable is missing, or `SharedDeviceBehavior = 1` and the session is not the console | `Repair.ps1`; check the service log |
| Reminder arrives late or not at all during a meeting | The reminder hold applies below the Critical stage | Expected ([Exceptions and deferrals](Exceptions-and-Deferrals)) |
| Weekend | `WeekendBehavior = 1` pauses reminders | Expected ([Maintenance windows](Maintenance-Windows)) |
| Window closes by itself | The ignored-reminder timeout (default 10 minutes) | `IgnoredNotificationTimeoutMinutes`; not applied during the final countdown |
| Messages show `{Something}` | Unknown or mistyped variable (names are case-sensitive) | [Message variables](Message-Variables) |
| Logo missing | Image rejected (format, size, hash, path) | Event 2200 in the service log ([Branding](Branding)) |

## The device did not restart

| Symptom | Likely cause | What to do |
|---|---|---|
| Past the deadline, state `DeferredByException` | A gate is holding the countdown: maintenance calendar, an exception, no user session with `WaitForUser`, reboot-loop protection | `Diagnostics.exe status` shows the deferral reason; events 1400, 1401, 1603 |
| State `RestartPending` | Retry cooldown after a failed restart, or retries exhausted for this cycle | Event 1602; reminders continue in the Critical stage |
| Mode is `NotifyOnly` or `AuditOnly` | These modes never restart | [Restart modes](Restart-Modes) |
| `PolicyValid = 0` | Invalid policy blocks automatic restart | Fix the policy |
| Event 1900 | Boot information could not be read, so automatic restarts are suspended | Check the System log for events 1074 and 6008; retry later |
| Restart requested but no new boot | Windows did not complete the request within 10 minutes (an application blocked the shutdown in Graceful or Mandatory mode) | Event 1602, then retry after the cooldown ([Deadlines and final countdown](Deadlines-and-Final-Countdown)); `RestartBehavior = 2` forces applications |
| User keeps snoozing | Snooze budget not exhausted | Snoozes never go beyond the countdown start; see [Snooze strategies](Snooze-Strategies) |
| The device is overdue after returning from a long absence | Overdue handling and grace periods | `OverdueBehavior`, `PostLogonGraceMinutes` ([Deadlines and final countdown](Deadlines-and-Final-Countdown)) |

## The cycle did not reset after a restart

| Symptom | Likely cause | What to do |
|---|---|---|
| Uptime kept growing after the user shut down and powered on | Fast Startup: the kernel session resumed | Expected unless you accept hybrid boots ([Boot detection and Fast Startup](Boot-Detection-and-Fast-Startup)); event 1011 (Information) |
| Boot not accepted with a Warning (1011) | A full shutdown while `AcceptFullShutdown = 0` | Change the setting if desired |
| Cycle reset when you did not expect it | A restart by Windows Update, Intune or Configuration Manager counts as a valid boot | Event 1010 and the boot kind in `LastValidBootKind` |

## The device restarted unexpectedly

1. Check events 1600 to 1602 and read the reason in event 1600 ("Maximum uptime deadline", "All snoozes used", "Deadline reached with no user signed in", "Restart scheduled by the user" or "Restart now by <user>").
2. If there is no 1600, the restart came from something else: Windows Update, Intune, Configuration Manager or the user. The product never cancels those restarts.
3. Confirm the three keys in the policy: automatic restart needs `ManagementMode = 2`, `MandatoryRestart = 1` and `AuditMode = 0` ([Restart modes](Restart-Modes)).
4. A device with no user signed in restarts at the deadline without a countdown unless `NoUserBehavior = 1`.
5. Event 1603 means reboot-loop protection stopped further automatic restarts for 24 hours.

## Stop quickly

Set `AuditMode = 1` (or `Enabled = 0`) in the policy; the service applies it within seconds and cancels a countdown that is no longer allowed ([Rollout strategy](Rollout-Strategy)).

## When you open an issue

Include the product version (`RebootManager.Diagnostics.exe version`), the Windows build, the effective mode, the relevant log lines and the output of `validate-policy`. Do not attach a non-anonymized diagnostics ZIP to a public issue ([Exporting diagnostics](Exporting-Diagnostics)). Security problems go through GitHub Security Advisories ([Security model](Security-Model)).
