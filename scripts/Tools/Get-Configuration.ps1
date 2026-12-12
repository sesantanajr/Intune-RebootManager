#Requires -Version 5.1
<#
.SYNOPSIS
    Lists the Reboot Manager policy values configured on this computer and, optionally, the effective values.
.DESCRIPTION
    Reads HKLM\SOFTWARE\Policies\Jornada365\RebootManager (64-bit view). With -Effective it runs
    "RebootManager.Diagnostics.exe effective-policy" to show every value after defaults and normalization. Read-only.
.PARAMETER Effective
    Shows the effective policy (all values) computed by the product.
.EXAMPLE
    .\Get-Configuration.ps1
.EXAMPLE
    .\Get-Configuration.ps1 -Effective
.NOTES
    Windows PowerShell 5.1. Exit codes: 0 success, 1 error.
#>
[CmdletBinding()]
param([switch]$Effective)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$module = Join-Path $PSScriptRoot 'RebootManager.Common.psm1'
if (-not (Test-Path -LiteralPath $module)) { $module = Join-Path $PSScriptRoot '..\Common\RebootManager.Common.psm1' }
Import-Module $module -Force
$paths = Get-RmPaths

if ($Effective) {
    if (-not (Test-Path -LiteralPath $paths.DiagnosticsExe)) { Write-Error 'RebootManager.Diagnostics.exe not found. Is the product installed?'; exit 1 }
    & $paths.DiagnosticsExe effective-policy
    exit $LASTEXITCODE
}

$base = [Microsoft.Win32.RegistryKey]::OpenBaseKey([Microsoft.Win32.RegistryHive]::LocalMachine, [Microsoft.Win32.RegistryView]::Registry64)
$key = $base.OpenSubKey('SOFTWARE\Policies\Jornada365\RebootManager')
if ($null -eq $key) {
    Write-Output 'No policy configured (HKLM\SOFTWARE\Policies\Jornada365\RebootManager does not exist). Defaults apply: audit mode.'
    exit 0
}
try {
    foreach ($name in ($key.GetValueNames() | Sort-Object)) {
        [pscustomobject]@{
            Name  = $name
            Kind  = $key.GetValueKind($name).ToString()
            Value = $key.GetValue($name, $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
        }
    }
}
finally {
    $key.Close()
    $base.Close()
}
exit 0
