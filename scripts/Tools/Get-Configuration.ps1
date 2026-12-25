#Requires -Version 5.1

<#
.SYNOPSIS
    Lists the Reboot Manager policy values configured on this computer or, with -Effective, the values that apply.
.DESCRIPTION
    Reads HKLM\SOFTWARE\Policies\Jornada365\RebootManager. With -Effective it runs "RebootManager.Diagnostics.exe effective-policy",
    which shows every value after defaults and corrections. Read-only.
.PARAMETER Effective
    Shows all values as the product uses them (JSON).
.EXAMPLE
    .\Get-Configuration.ps1
.EXAMPLE
    .\Get-Configuration.ps1 -Effective
.NOTES
    Windows PowerShell 5.1 or PowerShell 7. Exit codes: 0 success; 1 not installed, or the policy is invalid (-Effective).
    The last part writes objects and then simply ends: with "exit" Windows PowerShell would drop the table before it is shown.
#>
[CmdletBinding()]
param([switch]$Effective)

$ErrorActionPreference = 'Stop'
$module = Join-Path $PSScriptRoot 'RebootManager.Common.psm1'
if (-not (Test-Path -LiteralPath $module)) { $module = Join-Path $PSScriptRoot '..\Common\RebootManager.Common.psm1' }
Import-Module $module -Force
$exe, $arguments = Get-RmRelaunchCommand -ScriptPath $PSCommandPath -Parameters $PSBoundParameters
if ($exe) { & $exe @arguments; exit $LASTEXITCODE }
$paths = Get-RmPaths

if ($Effective) {
    if (-not (Test-Path -LiteralPath $paths.DiagnosticsExe)) { Write-Error 'RebootManager.Diagnostics.exe not found: the product is not installed.' -ErrorAction Continue; exit 1 }
    & $paths.DiagnosticsExe effective-policy
    exit $LASTEXITCODE
}

if (-not (Test-Path -LiteralPath $paths.PolicyKey)) {
    Write-Output 'No policy on this computer. The defaults apply: the product only observes (audit mode).'
}
else {
    $key = Get-Item -LiteralPath $paths.PolicyKey
    foreach ($name in ($key.GetValueNames() | Sort-Object)) {
        [pscustomobject]@{ Name = $name; Kind = $key.GetValueKind($name).ToString(); Value = $key.GetValue($name, $null, 'DoNotExpandEnvironmentNames') }
    }
}
