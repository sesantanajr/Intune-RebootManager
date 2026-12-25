<#
.SYNOPSIS
    Intune Remediations, detection: is Reboot Manager installed, running and working?
.DESCRIPTION
    Issue (exit 1) when the last setup was interrupted, when a program or the service is missing, when the service is disabled or
    stopped, when it runs but does not answer or no longer evaluates the device, and when the policy is invalid. The service itself is
    asked, so the result does not depend on the status in the registry (policy "Enable Local Compliance Reporting"). A computer that has
    just started or woken up and a setup in progress are not issues. One line of output. Read-only.
.NOTES
    Windows PowerShell 5.1, SYSTEM. Works in 32-bit and 64-bit PowerShell and in the Constrained Language Mode. Standalone file.
    Exit codes: 0 healthy, 1 issue found.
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

function Test-SetupRunning {
    # The setup of the product keeps this file open until it ends.
    $lock = Join-Path $env:ProgramW6432 'Jornada365\RebootManager.setup'
    if (-not (Test-Path -LiteralPath $lock)) { return $false }
    try { $null = Get-Content -LiteralPath $lock -TotalCount 1 -ErrorAction Stop; return $false } catch { return $true }
}

function Test-JustStarted {
    # Windows starts the service some minutes after the computer.
    return ((Get-Date) - (Get-CimInstance -ClassName Win32_OperatingSystem).LastBootUpTime).TotalMinutes -lt 15
}

function Get-HoursSinceEvaluation($Status) {
    # 0 when the service does not say: before its first evaluation, or version 1.0.
    if (-not $Status.LastEvaluationUtc) { return 0 }
    return ([datetime]::UtcNow - [datetime]::Parse($Status.LastEvaluationUtc, [cultureinfo]::InvariantCulture, 'RoundtripKind')).TotalHours
}

function Get-HealthProblem {
    if (Test-Path -LiteralPath (Join-Path $env:ProgramW6432 'Jornada365\RebootManager.undo')) { return 'the last setup was interrupted' }
    foreach ($name in 'RebootManager.Service.exe', 'RebootManager.UI.exe', 'RebootManager.Diagnostics.exe') {
        if (-not (Test-Path -LiteralPath (Join-Path $env:ProgramW6432 ('Jornada365\RebootManager\' + $name)))) { 'missing {0}' -f $name }
    }
    $service = Get-Service -Name 'J365RebootManager' -ErrorAction SilentlyContinue
    if ($null -eq $service) { return 'service not installed' }
    if ($service.StartType -eq 'Disabled') { return 'service disabled' }
    if ($service.Status -ne 'Running') {
        if (Test-JustStarted) { return }
        return 'service {0}' -f $service.Status
    }
    # The longest interval between two evaluations that the policy allows is 4 hours.
    $status = Get-LiveStatus
    if ($null -eq $status -or (Get-HoursSinceEvaluation $status) -gt 5) {
        # The service may be starting, or the computer has just woken up: then it evaluates again at once.
        Start-Sleep -Seconds 60
        $status = Get-LiveStatus
    }
    if ($null -eq $status) { return 'the service runs but does not answer' }
    $script:version = $status.ServiceVersion
    $hours = Get-HoursSinceEvaluation $status
    if ($hours -gt 5) { 'no evaluation for {0:N0} hours' -f $hours }
    if ($status.PolicyValid -eq $false) { 'policy invalid (the last valid one stays in use; correct the profile in Intune)' }
}

try {
    $version = ''
    if (Test-SetupRunning) { Write-Output 'A setup of Reboot Manager is running; checked again next time.'; exit 0 }
    $problems = @(Get-HealthProblem)
    if ($problems) { Write-Output ('Reboot Manager has a problem: {0}' -f ($problems -join '; ')); exit 1 }
    Write-Output ('Reboot Manager is healthy. {0}' -f $version).Trim()
    exit 0
}
catch {
    Write-Output ('Reboot Manager health check failed: {0}' -f $_.Exception.Message)
    exit 1
}
