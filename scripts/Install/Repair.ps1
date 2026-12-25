#Requires -Version 5.1

<#
.SYNOPSIS
    Repairs an installation of Jornada 365 Reboot Manager without the package.
.DESCRIPTION
    Undoes a setup that was interrupted, so that the previous version works again. Otherwise it compares the installed files with the
    list of the package, restores the permissions of the data folder, the event source, the service (path, delayed automatic start,
    recovery actions) and the entry in Settings > Apps, and starts the service. A service that runs but does not answer is restarted.
    The cycle is kept. It never restarts the computer.
    Damaged or missing files need the package: deploy the Win32 app again.
.EXAMPLE
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File "C:\Program Files\Jornada365\RebootManager\Scripts\Repair.ps1"
.NOTES
    Windows PowerShell 5.1, SYSTEM or administrator. Exit codes: 0 the service runs and answers, or the previous version runs again; 1 failed;
    2 not installed, or files are damaged; 1618 another setup is running or files are in use, try again later.
#>
[CmdletBinding(SupportsShouldProcess)]
param()

$ErrorActionPreference = 'Stop'
$modules = $PSScriptRoot
if (-not (Test-Path -LiteralPath (Join-Path $modules 'RebootManager.Common.psm1'))) { $modules = Join-Path $PSScriptRoot 'Scripts' }
Import-Module (Join-Path $modules 'RebootManager.Common.psm1') -Force
$exe, $arguments = Get-RmRelaunchCommand -ScriptPath $PSCommandPath -Parameters $PSBoundParameters -WindowsPowerShell
if ($exe) { & $exe @arguments; exit $LASTEXITCODE }
Import-Module (Join-Path $modules 'RebootManager.Setup.psm1') -Force
Set-StrictMode -Version Latest

$paths = Get-RmPaths
$lock = $null
$exitCode = 0
try {
    if (-not $WhatIfPreference) {
        if (-not (Test-RmAdministrator)) { throw 'Administrator or SYSTEM rights are required.' }
        $lock = Enter-RmSetup
        if (-not $lock) { throw (New-RmError 'Another installation, repair or removal is still running.' TryAgain) }
    }
    $damaged = @('the application')
    if (Test-Path -LiteralPath $paths.InstallDir) { $damaged = @(Test-RmInstalledFiles -InstallDir $paths.InstallDir) }
    if (Test-Path -LiteralPath $paths.SetupUndo) {
        if ($PSCmdlet.ShouldProcess($paths.InstallDir, 'Undo the setup that was interrupted')) {
            Protect-RmDataFolder
            Initialize-RmLog -Name 'Repair' -Echo
            Write-RmLog 'The last setup was interrupted. What it had changed is undone.' 'Warning'
            Undo-RmSetup
            $service = Get-Service -Name $paths.ServiceName -ErrorAction SilentlyContinue
            if (-not $service) { $exitCode = 2 } elseif ($service.Status -ne 'Running') { $exitCode = 1 }
        }
    }
    elseif ($damaged) {
        $exitCode = 2
        Write-RmLog ('Missing or damaged: {0}. Deploy the Win32 app again.' -f ($damaged -join ', ')) 'Error'
    }
    elseif ($PSCmdlet.ShouldProcess($paths.InstallDir, 'Repair')) {
        Protect-RmDataFolder
        Initialize-RmLog -Name 'Repair' -Echo
        $version = (Get-Content -LiteralPath (Join-Path $paths.ScriptsDir 'manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json).version
        $bytes = (Get-ChildItem -LiteralPath $paths.InstallDir -Recurse -File | Measure-Object -Property Length -Sum).Sum
        Register-RmEventSource
        Register-RmService
        Set-RmValues -Key $paths.ProductKey -Values @{ Version = $version; InstallPath = $paths.InstallDir }
        Set-RmValues -Key $paths.UninstallKey -Values (Get-RmUninstallEntry -Version $version -Bytes $bytes)
        if ((Get-Service -Name $paths.ServiceName).Status -eq 'Running') {
            try { Wait-RmServiceReady -Version $version -TimeoutSeconds 30 }
            catch {
                Write-RmLog ('{0} It is restarted.' -f $_.Exception.Message) 'Warning'
                Stop-RmProduct
                Register-RmService
            }
        }
        if ((Get-Service -Name $paths.ServiceName).Status -ne 'Running') { Start-RmService }
        Wait-RmServiceReady -Version $version
        Write-RmLog ('Version {0} is in order: the service runs and answers.' -f $version)
    }
}
catch {
    $exitCode = Get-RmExitCode -ErrorRecord $_
    Write-RmLog ('Repair failed: {0} (line {1})' -f $_.Exception.Message, $_.InvocationInfo.ScriptLineNumber) 'Error'
}
finally {
    if ($lock) { $lock.Dispose() }
    Write-RmLog ('Exit code {0}.' -f $exitCode)
}
exit $exitCode
