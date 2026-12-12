<#
.SYNOPSIS
    Intune Remediations remediation for overdue devices: asks Reboot Manager to evaluate and remind the user now.
.DESCRIPTION
    Intune Remediations must not restart devices. This script never restarts: it only asks the service to re-read the policy and
    evaluate immediately (RebootManager.Diagnostics.exe reevaluate), so the user receives the current reminder. The restart itself
    is decided by the service according to the assigned policy (deadline, snoozes, countdown).
.NOTES
    Windows PowerShell 5.1, SYSTEM, 64-bit. Standalone file. Exit codes: 0 request sent, 1 not possible.
#>
$ErrorActionPreference = 'Stop'
try {
    $programFiles = $env:ProgramW6432
    if ([string]::IsNullOrEmpty($programFiles)) { $programFiles = $env:ProgramFiles }
    $exe = Join-Path $programFiles 'Jornada365\RebootManager\RebootManager.Diagnostics.exe'
    if (-not (Test-Path -LiteralPath $exe)) { Write-Output 'Reboot Manager is not installed: deploy the Win32 app to manage restarts.'; exit 1 }
    $svc = Get-Service -Name 'J365RebootManager' -ErrorAction SilentlyContinue
    if ($null -eq $svc -or $svc.Status -ne 'Running') { Write-Output 'Reboot Manager service is not running: see the health remediation.'; exit 1 }
    $out = (& $exe reevaluate 2>&1 | Out-String).Trim()
    if ($LASTEXITCODE -ne 0) { Write-Output ('Re-evaluation not accepted: {0}' -f $out); exit 1 }
    Write-Output 'Re-evaluation requested; the user is reminded according to the policy. No restart was performed by this script.'
    exit 0
}
catch {
    Write-Output ('Reboot compliance remediation failed: {0}' -f $_.Exception.Message)
    exit 1
}
