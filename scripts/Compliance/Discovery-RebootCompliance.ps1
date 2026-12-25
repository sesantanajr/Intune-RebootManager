<#
.SYNOPSIS
    Intune custom compliance, discovery script. Upload it together with the rules in RebootCompliance.json.
.DESCRIPTION
    Returns one line of JSON with the settings that the rules compare. The Reboot Manager service is asked; when it does not answer, the
    time without a restart is estimated from its last evaluation or from the last start of Windows. A computer that has just started,
    or whose Reboot Manager is being updated, is not reported as "service not running". Read-only.
.NOTES
    Windows PowerShell 5.1, SYSTEM. Works in 32-bit PowerShell, which Intune uses by default, and in 64-bit PowerShell. Standalone file.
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
    try { [IO.File]::Open($lock, 'Open', 'Read', 'ReadWrite').Dispose(); return $false } catch { return $true }
}

function Test-JustStarted {
    # Windows starts the service some minutes after the computer.
    return ((Get-Date) - (Get-CimInstance -ClassName Win32_OperatingSystem).LastBootUpTime).TotalMinutes -lt 15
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

$result = [ordered]@{
    RebootManagerInstalled = $false
    ServiceRunning         = $false
    PolicyValid            = $false
    WithinMaximumUptime    = $true
    UptimeHours            = 0.0
    ComplianceState        = 'NotEvaluated'
    ManagementMode         = 'Unknown'
}
try {
    $result.RebootManagerInstalled = (Test-SetupRunning) -or (Test-Path -LiteralPath (Join-Path $env:ProgramW6432 'Jornada365\RebootManager\RebootManager.Service.exe'))
    $service = Get-Service -Name 'J365RebootManager' -ErrorAction SilentlyContinue
    $result.ServiceRunning = [bool]($service -and ($service.Status -eq 'Running' -or (Test-SetupRunning) -or ($service.StartType -ne 'Disabled' -and (Test-JustStarted))))

    $state = Get-RebootState
    $result.UptimeHours = $state.UptimeHours
    $result.ComplianceState = $state.Compliance
    $result.WithinMaximumUptime = $state.Compliance -ne 'Overdue'
    if (-not $state.Estimated) {
        $result.PolicyValid = $state.PolicyValid
        $result.ManagementMode = $state.Mode
    }
}
catch { $result.ComplianceState = 'Error' }
return ($result | ConvertTo-Json -Compress)
