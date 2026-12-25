# Rollout Strategy

Português (Brasil): [Estratégia de implantação](Estrategia-de-Implantacao)

Introduce the product in three steps: **observe, remind, restart**. Each step changes only the policy, so you can always go back. The numbers of computers and days are suggestions; everything else follows from how the product works.

## The steps

| Step | Policy | People see | Restarts by itself | Go on when |
|---|---|---|---|---|
| 0. Prepare | – | Nothing | No | Package, texts and pictures are tested on a computer of your own |
| 1. Observe | None: the defaults only observe | Nothing | No | The service runs everywhere, and you know how many computers are overdue |
| 2. Remind | Profile NotificationOnly | Reminders that they can postpone | No | Texts are understood, reminders appear, the service desk is ready |
| 3. Restart, pilot | Profile Balanced (or your own) | Reminders, then a countdown | At the deadline | One full cycle without surprises |
| 4. Restart, all | The same, in groups that grow | As before | At the deadline | – |

All profiles with their values: [Reference profiles](Reference-Profiles).

### 0. Prepare

1. Install the package on one test computer, by hand ([Intune Win32 app](Intune-Win32-App)).
2. Look at every reminder with your texts and pictures: `RebootManager.Diagnostics.exe preview --stage Warning`. Nothing is restarted ([Diagnostics CLI](Diagnostics-CLI)).
3. Play two weeks with your profile: `RebootManager.Diagnostics.exe simulate --profile Balanced --days 14`.
4. Decide what else you need: [exceptions](Exceptions-and-Deferrals), a [maintenance window](Maintenance-Windows), a separate policy for [shared computers](Shared-and-Multi-User-Devices).

### 1. Observe

Deploy the app **without a policy**. After some days the reports show how long computers really run ([Intune Remediations](Intune-Remediations), [Status and reporting](Status-and-Reporting)). `Overdue` means: this computer would be restarted in step 3. If many computers are overdue, look at *Fast Startup* first: with it, *Shut down* is no restart ([Boot detection](Boot-Detection-and-Fast-Startup)).

### 2. Remind

Assign NotificationOnly to a pilot group with people from different departments. No computer restarts by itself in this step. Look at questions to the service desk and at the events 1202 (reminder could not be shown) and 1204 (reminder ignored).

### 3. Restart

Three settings together allow automatic restarts: `ManagementMode = 2`, `MandatoryRestart = 1`, `AuditMode = 0` ([Restart modes](Restart-Modes)). The profiles Relaxed, Balanced, Strict, Critical and SharedDevices contain them. Start with a small group and wait for one full cycle: seven days with Balanced. Then look at the events:

| Event | Meaning |
|---|---|
| 1600, then 1601 | Requested and confirmed. This is what you want to see |
| 1602 | Windows did not restart, often because of an app with unsaved work |
| 1603 | Several restarts within a short time: automatic restarts are blocked for 24 hours. Find the cause |
| 1101 | The policy is invalid. Nothing is restarted until it is corrected |

### 4. All computers

Let the groups grow, with some days in between. Keep the health remediation on: it tells you where the service does not run.

## Tell people first

Send a message before step 2. A text to start from, with the values of Balanced:

> **Your computer will remind you to restart**
>
> Windows needs a restart from time to time, to finish updates and to keep running well. From *date*, your computer reminds you when the last restart was more than five days ago.
>
> * You choose the moment: *Restart now*, *Schedule* or *Postpone* (up to five times). Closing the reminder does not postpone it.
> * After seven days the computer restarts by itself, or earlier: after your last postponement. You see a countdown of 15 minutes before that. Save your work when it appears.
> * Use *Restart*, not *Shut down*: after *Shut down*, Windows often only continues where it was.
>
> Questions? *Service desk, phone, address*

Leave out the second point during step 2. Put the contact into the policy too (`SupportUrl`, `SupportEmail`, `SupportPhone`), so that each reminder shows it ([Branding](Branding)).

## Stop or go back

| You want | Set | Effect |
|---|---|---|
| No automatic restarts, but reminders | `ManagementMode = 1` | A running countdown is cancelled |
| Only observe | `AuditMode = 1`, or remove the policy | Reminders end too |
| Everything off | `Enabled = 0` | Nothing is shown, counted down or restarted |
| Remove the product | [Upgrade and uninstall](Upgrade-and-Uninstall) | |

The service reacts about ten seconds after the computer has received the policy, and no automatic restart begins in between; Intune or Group Policy decides how long the delivery takes. Only a restart that Windows has already accepted cannot be stopped any more.

## After the pilot

| You see | Change |
|---|---|
| People postpone until the end | A shorter list of postponements ([Snooze strategies](Snooze-Strategies)) |
| Restarts at a bad moment | A maintenance window or active hours ([Maintenance windows](Maintenance-Windows)) |
| The countdown surprises people who come back from a holiday | `OverdueBehavior` and the grace periods ([Deadlines and final countdown](Deadlines-and-Final-Countdown)) |
| Reminders are not noticed | `NotificationMode` and `NotificationPriority` ([Notifications](Notifications)) |
