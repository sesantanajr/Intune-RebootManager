#Requires -Version 5.1
<#
.SYNOPSIS
    Removes Jornada 365 Reboot Manager (Intune Win32 app uninstall command).
.DESCRIPTION
    Stops and deletes the service, stops the user agents, removes the binaries, the Start menu shortcut used for toast
    notifications, the product and status registry keys and the cycle state and image cache. Logs and diagnostics are kept unless
    -RemoveAllData is used. Policy values under HKLM\SOFTWARE\Policies are never touched: they belong to Intune or Group Policy.
    It never restarts the computer.
.PARAMETER RemoveAllData
    Also deletes logs, diagnostics and branding assets under C:\ProgramData\Jornada365\RebootManager.
.EXAMPLE
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Uninstall.ps1
.NOTES
    Windows PowerShell 5.1, runs as SYSTEM. Exit codes: 0 success (also when not installed), 1 failure.
#>
[CmdletBinding(SupportsShouldProcess)]
param([switch]$RemoveAllData)

$ErrorActionPreference = 'Stop'
$module = Join-Path $PSScriptRoot 'RebootManager.Common.psm1'
if (-not (Test-Path -LiteralPath $module)) { $module = Join-Path $PSScriptRoot 'Scripts\RebootManager.Common.psm1' }
$tempModule = Join-Path $env:TEMP ('RebootManager.Common.{0}.psm1' -f [guid]::NewGuid().ToString('N'))
Copy-Item -LiteralPath $module -Destination $tempModule -Force
Import-Module $tempModule -Force
if (Invoke-RmSysNativeRelaunch -ScriptPath $PSCommandPath -Parameters $PSBoundParameters) { Remove-Item -LiteralPath $tempModule -Force -ErrorAction SilentlyContinue; exit $LASTEXITCODE }
Set-StrictMode -Version Latest

$paths = Get-RmPaths
Initialize-RmLog -Name 'Install' | Out-Null
$exitCode = 0
try {
    Write-RmLog 'Uninstall started.'
    if (-not (Test-RmAdministrator)) { throw 'Administrator or SYSTEM rights are required.' }

    $svc = Get-Service -Name $paths.ServiceName -ErrorAction SilentlyContinue
    if ($svc -and $PSCmdlet.ShouldProcess($paths.ServiceName, 'Stop and delete service')) {
        if ($svc.Status -ne 'Stopped') {
            Stop-Service -Name $paths.ServiceName -Force -ErrorAction SilentlyContinue
            [void](Wait-RmServiceStatus -Name $paths.ServiceName -Status 'Stopped' -TimeoutSeconds 60)
        }
        & sc.exe delete $paths.ServiceName | Out-Null
        if (-not (Wait-RmServiceStatus -Name $paths.ServiceName -Status 'Missing' -TimeoutSeconds 30)) {
            Write-RmLog 'Service marked for deletion; it disappears when all handles are closed.' 'Warning'
        }
        Write-RmLog 'Service removed.'
    }
    Stop-RmAgents

    # Start menu shortcut created by the service (carries the toast AppUserModelID).
    $shortcut = $null
    if (Test-Path -LiteralPath $paths.ProductKey) {
        $shortcut = (Get-ItemProperty -LiteralPath $paths.ProductKey -ErrorAction SilentlyContinue).ShortcutPath
    }
    $programs = [Environment]::GetFolderPath('CommonPrograms')
    if ($shortcut -and $shortcut.StartsWith($programs, [StringComparison]::OrdinalIgnoreCase) -and (Test-Path -LiteralPath $shortcut)) {
        if ($PSCmdlet.ShouldProcess($shortcut, 'Remove shortcut')) {
            Remove-Item -LiteralPath $shortcut -Force
            Write-RmLog ('Shortcut removed: {0}' -f $shortcut)
        }
    }

    if ((Test-Path -LiteralPath $paths.InstallDir) -and $PSCmdlet.ShouldProcess($paths.InstallDir, 'Remove binaries')) {
        Remove-Item -LiteralPath $paths.InstallDir -Recurse -Force
        $parent = Split-Path $paths.InstallDir -Parent
        if ((Test-Path -LiteralPath $parent) -and -not (Get-ChildItem -LiteralPath $parent -Force)) { Remove-Item -LiteralPath $parent -Force }
        Write-RmLog 'Binaries removed.'
    }

    $dataTargets = @($paths.StateDir, $paths.CacheDir)
    if ($RemoveAllData) { $dataTargets = @($paths.DataDir) }
    foreach ($dir in $dataTargets) {
        if ((Test-Path -LiteralPath $dir) -and $PSCmdlet.ShouldProcess($dir, 'Remove data')) {
            Remove-Item -LiteralPath $dir -Recurse -Force
            Write-RmLog ('Removed {0}' -f $dir)
        }
    }

    if ((Test-Path -LiteralPath $paths.ProductKey) -and $PSCmdlet.ShouldProcess($paths.ProductKey, 'Remove product registry key')) {
        Remove-Item -LiteralPath $paths.ProductKey -Recurse -Force
        $vendor = Split-Path $paths.ProductKey -Parent
        if ((Test-Path -LiteralPath $vendor) -and -not (Get-ChildItem -LiteralPath $vendor) -and -not (Get-Item -LiteralPath $vendor).Property) {
            Remove-Item -LiteralPath $vendor -Force
        }
        Write-RmLog 'Product registry key removed.'
    }

    if ([Diagnostics.EventLog]::SourceExists($paths.EventSource) -and $RemoveAllData -and $PSCmdlet.ShouldProcess($paths.EventSource, 'Remove event source')) {
        Remove-EventLog -Source $paths.EventSource
    }

    if (Test-Path -LiteralPath $paths.PolicyKey) {
        Write-RmLog 'Policy values remain under HKLM\SOFTWARE\Policies\Jornada365\RebootManager; remove the Intune or GPO assignment to clear them.'
    }
    Write-RmLog 'Uninstall completed.'
}
catch {
    Write-RmLog ('Uninstall failed: {0} (line {1})' -f $_.Exception.Message, $_.InvocationInfo.ScriptLineNumber) 'Error'
    $exitCode = 1
}
finally {
    Write-RmLog ('Uninstall finished with exit code {0}.' -f $exitCode)
    Remove-Module RebootManager.Common* -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $tempModule -Force -ErrorAction SilentlyContinue
}
exit $exitCode
