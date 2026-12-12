# Rollout Strategy

Português (Brasil): [Estratégia de implantação](Estrategia-de-Implantacao)

Restarting devices affects people, so introduce the product in steps that raise the impact only after the previous step is understood. This page proposes a staged rollout from installation to enforcement, lists what to verify at each stage, and describes how to stop quickly. The path (audit, then NotificationOnly pilot, then Balanced) follows the repository README; the group sizes and durations here are suggestions you should adapt.

## Principles

* **Defaults are safe.** With no policy the product only audits. Installing it never restarts anything.
* **Change one thing at a time.** Moving from audit to notification, and from notification to enforcement, are separate steps.
* **Enforcement needs three settings together**: `ManagementMode = 2`, `MandatoryRestart = 1`, `AuditMode = 0` ([Restart modes](Restart-Modes)).
* **Pilot with real users**, including people who rarely restart and shared devices.
* **Keep an exit.** Know how to stop the product before you need to (see below).

## Stages

| Stage | What you deploy | What users see | What to check |
|---|---|---|---|
| 0. Lab | Package on a few test devices; [Testing and simulation](Testing-and-Simulation) | Nothing | Install, detection, upgrade, uninstall, simulator runs for the profile you plan to use |
| 1. Install, audit | Win32 app to a pilot group, no policy (or the Audit profile) | Nothing | Detection success, service running, log files and events, status key ([Status and reporting](Status-and-Reporting)) |
| 2. Measure | Same, for enough time to see a full cycle | Nothing | How many devices would have been in the warning phase or overdue; `Compliance` values; boot kinds (Fast Startup share) |
| 3. Notify | NotificationOnly profile to the pilot, with your branding and messages | Reminders and snoozes; no countdown, no automatic restart | Support tickets, snooze use, wording, behavior on shared devices, toast delivery |
| 4. Enforce pilot | Balanced (or your tuned values) to the same pilot | Reminders, snoozes, final countdown, automatic restart | Restarts confirmed (events 1600 and 1601), failures (1602), exceptions (1400 and 1401), reboot-loop events (1603) |
| 5. Expand | Rings of increasing size | As above | Same checks per ring; pause between rings |
| 6. Operate | Remediations and Custom Compliance | As above | Health and overdue reports ([Intune Remediations](Intune-Remediations), [Intune Custom Compliance](Intune-Custom-Compliance)) |

Allow at least one full cycle (the maximum uptime) in the audit stage if you want data that represents real behavior; a shorter test only proves installation.

## Things to decide before stage 3

| Question | Where |
|---|---|
| How long may a device run? How early do users hear about it? | [Deadlines and final countdown](Deadlines-and-Final-Countdown) |
| How many snoozes and how long? | [Snooze strategies](Snooze-Strategies) |
| Is Fast Startup in use? Should Shut down reset the cycle? | [Boot detection and Fast Startup](Boot-Detection-and-Fast-Startup) |
| Which situations should postpone a restart (meetings, presentations, battery)? | [Exceptions and deferrals](Exceptions-and-Deferrals) |
| Do you need a night window or a weekend pause? | [Maintenance windows](Maintenance-Windows) |
| Shared computers, kiosks, labs? | [Shared and multi-user devices](Shared-and-Multi-User-Devices) |
| Branding and message texts, languages | [Branding](Branding), [Message variables](Message-Variables) |
| Which accessibility checks apply? | [Accessibility](Accessibility) |

## Communicating

Tell users before stage 3: what the reminder looks like (use `preview` for screenshots), why it exists, what Postpone and Schedule do, and who to contact (`SupportUrl`, `SupportEmail`, `SupportPhone`). Tell your service desk how to read the status of a device (`Get-Status.ps1`) and how to export diagnostics ([Exporting diagnostics](Exporting-Diagnostics)).

## Stopping quickly

| Need | Action | Effect |
|---|---|---|
| Stop automatic restarts for a group now | Set `AuditMode = 1` (or `ManagementMode` to NotifyOnly or AuditOnly) in the policy | Within seconds, no countdown starts; a countdown in progress is cancelled when the policy no longer allows it |
| Switch everything off | `Enabled = 0` | No notifications, no countdown, no restart; agents close |
| Remove the policy | Unassign the Intune profile or unlink the GPO | Defaults apply (audit) |
| Remove the product | Uninstall with `Uninstall.ps1` ([Upgrade and uninstall](Upgrade-and-Uninstall)) | Service, agents and files are removed |

Only a restart already requested by Windows can no longer be stopped by the product, because it never calls `AbortSystemShutdown`.

## Signals that you are ready to expand

* Detection and the service are healthy on every pilot device.
* No unexplained 1602, 1603 or 1900 events ([Event IDs](Event-IDs)).
* Support requests about reminders are understood and answered in your messages.
* Shared and special-purpose devices behave as designed.
* Users complete restarts before the countdown most of the time.

## Common adjustments after the pilot

| Observation | Adjustment |
|---|---|
| Users snooze everything | Shorter sequence or fewer snoozes ([Snooze strategies](Snooze-Strategies)) |
| Restarts hit meetings | Meeting and presentation exceptions on, check the budget ([Exceptions and deferrals](Exceptions-and-Deferrals)) |
| Cycles do not reset after shutdowns | Fast Startup: decide on `AcceptHybridShutdown` ([Boot detection and Fast Startup](Boot-Detection-and-Fast-Startup)) |
| Toasts do not show | Notification settings and Focus assist ([Notifications](Notifications), [Troubleshooting](Troubleshooting)) |
| Devices overdue after long absences | `OverdueBehavior` and the grace settings ([Deadlines and final countdown](Deadlines-and-Final-Countdown)) |
