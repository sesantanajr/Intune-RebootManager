#Requires -Version 5.1
<#
.SYNOPSIS
    Removes Jornada 365 Reboot Manager (uninstall command of the Intune Win32 app).
.DESCRIPTION
    Removes the service, the agents, the files, the shortcut that notifications need, the registration of the application, the cycle and
    the image cache. Logs, diagnostics and branding images stay unless -RemoveAllData is used. Policy values under
    HKLM\SOFTWARE\Policies are never touched: they belong to Intune or Group Policy. It never restarts the computer.
.PARAMETER RemoveAllData
    Also removes logs, diagnostics, branding images and the event source.
.PARAMETER Elevate
    Asks for administrator rights when they are missing. Used by the entry in Settings > Apps.
.EXAMPLE
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Uninstall.ps1
.NOTES
    Windows PowerShell 5.1, SYSTEM or administrator. Exit codes: 0 removed, or was not installed; 1 failed; 1602 the user declined the
    administrator rights; 1618 another setup is running or files are in use, try again later (Intune does).
#>
[CmdletBinding(SupportsShouldProcess)]
param([switch]$RemoveAllData, [switch]$Elevate)

$ErrorActionPreference = 'Stop'
$modules = $PSScriptRoot
if (-not (Test-Path -LiteralPath (Join-Path $modules 'RebootManager.Common.psm1'))) { $modules = Join-Path $PSScriptRoot 'Scripts' }
Import-Module (Join-Path $modules 'RebootManager.Common.psm1') -Force
if ($Elevate -and -not (Test-RmAdministrator)) {
    $arguments = '-NoProfile -ExecutionPolicy Bypass -File "{0}"' -f $PSCommandPath
    if ($RemoveAllData) { $arguments += ' -RemoveAllData' }
    try { exit (Start-Process -FilePath 'powershell.exe' -ArgumentList $arguments -Verb RunAs -Wait -PassThru).ExitCode }
    catch [ComponentModel.Win32Exception], [InvalidOperationException] { Write-Host 'Administrator rights are required. Nothing was removed.'; exit 1602 }
}
$exe, $arguments = Get-RmRelaunchCommand -ScriptPath $PSCommandPath -Parameters $PSBoundParameters -WindowsPowerShell
if ($exe) { & $exe @arguments; exit $LASTEXITCODE }
Import-Module (Join-Path $modules 'RebootManager.Setup.psm1') -Force
Set-StrictMode -Version Latest
# The folder of this script is about to disappear: it must not be the current folder of this process.
Set-Location -LiteralPath $env:SystemRoot
[Environment]::CurrentDirectory = $env:SystemRoot

$paths = Get-RmPaths
$lock = $null
$exitCode = 0
try {
    if (-not $WhatIfPreference) {
        if (-not (Test-RmAdministrator)) { throw 'Administrator or SYSTEM rights are required.' }
        $lock = Enter-RmSetup
        if (-not $lock) { throw (New-RmError 'Another installation, repair or removal is still running.' TryAgain) }
        Initialize-RmLog -Name 'Install' -Echo
    }
    if ($PSCmdlet.ShouldProcess($paths.InstallDir, 'Remove Jornada 365 Reboot Manager')) {
        Write-RmLog ('Removal started (all data: {0}).' -f [bool]$RemoveAllData)
        Stop-RmProduct
        Unregister-RmService

        $product = Get-RmValues -Key $paths.ProductKey -Name 'ShortcutPath'
        $programs = [Environment]::GetFolderPath('CommonPrograms') + '\'
        if ($product -and $product['ShortcutPath'] -and $product['ShortcutPath'].StartsWith($programs, [StringComparison]::OrdinalIgnoreCase) -and (Test-Path -LiteralPath $product['ShortcutPath'])) {
            Remove-Item -LiteralPath $product['ShortcutPath'] -Force
            Write-RmLog ('Shortcut removed: {0}' -f $product['ShortcutPath'])
        }
        # Name and icon of the notifications, registered by the agent for each user. Users who are not signed in keep an unused entry.
        foreach ($user in @(Get-ChildItem -LiteralPath 'Registry::HKEY_USERS' -ErrorAction SilentlyContinue | Where-Object { $_.PSChildName -match '^S-1-(5-21|12-1)-[\d-]+$' })) {
            $entry = 'Registry::HKEY_USERS\{0}\Software\Classes\AppUserModelId\Jornada365.RebootManager' -f $user.PSChildName
            if (Test-Path -LiteralPath $entry) { Remove-Item -LiteralPath $entry -Recurse -Force -ErrorAction SilentlyContinue }
        }

        foreach ($folder in @($paths.InstallDir, ($paths.InstallDir + '.new'), ($paths.InstallDir + '.old'), ($paths.InstallDir + '.staging'))) {
            if (-not (Remove-RmFolder -Path $folder)) { throw (New-RmError ('{0} is still in use by another program.' -f $folder) TryAgain) }
        }
        Write-RmLog 'Files removed.'

        $data = @($paths.StateDir, $paths.CacheDir)
        if ($RemoveAllData) { $data = @($paths.DataDir) }
        if (Test-RmTrustedFolder -Path $paths.DataDir) {
            foreach ($folder in $data) { if (-not (Remove-RmFolder -Path $folder)) { throw (New-RmError ('{0} is still in use by another program.' -f $folder) TryAgain) } }
            Write-RmLog 'Cycle and image cache removed.'
        }
        if ($RemoveAllData -and [Diagnostics.EventLog]::SourceExists($paths.EventSource)) { Remove-EventLog -Source $paths.EventSource }

        # Last, so that a removal that failed half way can be repeated.
        foreach ($key in @($paths.UninstallKey, $paths.ProductKey)) { if (Test-Path -LiteralPath $key) { Remove-Item -LiteralPath $key -Recurse -Force } }
        $vendor = Split-Path $paths.ProductKey -Parent
        if ((Test-Path -LiteralPath $vendor) -and -not (Get-ChildItem -LiteralPath $vendor) -and -not (Get-Item -LiteralPath $vendor).Property) { Remove-Item -LiteralPath $vendor -Force }
        if (Test-Path -LiteralPath $paths.PolicyKey) { Write-RmLog 'The policy values stay: remove the assignment in Intune or Group Policy to clear them.' }
        Write-RmLog 'Removed.'
    }
}
catch {
    $exitCode = Get-RmExitCode -ErrorRecord $_
    Write-RmLog ('Removal failed: {0} (line {1})' -f $_.Exception.Message, $_.InvocationInfo.ScriptLineNumber) 'Error'
}
finally {
    if ($lock) { $lock.Dispose() }
    foreach ($folder in @((Split-Path $paths.InstallDir -Parent), (Split-Path $paths.DataDir -Parent))) {
        if (-not $WhatIfPreference -and (Test-Path -LiteralPath $folder) -and -not (Get-ChildItem -LiteralPath $folder -Force)) { Remove-Item -LiteralPath $folder -Force -ErrorAction SilentlyContinue }
    }
    Write-RmLog ('Exit code {0}.' -f $exitCode)
}
exit $exitCode
