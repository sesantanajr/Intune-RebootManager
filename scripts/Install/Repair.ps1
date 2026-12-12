#Requires -Version 5.1
<#
.SYNOPSIS
    Repairs an existing Jornada 365 Reboot Manager installation without reinstalling it.
.DESCRIPTION
    Recreates missing data folders and their ACLs, re-registers the event source and the service (binary path, delayed automatic
    start, recovery actions) and starts the service. The cycle state is kept. Run from the installed Scripts folder or the package.
    It never restarts the computer. If the binaries are missing, redeploy the Win32 app instead.
.EXAMPLE
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File "C:\Program Files\Jornada365\RebootManager\Scripts\Repair.ps1"
.NOTES
    Windows PowerShell 5.1, runs as SYSTEM or administrator. Exit codes: 0 repaired or healthy, 1 failure, 2 not installed.
#>
[CmdletBinding(SupportsShouldProcess)]
param()

$ErrorActionPreference = 'Stop'
$module = Join-Path $PSScriptRoot 'RebootManager.Common.psm1'
if (-not (Test-Path -LiteralPath $module)) { $module = Join-Path $PSScriptRoot 'Scripts\RebootManager.Common.psm1' }
Import-Module $module -Force
if (Invoke-RmSysNativeRelaunch -ScriptPath $PSCommandPath -Parameters $PSBoundParameters) { exit $LASTEXITCODE }
Set-StrictMode -Version Latest

$paths = Get-RmPaths
Initialize-RmLog -Name 'Repair' | Out-Null
$exitCode = 0
try {
    Write-RmLog 'Repair started.'
    if (-not (Test-RmAdministrator)) { throw 'Administrator or SYSTEM rights are required.' }
    foreach ($file in @($paths.ServiceExe, $paths.AgentExe)) {
        if (-not (Test-Path -LiteralPath $file)) {
            Write-RmLog ('Missing binary {0}: redeploy the Win32 app.' -f $file) 'Error'
            $exitCode = 2
        }
    }
    if ($exitCode -eq 0) {
        Set-RmDataAcl
        Register-RmEventSource
        Register-RmService
        $svc = Get-Service -Name $paths.ServiceName
        if ($svc.Status -ne 'Running' -and $PSCmdlet.ShouldProcess($paths.ServiceName, 'Start service')) {
            Start-Service -Name $paths.ServiceName
            if (-not (Wait-RmServiceStatus -Name $paths.ServiceName -Status 'Running' -TimeoutSeconds 60)) { throw 'The service did not start.' }
        }
        Write-RmLog 'Repair completed: service running.'
    }
}
catch {
    Write-RmLog ('Repair failed: {0} (line {1})' -f $_.Exception.Message, $_.InvocationInfo.ScriptLineNumber) 'Error'
    $exitCode = 1
}
finally {
    Write-RmLog ('Repair finished with exit code {0}.' -f $exitCode)
}
exit $exitCode
