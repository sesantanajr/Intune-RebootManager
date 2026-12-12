#Requires -Version 5.1
<#
.SYNOPSIS
    Resets the Reboot Manager cycle state (support use).
.DESCRIPTION
    Stops the service, moves state.json and its backup to the Diagnostics folder, and starts the service again. The service then
    starts a new cycle anchored at the current boot with the first-installation grace period and the minimum notice, so a reset
    never causes an immediate restart. Policies are not changed. It never restarts the computer.
.PARAMETER Force
    Skips the confirmation prompt.
.EXAMPLE
    .\Reset-State.ps1 -WhatIf
.EXAMPLE
    .\Reset-State.ps1 -Force
.NOTES
    Windows PowerShell 5.1, administrator or SYSTEM. Exit codes: 0 success, 1 failure.
#>
[CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'High')]
param([switch]$Force)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$module = Join-Path $PSScriptRoot 'RebootManager.Common.psm1'
if (-not (Test-Path -LiteralPath $module)) { $module = Join-Path $PSScriptRoot '..\Common\RebootManager.Common.psm1' }
Import-Module $module -Force
$paths = Get-RmPaths
Initialize-RmLog -Name 'Repair' | Out-Null
if ($Force -and -not $PSBoundParameters.ContainsKey('Confirm')) { $ConfirmPreference = 'None' }

$exitCode = 0
try {
    if (-not (Test-RmAdministrator)) { throw 'Administrator or SYSTEM rights are required.' }
    if (-not $PSCmdlet.ShouldProcess($paths.StateDir, 'Reset the restart cycle state')) { exit 0 }
    $svc = Get-Service -Name $paths.ServiceName -ErrorAction SilentlyContinue
    $wasRunning = $svc -and $svc.Status -eq 'Running'
    if ($wasRunning) {
        Stop-Service -Name $paths.ServiceName -Force
        if (-not (Wait-RmServiceStatus -Name $paths.ServiceName -Status 'Stopped' -TimeoutSeconds 60)) { throw 'The service did not stop.' }
    }
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    foreach ($name in @('state.json', 'state.json.bak')) {
        $file = Join-Path $paths.StateDir $name
        if (Test-Path -LiteralPath $file) {
            Move-Item -LiteralPath $file -Destination (Join-Path $paths.DiagnosticsDir ('{0}.reset-{1}' -f $name, $stamp)) -Force
        }
    }
    Write-RmLog ('Cycle state reset by {0}; previous state kept in {1}.' -f [Security.Principal.WindowsIdentity]::GetCurrent().Name, $paths.DiagnosticsDir) 'Warning'
    if ($wasRunning) {
        Start-Service -Name $paths.ServiceName
        [void](Wait-RmServiceStatus -Name $paths.ServiceName -Status 'Running' -TimeoutSeconds 60)
    }
    Write-Output 'State reset. A new cycle starts with the first-installation grace period.'
}
catch {
    Write-RmLog ('Reset failed: {0}' -f $_.Exception.Message) 'Error'
    Write-Error $_.Exception.Message -ErrorAction Continue
    $exitCode = 1
}
exit $exitCode
