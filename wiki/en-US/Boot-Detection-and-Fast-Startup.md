# Boot Detection and Fast Startup

Português (Brasil): [Detecção de boot e Fast Startup](Deteccao-de-Boot-e-Fast-Startup)

The cycle only resets on a **valid boot**. This page explains how the service recognizes a new kernel session, how it classifies the shutdown that preceded it, what it does with Fast Startup, and which parts rely on behavior Microsoft does not document. Fast Startup is never disabled by the product.

## Why uptime needs care

With Fast Startup (hybrid shutdown), choosing Shut down hibernates the kernel session, and the next power-on resumes it. Windows keeps counting the same uptime (Task Manager does not reset), so a user can shut down every night and still run the same kernel session for weeks. Sleep and hibernation likewise keep the session. Only a restart, or a shutdown with Fast Startup off, starts a new kernel session. See the Microsoft sources listed in the [references](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/REFERENCES.md).

## How a new boot is recognized

The service keeps a monotonic tick count and the time it last saw the device. A new kernel session is detected when:

* the tick count goes backwards (it restarts from zero at every kernel boot), or
* the device was last seen before the current kernel started.

Sleep, hibernate resume, lock, sign-out and user switching keep the same kernel session and never reset the cycle. Two calculated boot times closer than `BootTimeToleranceSeconds` (default 120, range 30-900) are treated as the same boot, which absorbs clock synchronization adjustments.

## How the previous shutdown is classified

After a new kernel session is detected, the service reads the System event log:

| Evidence | Classification | Counts as a valid boot |
|---|---|---|
| `User32` event 1074 with a restart keyword | Restart | Yes |
| `User32` event 1074 with a power-off keyword | Full shutdown | Only if `AcceptFullShutdown = 1` (default) |
| `EventLog` event 6008 | Unexpected shutdown | Yes |
| No usable evidence | Unknown cause | Yes (a new kernel session really started) |
| `Microsoft-Windows-Kernel-Boot` event 27, boot type `0x1`, inside the current kernel session | Fast Startup (hybrid) boot | Only if accepted (see below) |

If a boot is not accepted, uptime keeps accumulating and the cycle continues; event 1011 is logged ([Event IDs](Event-IDs)).

## Fast Startup behavior

| What the user does | Windows behavior | Default outcome |
|---|---|---|
| Restart | New kernel session | New cycle |
| Shut down with Fast Startup off, then power on | New kernel session after a full shutdown | New cycle (`AcceptFullShutdown = 1`) |
| Shut down with Fast Startup on, then power on | Hibernated kernel session resumes (hybrid boot) | Cycle continues; counts only if accepted |
| Sleep or hibernate, then resume | Same kernel session | Cycle continues |
| Power loss or crash | New kernel session | New cycle |

A Fast Startup boot is accepted when `BootValidationMode = 2` (RestartOrShutdown) **or** `AcceptHybridShutdown = 1`. Leave both off when the goal is to apply updates and reset the kernel: accepting Fast Startup lets users satisfy the policy with Shut down, but pending updates and driver resets may not be applied.

## Settings

| Setting | Registry value | Default | Notes |
|---|---|---|---|
| Boot validation mode | `BootValidationMode` | 0 (FullBootOnly) | 0 and 1 (RestartOrFullShutdown) behave the same on Windows: a new kernel session is required. 2 (RestartOrShutdown) also accepts a Fast Startup boot. |
| Accept full shutdown | `AcceptFullShutdown` | 1 | A cold boot after a full shutdown starts a new cycle. When 0, only a restart does. |
| Accept hybrid shutdown | `AcceptHybridShutdown` | 0 | Combined with the mode by OR. |
| Uptime calculation | `UptimeCalculation` | 0 (IncludeSleep) | 0 uses `GetTickCount64`, the clock Task Manager uses. 1 (ExcludeSleep) uses `QueryUnbiasedInterruptTime`; deadlines shown to users are then estimates because they move when the device sleeps. |
| Boot time tolerance | `BootTimeToleranceSeconds` | 120 | See above. |

## Inconclusive boot information

If the service cannot read the boot information, it logs event 1900 and **does not request automatic restarts** until the information is available again. Reminders can still appear.

## What is not documented by Microsoft

* **Kernel-Boot event 27** is not officially documented. The product treats boot type `0x1` as Fast Startup and `0x2` as resume from hibernation. When the event is missing or unreadable, a Fast Startup boot is not recognized as a restart, which is the conservative outcome: the cycle continues.
* **The shutdown type comes from the text of event 1074**, which is localized. A word list covers English, Portuguese, Spanish, German, French, Italian and Dutch. An unknown cause is accepted as a full boot because a new kernel session really started.

See [Known limitations](Known-Limitations).

## Inspecting boot evidence

```powershell
# Last shutdown reasons and Kernel-Boot 27 events (read-only)
Get-WinEvent -FilterHashtable @{ LogName = 'System'; Id = 1074, 6008 } -MaxEvents 10 |
    Select-Object TimeCreated, Id, ProviderName, Message
Get-WinEvent -FilterHashtable @{ LogName = 'System'; ProviderName = 'Microsoft-Windows-Kernel-Boot'; Id = 27 } -MaxEvents 5 |
    Select-Object TimeCreated, Id, Message
```

`Export-Diagnostics.ps1` collects the boot-related events of the last 30 days (6005, 6006, 6008, 1074, Kernel-Boot 27 and Kernel-Power 41) in `events-boot.txt`. See [Exporting diagnostics](Exporting-Diagnostics). The kind of the last valid boot is published as `LastValidBootKind` and can be `FirstObservation`, `StateRecovery`, `ColdBootAfterRestart`, `ColdBootAfterShutdown`, `ColdBootUnexpected`, `ColdBootUnknownCause` or `HybridBoot` ([Status and reporting](Status-and-Reporting)). The log line "Valid boot (...)" names the kind for cold boots.
