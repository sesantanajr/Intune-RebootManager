# Known limitations

Português (Brasil): [Limitações conhecidas](docs/pt-BR/LIMITACOES-CONHECIDAS.md)

What the product cannot do, why, and what you can do about it. Read this before you enable automatic restarts. What was tested on
which system is in [VALIDATION.md](VALIDATION.md).

## Restart

1. **An app with unsaved work can hold the restart** when `RestartBehavior` is Graceful or Mandatory. Windows shows its own screen,
   *This app is preventing you from restarting*, and the person can cancel there. Mandatory tries again after a pause, with a new
   countdown; Graceful does not. Only *ForceAppsAfterCountdown* closes the apps in any case, and then unsaved work is lost
   ([restart modes](wiki/en-US/Restart-Modes.md)).
2. **Several people signed in at the same time do not decide together.** *Restart now* tells the person that others are signed in, but
   whoever confirms it restarts the computer for all. The automatic restart does not wait for them either, unless you choose
   *DeferWhileMultipleUsers*, as the SharedDevices profile does; it then waits for up to two hours, at the absolute deadline only with
   `DeadlinePrecedence = 1`, which that profile sets ([shared devices](wiki/en-US/Shared-and-Multi-User-Devices.md)).
3. **Restarts of Windows Update, Intune and Configuration Manager are never cancelled.** They can come before the deadline of Reboot
   Manager. Such a restart counts and starts a new cycle ([Windows Update integration](wiki/en-US/Windows-Update-Integration.md)).
4. **One cycle for each computer.** Deadline and postponements belong to the computer, not to the user.
5. **In Modern Standby a countdown can end with the screen off.** In this kind of sleep Windows lets services go on working for moments.
   The countdown is shown again only when the service was paused for more than two minutes or Windows reports a resume. For a locked
   computer the countdown waits, for at most `MaximumExceptionMinutes`, but at the absolute deadline only with `DeadlinePrecedence = 1`
   ([exceptions](wiki/en-US/Exceptions-and-Deferrals.md)).
6. **A shutdown that somebody else has scheduled can hold the automatic restart for a day.** Windows refuses the service while another
   shutdown is scheduled (error 1190). The service waits up to 24 hours for it and then takes its place. With several people signed in,
   Windows only allows that to a restart that closes the apps by force. With Graceful and Mandatory, the automatic restarts are then
   suspended after the usual number of attempts, and the critical reminders go on ([restart modes](wiki/en-US/Restart-Modes.md)).

## Reminders

7. **Do not disturb cannot be detected** by desktop apps. Windows then puts the notification silently into the notification center, and
   the window does not take over. The final countdown is not affected: it always uses the window. If reminders must not be missed, use
   `ToastAndDialog` or `DialogOnly` ([notifications](wiki/en-US/Notifications.md)).
8. **Meetings are recognized by a sign, not with certainty**: a known app (Teams, Zoom, Webex) is using the microphone. Other apps and
   meetings without a microphone are not recognized. No content, title, sound or picture is read. Add your apps to the critical apps
   ([exceptions](wiki/en-US/Exceptions-and-Deferrals.md)).

## Detection

9. **Fast Startup is recognized by an event that Microsoft does not document** (Kernel-Boot 27). Without it, such a start does not count
   as a restart, and the cycle goes on ([boot detection](wiki/en-US/Boot-Detection-and-Fast-Startup.md)).
10. **How Windows was stopped comes from its System log** (Kernel-Power 109 and 41, EventLog 6008). When these entries are missing, the
    text of event 1074 is used, in English, Portuguese, Spanish, German, French, Italian and Dutch. An unknown cause still counts as a
    restart, because Windows really started again.
11. **A pending restart of Windows is partly recognized by convention.** The function of Windows Update is official; the registry keys
    `RebootRequired` and `RebootPending` are widely used but not documented. `PendingFileRenameOperations` is only written to the log.

## Deployment

12. **Intune accepts only the English texts of the policies.** The Portuguese ones work with Group Policy. The reminders of the users
    are not affected: they follow the `Language` policy or the language of Windows.
13. **The import of ADMX files into Intune is a preview feature** of Microsoft. A file whose namespace the tenant already has is
    refused; therefore the namespace of this ADMX changes with every major version. Only an import proves that a tenant accepts the
    file ([ADMX import](wiki/en-US/Intune-ADMX-Import.md)).
14. **The programs and scripts are not signed.** An execution policy *AllSigned* set by Group Policy or Intune, App Control for
    Business, AppLocker and the Defender rule *Block executable files from running unless they meet a prevalence, age, or trusted list
    criterion* can block them. Sign the package with your own certificate ([how](wiki/en-US/Building-from-Source.md#your-signature)) or
    allow the files by hash. Where App Control or AppLocker only restricts PowerShell, the scripts for detection, health and
    compliance work without a signature; the installer says that it cannot work there and changes nothing.
15. **ARM64 needs Windows 11.** The installer refuses Windows 10 on ARM64 (exit code 1633).
16. **Windows Server is not a target**, although the automatic tests run on it. 32-bit Windows and Windows 10 before version 1809 are
    not supported ([requirements](wiki/en-US/Requirements.md)).

## Security and reports

17. **A local administrator can switch it off.** They can stop or remove the service and change its values. The product does not hide or
    defend itself; Remediations and custom compliance show the gap ([security model](wiki/en-US/Security-Model.md)).
18. **No telemetry and no dashboard of its own.** Reports come from Intune (Remediations, custom compliance) or from the status, the
    logs and the events of each computer ([status and reporting](wiki/en-US/Status-and-Reporting.md)).

## Not a mistake, but often asked

* A restart that the user chose or scheduled is not held by exceptions, maintenance windows or active hours.
* Exceptions have a budget for each cycle, so they cannot postpone a restart forever.
* An invalid policy stops automatic restarts, even if the last valid policy would allow one.
* Remediations and custom compliance never restart a computer.

Something is missing here? Open an [issue](https://github.com/sesantanajr/Intune-RebootManager/issues) with the build of Windows, what
you saw and the lines of the log. Security problems go through the [private form](SECURITY.md#reporting-a-vulnerability).
