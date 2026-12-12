<#
.SYNOPSIS
    Intune Remediations remediation: restores the Reboot Manager service without reinstalling and without restarting the computer.
.DESCRIPTION
    Sets the service to delayed automatic start when it was disabled, restores the recovery actions and starts it. If the product
    files are missing, it reports that the Win32 app must be redeployed (it never downloads or installs anything). It does not
    change policies. It never restarts the computer.
.NOTES
    Windows PowerShell 5.1, SYSTEM, 64-bit. Standalone file. Exit codes: 0 remediated, 1 could not remediate.
#>
$ErrorActionPreference = 'Stop'
try {
    $programFiles = $env:ProgramW6432
    if ([string]::IsNullOrEmpty($programFiles)) { $programFiles = $env:ProgramFiles }
    $installDir = Join-Path $programFiles 'Jornada365\RebootManager'
    if (-not (Test-Path -LiteralPath (Join-Path $installDir 'RebootManager.Service.exe'))) {
        Write-Output 'Reboot Manager files are missing: redeploy the Win32 app (no action taken).'
        exit 1
    }
    $svc = Get-Service -Name 'J365RebootManager' -ErrorAction SilentlyContinue
    if ($null -eq $svc) {
        $repair = Join-Path $installDir 'Scripts\Repair.ps1'
        if (Test-Path -LiteralPath $repair) {
            & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $repair | Out-Null
            $svc = Get-Service -Name 'J365RebootManager' -ErrorAction SilentlyContinue
        }
        if ($null -eq $svc) { Write-Output 'Service not registered and Repair.ps1 failed: redeploy the Win32 app.'; exit 1 }
    }
    $done = New-Object System.Collections.Generic.List[string]
    if ($svc.StartType -eq 'Disabled') {
        & sc.exe config J365RebootManager start= delayed-auto | Out-Null
        $done.Add('start type restored')
    }
    & sc.exe failure J365RebootManager reset= 86400 actions= restart/60000/restart/60000/restart/300000 | Out-Null
    if ((Get-Service -Name 'J365RebootManager').Status -ne 'Running') {
        Start-Service -Name 'J365RebootManager'
        (Get-Service -Name 'J365RebootManager').WaitForStatus('Running', [TimeSpan]::FromSeconds(60))
        $done.Add('service started')
    }
    if ($done.Count -eq 0) { $done.Add('no change needed') }
    Write-Output ('Reboot Manager remediation: ' + ($done -join '; '))
    exit 0
}
catch {
    Write-Output ('Reboot Manager remediation failed: {0}' -f $_.Exception.Message)
    exit 1
}
