<#
.SYNOPSIS
    Intune Remediations detection: is this device overdue for a restart according to Reboot Manager?
.DESCRIPTION
    Uses the status published by the service (cycle uptime, deadline, compliance). Issue (exit 1) when the compliance is
    Overdue. When the product is not installed it falls back to the OS last boot time and the policy MaximumUptimeHours
    (default 168). Output is one line for the Remediations report. Read-only.
.NOTES
    Windows PowerShell 5.1, SYSTEM, 64-bit. Standalone file. Exit codes: 0 compliant or warning period, 1 overdue.
#>
$ErrorActionPreference = 'Stop'
try {
    $statusKey = 'Registry::HKEY_LOCAL_MACHINE\SOFTWARE\Jornada365\RebootManager\Status'
    if (Test-Path -LiteralPath $statusKey) {
        $st = Get-ItemProperty -LiteralPath $statusKey
        $line = 'Compliance={0}; UptimeHours={1}; Stage={2}; Mode={3}; Deadline={4}; Snoozes={5}/{6}; PendingUpdateRestart={7}' -f `
            $st.Compliance, $st.UptimeHours, $st.Stage, $st.Mode, $st.DeadlineUtc, $st.SnoozesUsed, $st.SnoozesRemaining, $st.PendingUpdateRestart
        Write-Output $line
        if ($st.Compliance -eq 'Overdue') { exit 1 }
        exit 0
    }
    $max = 168
    $policy = 'Registry::HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Jornada365\RebootManager'
    if (Test-Path -LiteralPath $policy) {
        $p = Get-ItemProperty -LiteralPath $policy
        if ($p.PSObject.Properties.Name -contains 'MaximumUptimeHours') { $max = [int]$p.MaximumUptimeHours }
    }
    $os = Get-CimInstance -ClassName Win32_OperatingSystem
    $hours = [Math]::Round(((Get-Date) - $os.LastBootUpTime).TotalHours, 1)
    Write-Output ('Reboot Manager status not available; OS uptime {0} h (limit {1} h). Note: with Fast Startup the OS uptime may not reset on shutdown.' -f $hours, $max)
    if ($hours -gt $max) { exit 1 }
    exit 0
}
catch {
    Write-Output ('Reboot compliance check failed: {0}' -f $_.Exception.Message)
    exit 0
}
