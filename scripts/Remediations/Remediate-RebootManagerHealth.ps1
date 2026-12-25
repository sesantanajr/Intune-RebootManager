<#
.SYNOPSIS
    Intune Remediations, remediation: repairs Reboot Manager with what is installed, without restarting the computer.
.DESCRIPTION
    Runs Scripts\Repair.ps1 of the installed product: it undoes a setup that was interrupted, checks the installed files, restores
    permissions, service and recovery actions, and starts the service, or restarts it when it does not answer. Missing or damaged files
    need the Win32 app: this script never downloads or installs anything and does not change policies.
.NOTES
    Windows PowerShell 5.1, SYSTEM. Works in 32-bit and 64-bit PowerShell. Standalone file. Exit codes: 0 repaired, 1 not repaired.
#>
$ErrorActionPreference = 'Stop'
try {
    $program = Join-Path $env:ProgramW6432 'Jornada365\RebootManager'
    $repair = "$program\Scripts\Repair.ps1"
    # The scripts of an interrupted setup know how to undo it. They may still be next to the program. Files are put in place in the order
    # of their names, so when this one is there, the others are too.
    if ((Test-Path -LiteralPath "$program.undo") -and (Test-Path -LiteralPath "$program.new\Scripts\RebootManager.Common.psm1")) { $repair = "$program.new\Scripts\Repair.ps1" }
    if (-not (Test-Path -LiteralPath $repair)) { Write-Output 'Reboot Manager is not installed or incomplete: deploy the Win32 app again.'; exit 1 }
    $ErrorActionPreference = 'Continue' # what a program writes to its error output is not an error of this script
    $lines = @(& "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File $repair)
    $code = $LASTEXITCODE
    $last = $lines | Where-Object { $_ -and $_ -notlike 'Exit code *' } | Select-Object -Last 1
    Write-Output ('Repair of Reboot Manager ended with code {0}: {1}' -f $code, $last)
    if ($code -ne 0) { exit 1 }
    exit 0
}
catch {
    Write-Output ('Repair of Reboot Manager failed: {0}' -f $_.Exception.Message)
    exit 1
}
