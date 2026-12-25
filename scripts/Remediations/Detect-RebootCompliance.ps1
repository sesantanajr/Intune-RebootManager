<#
.SYNOPSIS
    Intune Remediations, detection: has this device gone longer without a restart than the policy allows?
.DESCRIPTION
    Asks the Reboot Manager service. When it does not answer, or is not installed, the time is estimated from its last evaluation or from
    the last start of Windows, against the policy value MaximumUptimeHours (168 without a policy). Issue (exit 1) when the device is
    overdue. One line of output for the Remediations report. Read-only.
.NOTES
    Windows PowerShell 5.1, SYSTEM. Works in 32-bit and 64-bit PowerShell and in the Constrained Language Mode. Standalone file.
    Exit codes: 0 within the limit, or could not be checked; 1 overdue.
#>
$ErrorActionPreference = 'Stop'

function Get-LiveStatus {
    # Asks the service itself. What it published in the registry can be old: the service may have stopped, or the computer slept.
    $tool = Join-Path $env:ProgramW6432 'Jornada365\RebootManager\RebootManager.Diagnostics.exe'
    if (-not (Test-Path -LiteralPath $tool)) { return }
    $ErrorActionPreference = 'Continue' # what a program writes to its error output is not an error of this script
    $answer = & $tool status --json
    if ($LASTEXITCODE -eq 0) { return ($answer -join "`n" | ConvertFrom-Json) }
}

function Get-RegistryValue([string]$Key) {
    # reg.exe reads the 64-bit view, also for a 32-bit process, which would be sent to WOW6432Node, and in the Constrained Language Mode.
    $ErrorActionPreference = 'Continue'
    $values = @{}
    foreach ($line in @(& "$env:SystemRoot\System32\reg.exe" query $Key /reg:64 2>$null)) {
        if ($line -match '^ +(\w+) +REG_(SZ|DWORD) +(.*)$') { $values[$Matches[1]] = $Matches[3] }
    }
    return $values
}

function Get-RebootState {
    # Hours since the last restart, and whether that is within the limit of the policy.
    $live = Get-LiveStatus
    if ($live -and $live.Compliance) {
        $live | Add-Member -NotePropertyName UptimeHours -NotePropertyValue ([int]($live.UptimeMs / 360000) / 10)
        return $live
    }
    # The service does not answer: its last evaluation plus the time since then or, when Windows started after it, the time since that start.
    $boot = (Get-CimInstance -ClassName Win32_OperatingSystem).LastBootUpTime
    $hours = ((Get-Date) - $boot).TotalHours
    $status = Get-RegistryValue 'HKLM\SOFTWARE\Jornada365\RebootManager\Status'
    if ($status['LastEvaluationUtc']) {
        $evaluated = [datetime]::Parse($status['LastEvaluationUtc'], [cultureinfo]::InvariantCulture, 'RoundtripKind')
        if ($boot.ToUniversalTime() -lt $evaluated) {
            $hours = [double]::Parse($status['UptimeHours'], [cultureinfo]::InvariantCulture) + ([datetime]::UtcNow - $evaluated).TotalHours
        }
    }
    $maximum = (Get-RegistryValue 'HKLM\SOFTWARE\Policies\Jornada365\RebootManager')['MaximumUptimeHours']
    if (-not $maximum) { $maximum = 168 }
    $compliance = 'Compliant'
    if ($hours -ge [int]$maximum) { $compliance = 'Overdue' }
    return @{ Compliance = $compliance; UptimeHours = [int]($hours * 10) / 10; Estimated = $true; MaximumUptimeHours = [int]$maximum }
}

try {
    $state = Get-RebootState
    $line = 'Compliance={0}; UptimeHours={1}' -f $state.Compliance, $state.UptimeHours.ToString([cultureinfo]::InvariantCulture)
    if ($state.Estimated) { $line += '; estimated, because the service does not answer (limit {0} h)' -f $state.MaximumUptimeHours }
    else {
        $line += '; Stage={0}; Mode={1}; Deadline={2}; Snoozes={3}/{4}; PendingUpdateRestart={5}' -f $state.Stage, $state.Mode, $state.DeadlineUtc,
            $state.SnoozesUsed, $(if ($null -eq $state.SnoozesRemaining) { 'unlimited' } else { $state.SnoozesRemaining }), $state.PendingUpdateRestart
    }
    Write-Output $line
    if ($state.Compliance -eq 'Overdue') { exit 1 }
    exit 0
}
catch {
    Write-Output ('Reboot compliance check failed: {0}' -f $_.Exception.Message)
    exit 0
}
