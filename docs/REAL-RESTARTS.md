# Records of the real restarts

What eight disposable computers of GitHub Actions reported on 2026-12-25 before version 2.0.0 restarted them
([run](https://github.com/sesantanajr/Intune-RebootManager/actions/runs/51770231753)). GitHub shows the run as failed or cancelled, because a
computer that restarts never reports back; so each one sent its log while it was still running. The summary is in
[VALIDATION.md](../VALIDATION.md#real-restarts).

* The package was installed with `Install.ps1`. Policy: automatic restart after 24 hours, first reminder after 12 hours, countdown of 5
  minutes, no minimum notice.
* The test made the cycle older instead of waiting for a day: first to 13 hours, then to six and a half minutes before the deadline. That
  explains the stops and starts of the service.
* Shown are the important lines of the service log and of the test itself, in the local time of each computer. The names of the computers
  are removed, identifiers are shortened.

## A click on *Restart now*: Windows Server 2025

```text
10:27:36 [1000] Service started (version 2.0.0, policy valid).
10:27:43 [1000] Service started (version 2.0.0, policy valid).
10:27:43 [1200] Warning phase started at 13.0 h of uptime.
10:27:46 [1201] Notification 1 (Warning) shown to <computer>\runneradmin via dialog.
10:29:01 clicked: Restart now
10:29:06 question 'Restart now?', buttons: Minimize, Maximize, Close, Restart now, Cancel, Postpone 8 hours, Schedule, Restart now
10:29:06 [1600] Restart requested: Restart now by <computer>\runneradmin. Id d55de660; force applications: False; install updates: False; attempt 0.
10:29:06 [1600] Restart d55de660 (Restart now by <computer>\runneradmin): sent to Windows. Calls: InitiateShutdown as signed-in user, reopen apps: accepted.
10:29:06 [1600] Restart d55de660 accepted by Windows.
10:29:06 clicked: Restart now (answer to the question)
```

## A click on *Restart now*: Windows 11 for ARM64

```text
02:28:32 [1000] Service started (version 2.0.0, policy valid).
02:28:49 [1000] Service started (version 2.0.0, policy valid).
02:28:49 [1200] Warning phase started at 13.0 h of uptime.
02:28:52 [1201] Notification 1 (Warning) shown to <computer>\runneradmin via dialog.
02:30:08 clicked: Restart now
02:30:13 question 'Restart now?', buttons: Minimize, Maximize, Close, Restart now, Cancel, Postpone 8 hours, Schedule, Restart now
02:30:14 [1600] Restart requested: Restart now by <computer>\runneradmin. Id abd5e5eb; force applications: False; install updates: False; attempt 0.
02:30:14 [1600] Restart abd5e5eb (Restart now by <computer>\runneradmin): sent to Windows. Calls: InitiateShutdown as signed-in user, reopen apps: accepted.
02:30:14 [1600] Restart abd5e5eb accepted by Windows.
02:30:14 clicked: Restart now (answer to the question)
```

## Deadline, an app with unsaved work: Windows Server 2025

```text
10:27:38 [1000] Service started (version 2.0.0, policy valid).
10:27:44 [1000] Service started (version 2.0.0, policy valid).
10:27:44 [1200] Warning phase started at 13.0 h of uptime.
10:27:46 [1201] Notification 1 (Warning) shown to <computer>\runneradmin via toast.
10:29:02 [1000] Service started (version 2.0.0, policy valid).
10:29:16 [1201] Notification 2 (Critical) shown to <computer>\runneradmin via toast.
10:29:26 [1500] Deadline reached at 23.9 h of uptime (mode MandatoryRestart).
10:29:26 [1501] Final countdown started (5 min).
10:29:27 [1201] Notification 3 (FinalCountdown) shown to <computer>\runneradmin via dialog.
10:34:26 [1600] Restart requested: Maximum uptime deadline. Id ef3a5507; force applications: False; install updates: False; attempt 1.
10:34:26 [1600] Restart ef3a5507 (Maximum uptime deadline): sent to Windows. Calls: InitiateShutdown as signed-in user, reopen apps: accepted.
10:34:26 [1600] Restart ef3a5507 accepted by Windows.
10:34:26 Windows asks whether the session may end (0x1); the answer is no
```

## Deadline, two people signed in: Windows Server 2022

```text
10:27:34 [1000] Service started (version 2.0.0, policy valid).
10:28:17 [1000] Service started (version 2.0.0, policy valid).
10:28:17 [1200] Warning phase started at 13.0 h of uptime.
10:28:20 [1201] Notification 1 (Warning) shown to <computer>\rm-second via toast.
10:28:20 [1201] Notification 1 (Warning) shown to <computer>\runneradmin via toast.
10:29:35 [1000] Service started (version 2.0.0, policy valid).
10:29:49 [1201] Notification 2 (Critical) shown to <computer>\rm-second via toast.
10:29:49 [1201] Notification 2 (Critical) shown to <computer>\runneradmin via toast.
10:29:54 [1500] Deadline reached at 23.9 h of uptime (mode MandatoryRestart).
10:29:54 [1501] Final countdown started (5 min).
10:29:55 [1201] Notification 3 (FinalCountdown) shown to <computer>\runneradmin via dialog.
10:29:55 [1201] Notification 3 (FinalCountdown) shown to <computer>\rm-second via dialog.
10:34:55 [1600] Restart requested: Maximum uptime deadline. Id 57bc52b6; force applications: False; install updates: False; attempt 1.
10:34:55 [1600] Restart 57bc52b6 (Maximum uptime deadline): sent to Windows. Calls: InitiateShutdown as signed-in user, reopen apps: error 1191; InitiateSystemShutdown as service: accepted.
10:34:55 [1600] Restart 57bc52b6 accepted by Windows.
```

## Deadline, the reminder program is missing: Windows Server 2025

```text
10:27:36 [1000] Service started (version 2.0.0, policy valid).
10:27:40 [1000] Service started (version 2.0.0, policy valid).
10:27:42 [1000] Service started (version 2.0.0, policy valid).
10:27:42 [1200] Warning phase started at 13.0 h of uptime.
10:27:42 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
10:27:52 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
10:29:00 [1000] Service started (version 2.0.0, policy valid).
10:29:00 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
10:29:22 [1500] Deadline reached at 23.9 h of uptime (mode MandatoryRestart).
10:29:22 [1501] Final countdown started (5 min).
10:29:22 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
10:30:22 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
10:30:22 [2101] No agent answers in session 2 (<computer>\runneradmin) during the final countdown. Windows shows the time of the restart instead.
10:31:22 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
10:32:22 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
10:33:22 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
10:34:22 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
10:34:27 [1600] Restart requested: Maximum uptime deadline. Id 502ca46d; force applications: False; install updates: False; attempt 1.
10:34:27 [1600] Restart 502ca46d (Maximum uptime deadline): sent to Windows. Calls: InitiateShutdown as signed-in user, reopen apps: accepted.
10:34:27 [1600] Restart 502ca46d accepted by Windows.
```

## Deadline, the reminder program is missing: Windows 11 for ARM64

```text
02:28:40 [1000] Service started (version 2.0.0, policy valid).
02:28:49 [1000] Service started (version 2.0.0, policy valid).
02:28:57 [1000] Service started (version 2.0.0, policy valid).
02:28:57 [1200] Warning phase started at 13.0 h of uptime.
02:28:57 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
02:29:07 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
02:30:16 [1000] Service started (version 2.0.0, policy valid).
02:30:17 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
02:30:37 [1500] Deadline reached at 23.9 h of uptime (mode MandatoryRestart).
02:30:37 [1501] Final countdown started (5 min).
02:30:37 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
02:31:37 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
02:31:37 [2101] No agent answers in session 2 (<computer>\runneradmin) during the final countdown. Windows shows the time of the restart instead.
02:32:37 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
02:33:37 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
02:34:37 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
02:35:37 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
02:35:42 [1600] Restart requested: Maximum uptime deadline. Id c31d4e35; force applications: False; install updates: False; attempt 1.
02:35:42 [1600] Restart c31d4e35 (Maximum uptime deadline): sent to Windows. Calls: InitiateShutdown as signed-in user, reopen apps: accepted.
```

## Deadline, another program has scheduled a shutdown in a year: Windows Server 2025

```text
10:27:38 [1000] Service started (version 2.0.0, policy valid).
10:27:45 [1000] Service started (version 2.0.0, policy valid).
10:27:46 [1200] Warning phase started at 13.0 h of uptime.
10:27:48 [1201] Notification 1 (Warning) shown to <computer>\runneradmin via toast.
10:29:05 [1000] Service started (version 2.0.0, policy valid).
10:29:19 [1201] Notification 2 (Critical) shown to <computer>\runneradmin via toast.
10:29:28 [1500] Deadline reached at 23.9 h of uptime (mode ForceRestartAfterCountdown).
10:29:28 [1501] Final countdown started (5 min).
10:29:29 [1201] Notification 3 (FinalCountdown) shown to <computer>\runneradmin via dialog.
10:34:28 [1600] Restart requested: Maximum uptime deadline. Id a8060376; force applications: True; install updates: False; attempt 1.
10:34:28 [1602] Restart a8060376 (Maximum uptime deadline): not accepted, A system shutdown has already been scheduled (1190). Calls: InitiateShutdown as service, force apps, reopen apps: error 1190.
10:34:28 [1602] Restart did not happen: Windows did not accept the request: A system shutdown has already been scheduled (1190); new countdown after 5 min, not counted as an attempt.
10:34:28 [1201] Notification 4 (Critical) shown to <computer>\runneradmin via toast.
10:34:31 [1000] Service started (version 2.0.0, policy valid).
10:39:28 [1501] Final countdown started (5 min).
10:39:28 [1201] Notification 5 (FinalCountdown) shown to <computer>\runneradmin via dialog.
10:44:28 [1600] Restart requested: Maximum uptime deadline. Id 449d30c1; force applications: True; install updates: False; attempt 1.
10:44:28 [1600] Restart 449d30c1 (Maximum uptime deadline): sent to Windows. Calls: InitiateShutdown as service, force apps, reopen apps: error 1190; InitiateShutdown as service, force apps, reopen apps, replace the scheduled shutdown: accepted.
10:44:28 [1600] Restart 449d30c1 accepted by Windows.
```

## Deadline, another program has scheduled a shutdown in a year: Windows 11 for ARM64

```text
02:28:34 [1000] Service started (version 2.0.0, policy valid).
02:28:48 [1000] Service started (version 2.0.0, policy valid).
02:28:49 [1200] Warning phase started at 13.0 h of uptime.
02:28:51 [1201] Notification 1 (Warning) shown to <computer>\runneradmin via toast.
02:30:08 [1000] Service started (version 2.0.0, policy valid).
02:30:21 [1201] Notification 2 (Critical) shown to <computer>\runneradmin via toast.
02:30:31 [1500] Deadline reached at 23.9 h of uptime (mode ForceRestartAfterCountdown).
02:30:31 [1501] Final countdown started (5 min).
02:30:32 [1201] Notification 3 (FinalCountdown) shown to <computer>\runneradmin via dialog.
02:35:36 [1600] Restart requested: Maximum uptime deadline. Id c49130ad; force applications: True; install updates: False; attempt 1.
02:35:36 [1602] Restart c49130ad (Maximum uptime deadline): not accepted, A system shutdown has already been scheduled (1190). Calls: InitiateShutdown as service, force apps, reopen apps: error 1190.
02:35:36 [1602] Restart did not happen: Windows did not accept the request: A system shutdown has already been scheduled (1190); new countdown after 5 min, not counted as an attempt.
02:35:36 [1201] Notification 4 (Critical) shown to <computer>\runneradmin via toast.
02:35:39 [1000] Service started (version 2.0.0, policy valid).
02:40:36 [1501] Final countdown started (5 min).
02:40:36 [1201] Notification 5 (FinalCountdown) shown to <computer>\runneradmin via dialog.
02:45:36 [1600] Restart requested: Maximum uptime deadline. Id d40d5fde; force applications: True; install updates: False; attempt 1.
```

This computer went down before it could send the answer of Windows.
