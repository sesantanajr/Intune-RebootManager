# Records of the real restarts

What eight disposable computers of GitHub Actions reported on 2026-12-25 before version 2.0.0 restarted them
([run](https://github.com/sesantanajr/Intune-RebootManager/actions/runs/51797281603)). GitHub shows the run as failed or cancelled, because a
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
14:14:54 [1000] Service started (version 2.0.0, policy valid).
14:15:00 [1000] Service started (version 2.0.0, policy valid).
14:15:00 [1200] Warning phase started at 13.0 h of uptime.
14:15:03 [1201] Notification 1 (Warning) shown to <computer>\runneradmin via dialog.
14:16:19 clicked: Restart now
14:16:24 question 'Restart now?', buttons: Minimize, Maximize, Close, Restart now, Cancel, Postpone 8 hours, Schedule, Restart now
14:16:24 [1600] Restart requested: Restart now by <computer>\runneradmin. Id 3420eade; force applications: False; install updates: False.
14:16:24 [1600] Restart 3420eade (Restart now by <computer>\runneradmin): sent to Windows. Calls: InitiateShutdown as signed-in user, reopen apps: accepted.
14:16:24 [1600] Restart 3420eade accepted by Windows.
14:16:24 clicked: Restart now (answer to the question)
```

## A click on *Restart now*: Windows 11 for ARM64

```text
06:15:34 [1000] Service started (version 2.0.0, policy valid).
06:15:45 [1000] Service started (version 2.0.0, policy valid).
06:15:45 [1200] Warning phase started at 13.0 h of uptime.
06:15:48 [1201] Notification 1 (Warning) shown to <computer>\runneradmin via dialog.
06:17:03 clicked: Restart now
06:17:09 question 'Restart now?', buttons: Minimize, Maximize, Close, Restart now, Cancel, Postpone 8 hours, Schedule, Restart now
06:17:09 [1600] Restart requested: Restart now by <computer>\runneradmin. Id 394a1a36; force applications: False; install updates: False.
06:17:09 [1600] Restart 394a1a36 (Restart now by <computer>\runneradmin): sent to Windows. Calls: InitiateShutdown as signed-in user, reopen apps: accepted.
06:17:09 [1600] Restart 394a1a36 accepted by Windows.
06:17:09 clicked: Restart now (answer to the question)
```

## Deadline, an app with unsaved work: Windows Server 2025

```text
14:14:54 [1000] Service started (version 2.0.0, policy valid).
14:15:02 [1000] Service started (version 2.0.0, policy valid).
14:15:02 [1200] Warning phase started at 13.0 h of uptime.
14:15:04 [1201] Notification 1 (Warning) shown to <computer>\runneradmin via toast.
14:16:21 [1000] Service started (version 2.0.0, policy valid).
14:16:35 [1201] Notification 2 (Critical) shown to <computer>\runneradmin via toast.
14:16:44 [1500] Deadline reached at 23.9 h of uptime (mode MandatoryRestart).
14:16:44 [1501] Final countdown started (5 min).
14:16:45 [1201] Notification 3 (FinalCountdown) shown to <computer>\runneradmin via dialog.
14:21:49 [1600] Restart requested: Maximum uptime deadline. Id 2c1bf7eb; force applications: False; install updates: False; attempt 1.
```

This computer went down before it could send the answer of Windows. In the
[run before](https://github.com/sesantanajr/Intune-RebootManager/actions/runs/51770231753) it could: the same call was accepted, and Windows
asked the app, which said no.

## Deadline, two people signed in: Windows Server 2022

```text
14:14:57 [1000] Service started (version 2.0.0, policy valid).
14:15:31 [1000] Service started (version 2.0.0, policy valid).
14:15:31 [1200] Warning phase started at 13.0 h of uptime.
14:15:34 [1201] Notification 1 (Warning) shown to <computer>\rm-second via toast.
14:15:34 [1201] Notification 1 (Warning) shown to <computer>\runneradmin via toast.
14:16:50 [1000] Service started (version 2.0.0, policy valid).
14:17:03 [1201] Notification 2 (Critical) shown to <computer>\rm-second via toast.
14:17:03 [1201] Notification 2 (Critical) shown to <computer>\runneradmin via toast.
14:17:09 [1500] Deadline reached at 23.9 h of uptime (mode MandatoryRestart).
14:17:09 [1501] Final countdown started (5 min).
14:17:10 [1201] Notification 3 (FinalCountdown) shown to <computer>\rm-second via dialog.
14:17:10 [1201] Notification 3 (FinalCountdown) shown to <computer>\runneradmin via dialog.
14:22:09 [1600] Restart requested: Maximum uptime deadline. Id 87004d60; force applications: False; install updates: False; attempt 1.
14:22:09 [1600] Restart 87004d60 (Maximum uptime deadline): sent to Windows. Calls: InitiateShutdown as signed-in user, reopen apps: error 1191; InitiateSystemShutdown as service: accepted.
14:22:09 [1600] Restart 87004d60 accepted by Windows.
```

## Deadline, the reminder program is missing: Windows Server 2025

```text
14:14:52 [1000] Service started (version 2.0.0, policy valid).
14:14:58 [1000] Service started (version 2.0.0, policy valid).
14:15:00 [1000] Service started (version 2.0.0, policy valid).
14:15:00 [1200] Warning phase started at 13.0 h of uptime.
14:15:00 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
14:15:10 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
14:16:18 [1000] Service started (version 2.0.0, policy valid).
14:16:19 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
14:16:40 [1500] Deadline reached at 23.9 h of uptime (mode MandatoryRestart).
14:16:40 [1501] Final countdown started (5 min).
14:16:40 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
14:17:40 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
14:17:40 [2101] No agent answers in session 2 (<computer>\runneradmin) during the final countdown. Windows shows the time of the restart instead.
14:18:41 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
14:19:41 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
14:20:41 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
14:21:40 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
14:21:45 [1600] Restart requested: Maximum uptime deadline. Id 50f9d4af; force applications: False; install updates: False; attempt 1.
14:21:45 [1600] Restart 50f9d4af (Maximum uptime deadline): sent to Windows. Calls: InitiateShutdown as signed-in user, reopen apps: accepted.
14:21:45 [1600] Restart 50f9d4af accepted by Windows.
```

## Deadline, the reminder program is missing: Windows 11 for ARM64

```text
06:15:52 [1000] Service started (version 2.0.0, policy valid).
06:16:00 [1000] Service started (version 2.0.0, policy valid).
06:16:07 [1000] Service started (version 2.0.0, policy valid).
06:16:07 [1200] Warning phase started at 13.0 h of uptime.
06:16:07 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
06:16:17 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
06:17:27 [1000] Service started (version 2.0.0, policy valid).
06:17:27 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
06:17:48 [1500] Deadline reached at 23.9 h of uptime (mode MandatoryRestart).
06:17:48 [1501] Final countdown started (5 min).
06:17:48 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
06:18:48 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
06:18:48 [2101] No agent answers in session 2 (<computer>\runneradmin) during the final countdown. Windows shows the time of the restart instead.
06:19:48 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
06:20:48 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
06:21:48 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
06:22:47 [2101] Agent not found: C:\Program Files\Jornada365\RebootManager\RebootManager.UI.exe. Run Repair.ps1.
06:22:52 [1600] Restart requested: Maximum uptime deadline. Id 478c155a; force applications: False; install updates: False; attempt 1.
06:22:53 [1600] Restart 478c155a (Maximum uptime deadline): sent to Windows. Calls: InitiateShutdown as signed-in user, reopen apps: accepted.
06:22:53 [1600] Restart 478c155a accepted by Windows.
```

## Deadline, another program has scheduled a shutdown in a year: Windows Server 2025

```text
14:14:55 [1000] Service started (version 2.0.0, policy valid).
14:15:03 [1000] Service started (version 2.0.0, policy valid).
14:15:04 [1200] Warning phase started at 13.0 h of uptime.
14:15:06 [1201] Notification 1 (Warning) shown to <computer>\runneradmin via toast.
14:16:23 [1000] Service started (version 2.0.0, policy valid).
14:16:36 [1201] Notification 2 (Critical) shown to <computer>\runneradmin via toast.
14:16:46 [1500] Deadline reached at 23.9 h of uptime (mode ForceRestartAfterCountdown).
14:16:46 [1501] Final countdown started (5 min).
14:16:47 [1201] Notification 3 (FinalCountdown) shown to <computer>\runneradmin via dialog.
14:21:46 [1600] Restart requested: Maximum uptime deadline. Id abcff5bb; force applications: True; install updates: False; attempt 1.
14:21:46 [1602] Restart abcff5bb (Maximum uptime deadline): not accepted, A system shutdown has already been scheduled (1190). Calls: InitiateShutdown as service, force apps, reopen apps: error 1190.
14:21:46 [1602] Restart did not happen: Windows did not accept the request: A system shutdown has already been scheduled (1190); new countdown after 5 min, not counted as an attempt.
14:21:46 [1201] Notification 4 (Critical) shown to <computer>\runneradmin via toast.
14:21:48 [1000] Service started (version 2.0.0, policy valid).
14:26:46 [1501] Final countdown started (5 min).
14:26:46 [1201] Notification 5 (FinalCountdown) shown to <computer>\runneradmin via dialog.
14:31:46 [1600] Restart requested: Maximum uptime deadline. Id b3833564; force applications: True; install updates: False; attempt 1.
14:31:46 [1600] Restart b3833564 (Maximum uptime deadline): sent to Windows. Calls: InitiateShutdown as service, force apps, reopen apps: error 1190; InitiateShutdown as service, force apps, reopen apps, replace the scheduled shutdown: accepted.
14:31:46 [1600] Restart b3833564 accepted by Windows.
```

## Deadline, another program has scheduled a shutdown in a year: Windows 11 for ARM64

```text
06:15:50 [1000] Service started (version 2.0.0, policy valid).
06:16:05 [1000] Service started (version 2.0.0, policy valid).
06:16:05 [1200] Warning phase started at 13.0 h of uptime.
06:16:08 [1201] Notification 1 (Warning) shown to <computer>\runneradmin via toast.
06:17:25 [1000] Service started (version 2.0.0, policy valid).
06:17:37 [1201] Notification 2 (Critical) shown to <computer>\runneradmin via toast.
06:17:48 [1500] Deadline reached at 23.9 h of uptime (mode ForceRestartAfterCountdown).
06:17:48 [1501] Final countdown started (5 min).
06:17:49 [1201] Notification 3 (FinalCountdown) shown to <computer>\runneradmin via dialog.
06:22:48 [1600] Restart requested: Maximum uptime deadline. Id f06d186b; force applications: True; install updates: False; attempt 1.
06:22:48 [1602] Restart f06d186b (Maximum uptime deadline): not accepted, A system shutdown has already been scheduled (1190). Calls: InitiateShutdown as service, force apps, reopen apps: error 1190.
06:22:48 [1602] Restart did not happen: Windows did not accept the request: A system shutdown has already been scheduled (1190); new countdown after 5 min, not counted as an attempt.
06:22:48 [1201] Notification 4 (Critical) shown to <computer>\runneradmin via toast.
06:22:51 [1000] Service started (version 2.0.0, policy valid).
06:27:48 [1501] Final countdown started (5 min).
06:27:48 [1201] Notification 5 (FinalCountdown) shown to <computer>\runneradmin via dialog.
06:32:48 [1600] Restart requested: Maximum uptime deadline. Id ff3c11d7; force applications: True; install updates: False; attempt 1.
06:32:48 [1600] Restart ff3c11d7 (Maximum uptime deadline): sent to Windows. Calls: InitiateShutdown as service, force apps, reopen apps: error 1190; InitiateShutdown as service, force apps, reopen apps, replace the scheduled shutdown: accepted.
06:32:48 [1600] Restart ff3c11d7 accepted by Windows.
```
