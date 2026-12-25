#Requires -Version 5.1

<#
.SYNOPSIS
    Starts a new Reboot Manager cycle on this computer (support use).
.DESCRIPTION
    Stops the service, moves the cycle (state.json and its backup) to the Diagnostics folder and starts the service again. The new cycle
    counts from the current boot, with the grace period of a first installation and the minimum notice: a reset never causes an immediate
    restart. Policies are not changed. It never restarts the computer.
.PARAMETER Force
    Does not ask for confirmation.
.EXAMPLE
    .\Reset-State.ps1 -WhatIf
.EXAMPLE
    .\Reset-State.ps1 -Force
.NOTES
    Windows PowerShell 5.1, administrator or SYSTEM. Exit codes: 0 done, or not confirmed; 1 failed; 1618 a setup is running.
#>
[CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'High')]
param([switch]$Force)

$ErrorActionPreference = 'Stop'
$modules = $PSScriptRoot
if (-not (Test-Path -LiteralPath (Join-Path $modules 'RebootManager.Common.psm1'))) { $modules = Join-Path $PSScriptRoot '..\Common' }
Import-Module (Join-Path $modules 'RebootManager.Common.psm1') -Force
$exe, $arguments = Get-RmRelaunchCommand -ScriptPath $PSCommandPath -Parameters $PSBoundParameters -WindowsPowerShell
if ($exe) { & $exe @arguments; exit $LASTEXITCODE }
Import-Module (Join-Path $modules 'RebootManager.Setup.psm1') -Force
Set-StrictMode -Version Latest
if ($Force -and -not $PSBoundParameters.ContainsKey('Confirm')) { $ConfirmPreference = 'None' }

$paths = Get-RmPaths
$lock = $null
$exitCode = 0
try {
    if (-not (Test-RmAdministrator)) { throw 'Administrator or SYSTEM rights are required.' }
    if (-not (Test-Path -LiteralPath $paths.ServiceExe)) { throw 'Reboot Manager is not installed.' }
    if ($PSCmdlet.ShouldProcess($paths.StateDir, 'Start a new restart cycle')) {
        $lock = Enter-RmSetup
        if (-not $lock) { throw (New-RmError 'An installation, repair or removal is still running.' TryAgain) }
        Initialize-RmLog -Name 'Repair' -Echo
        $wasRunning = (Get-Service -Name $paths.ServiceName).Status -eq 'Running'
        Stop-RmProduct
        try {
            $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
            foreach ($name in 'state.json', 'state.json.bak') {
                $file = Join-Path $paths.StateDir $name
                if (Test-Path -LiteralPath $file) { Move-Item -LiteralPath $file -Destination (Join-Path $paths.DiagnosticsDir ('{0}.reset-{1}' -f $name, $stamp)) -Force }
            }
        }
        finally {
            Register-RmService
            if ($wasRunning) { Start-RmService }
        }
        Write-RmLog ('New cycle started by {0}. The previous one is kept in {1}.' -f [Security.Principal.WindowsIdentity]::GetCurrent().Name, $paths.DiagnosticsDir) 'Warning'
    }
}
catch {
    $exitCode = Get-RmExitCode -ErrorRecord $_
    Write-RmLog ('Reset failed: {0}' -f $_.Exception.Message) 'Error'
}
finally { if ($lock) { $lock.Dispose() } }
exit $exitCode
