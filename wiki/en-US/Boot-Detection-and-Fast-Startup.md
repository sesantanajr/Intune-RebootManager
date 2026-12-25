# Boot Detection and Fast Startup

Português (Brasil): [Detecção de boot e Fast Startup](Deteccao-de-Boot-e-Fast-Startup)

The cycle only resets on a **valid boot**. This page explains how the service recognizes a new kernel session, how it classifies the shutdown that preceded it, what it does with Fast Startup, and which parts rely on behavior Microsoft does not document. Fast Startup is never disabled by the product.

## Why uptime needs care

With Fast Startup (hybrid shutdown), choosing Shut down hibernates the kernel session, and the next power-on resumes it. Windows keeps counting the same uptime (Task Manager does not reset), so a user can shut down every night and still run the same kernel session for weeks. Sleep and hibernation likewise keep the session. Only a restart, or a shutdown with Fast Startup off, starts a new kernel session. See the Microsoft sources listed in the [references](https://github.com/sesantanajr/Intune-RebootManager/blob/main/docs/REFERENCES.md).

## How a new boot is recognized

The service gives every kernel session an identity and keeps it in a registry key that disappears with the kernel (`KernelSession`, a volatile key). If the key is gone, a new kernel is running; clock corrections cannot confuse this. Only when no identity was stored yet, for example after an upgrade from version 1.0, the monotonic tick count and the clock decide.

Sleep, hibernate resume, lock, sign-out and user switching keep the same kernel session and never reset the cycle. `BootTimeToleranceSeconds` (default 120, range 30-900) absorbs small clock corrections when boot times are compared.

## How the previous shutdown is classified

After a new kernel session is detected, the service reads the System event log from the newest record back to the start of the kernel before the running one:

| Evidence, in this order | Classification | Counts as a valid boot |
|---|---|---|
| `Kernel-Power` 41 or `EventLog` 6008, written by the running kernel | Unexpected shutdown (power loss, crash) | Yes |
| `Kernel-Power` 109 of the previous kernel, power action 5 | Restart | Yes |
| `Kernel-Power` 109 of the previous kernel, power action 4 or 6 | Full shutdown | Only if `AcceptFullShutdown = 1` (default) |
| `User32` 1074 of the previous kernel, only when event 109 is missing | Restart or full shutdown, from the localized text | As above |
| None of these | Unknown cause | Yes (a new kernel session really started) |
| `Kernel-Boot` 27 of the running kernel, boot type `0x1` | Fast Startup (hybrid) boot | Only if accepted (see below) |

`Kernel-General` 12 marks where one kernel ends and the next begins. The position of the records decides, not their time, because the clock may have been corrected in between. The numbers in the events decide wherever Windows writes numbers, so the display language of Windows does not matter.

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
* **The text of event 1074** is localized. It is only used when `Kernel-Power` 109 is missing; a word list covers English, Portuguese, Spanish, German, French, Italian and Dutch. An unknown cause is accepted as a full boot because a new kernel session really started.

See [Known limitations](Known-Limitations).

## Inspecting boot evidence

```powershell
# The records that the service uses, newest first (read-only)
Get-WinEvent -LogName System -MaxEvents 30 -FilterXPath "*[System[(EventID=12 or EventID=27 or EventID=41 or EventID=109 or EventID=1074 or EventID=6008)]]" |
    Select-Object TimeCreated, Id, ProviderName, Message
```

`Export-Diagnostics.ps1` collects the boot-related events of the last 30 days in `events-boot.txt`. See [Exporting diagnostics](Exporting-Diagnostics). The kind of the last valid boot is published as `LastValidBootKind` and can be `FirstObservation`, `StateRecovery`, `ColdBootAfterRestart`, `ColdBootAfterShutdown`, `ColdBootUnexpected`, `ColdBootUnknownCause` or `HybridBoot` ([Status and reporting](Status-and-Reporting)). The log line "Valid boot (...)" names the kind for cold boots.
