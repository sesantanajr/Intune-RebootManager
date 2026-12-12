<#
.SYNOPSIS
    Intune Remediations detection: is Reboot Manager installed, running and evaluating?
.DESCRIPTION
    Issue (exit 1) when the service is missing, disabled or stopped, when a binary is missing, when the service has not
    published a status for more than 2 hours while running, or when the policy is invalid. One line of output, cut at 2000 characters (Intune limit: 2048).
    Read-only. Runs as SYSTEM in 64-bit PowerShell (set "Run script in 64-bit PowerShell" = Yes).
.NOTES
    Windows PowerShell 5.1. Standalone file. Exit codes: 0 healthy, 1 issue found.
#>
$ErrorActionPreference = 'Stop'
try {
    $issues = New-Object System.Collections.Generic.List[string]
    $programFiles = $env:ProgramW6432
    if ([string]::IsNullOrEmpty($programFiles)) { $programFiles = $env:ProgramFiles }
    $installDir = Join-Path $programFiles 'Jornada365\RebootManager'
    foreach ($exe in @('RebootManager.Service.exe', 'RebootManager.UI.exe')) {
        if (-not (Test-Path -LiteralPath (Join-Path $installDir $exe))) { $issues.Add(('missing {0}' -f $exe)) }
    }
    $svc = Get-Service -Name 'J365RebootManager' -ErrorAction SilentlyContinue
    if ($null -eq $svc) {
        $issues.Add('service not installed')
    }
    else {
        if ($svc.StartType -eq 'Disabled') { $issues.Add('service disabled') }
        if ($svc.Status -ne 'Running') { $issues.Add(('service {0}' -f $svc.Status)) }
    }
    $statusKey = 'Registry::HKEY_LOCAL_MACHINE\SOFTWARE\Jornada365\RebootManager\Status'
    if (Test-Path -LiteralPath $statusKey) {
        $st = Get-ItemProperty -LiteralPath $statusKey
        if ($st.PSObject.Properties.Name -contains 'LastEvaluationUtc') {
            $last = [DateTime]::Parse($st.LastEvaluationUtc, [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::RoundtripKind)
            $age = ((Get-Date).ToUniversalTime() - $last.ToUniversalTime()).TotalHours
            if ($svc -and $svc.Status -eq 'Running' -and $age -gt 2) { $issues.Add(('no evaluation for {0:N1} h' -f $age)) }
        }
        if (($st.PSObject.Properties.Name -contains 'PolicyValid') -and [int]$st.PolicyValid -ne 1) { $issues.Add('policy invalid') }
    }
    elseif ($svc -and $svc.Status -eq 'Running') {
        $issues.Add('no status published (ComplianceReporting disabled or service starting)')
    }

    if ($issues.Count -gt 0) {
        $text = 'Reboot Manager unhealthy: ' + ($issues -join '; ')
        if ($text.Length -gt 2000) { $text = $text.Substring(0, 2000) }
        Write-Output $text
        exit 1
    }
    Write-Output 'Reboot Manager healthy.'
    exit 0
}
catch {
    Write-Output ('Reboot Manager health check failed: {0}' -f $_.Exception.Message)
    exit 1
}
