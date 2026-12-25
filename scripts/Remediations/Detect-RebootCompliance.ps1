<#
.SYNOPSIS
    Intune Remediations, detection: has this device gone longer without a restart than the policy allows?
.DESCRIPTION
    Asks the Reboot Manager service. When it does not answer, or is not installed, the time is estimated from its last evaluation or from
    the last start of Windows, against the policy value MaximumUptimeHours (168 without a policy). Issue (exit 1) when the device is
    overdue. One line of output for the Remediations report. Read-only.
.NOTES
    Windows PowerShell 5.1, SYSTEM. Works in 32-bit and 64-bit PowerShell. Standalone file. Exit codes: 0 within the limit, or could not
    be checked; 1 overdue.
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

function Get-RebootState {
    # Hours since the last restart, and whether that is within the limit of the policy.
    $live = Get-LiveStatus
    if ($live -and $live.Compliance) {
        $live | Add-Member -NotePropertyName UptimeHours -NotePropertyValue ([Math]::Round($live.UptimeMs / 3600000, 1))
        return $live
    }
    # The service does not answer: its last evaluation plus the time since then or, when Windows started after it, the time since that start.
    # The 64-bit view on purpose: a 32-bit process would be sent to WOW6432Node.
    $registry = [Microsoft.Win32.RegistryKey]::OpenBaseKey('LocalMachine', 'Registry64')
    $boot = (Get-CimInstance -ClassName Win32_OperatingSystem).LastBootUpTime
    $hours = ((Get-Date) - $boot).TotalHours
    $status = $registry.OpenSubKey('SOFTWARE\Jornada365\RebootManager\Status')
    if ($status -and $status.GetValue('LastEvaluationUtc')) {
        $evaluated = [datetime]::Parse($status.GetValue('LastEvaluationUtc'), [Globalization.CultureInfo]::InvariantCulture, 'RoundtripKind')
        if ($boot.ToUniversalTime() -lt $evaluated) {
            $hours = [double]::Parse($status.GetValue('UptimeHours'), [Globalization.CultureInfo]::InvariantCulture) + ([datetime]::UtcNow - $evaluated).TotalHours
        }
    }
    $maximum = 168
    $policy = $registry.OpenSubKey('SOFTWARE\Policies\Jornada365\RebootManager')
    if ($policy) { $maximum = [int]$policy.GetValue('MaximumUptimeHours', $maximum) }
    $compliance = 'Compliant'
    if ($hours -ge $maximum) { $compliance = 'Overdue' }
    return [pscustomobject]@{ Compliance = $compliance; UptimeHours = [Math]::Round($hours, 1); Estimated = $true; MaximumUptimeHours = $maximum }
}

try {
    $state = Get-RebootState
    $line = 'Compliance={0}; UptimeHours={1}' -f $state.Compliance, $state.UptimeHours.ToString([Globalization.CultureInfo]::InvariantCulture)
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
