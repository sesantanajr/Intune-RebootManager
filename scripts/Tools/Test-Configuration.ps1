#Requires -Version 5.1
<#
.SYNOPSIS
    Validates the Reboot Manager policy (registry) or a policy example file with the product's own validator.
.DESCRIPTION
    Runs "RebootManager.Diagnostics.exe validate-policy". An invalid policy never causes an automatic restart: the service keeps
    the last-known-good policy and reports PolicyError. Read-only.
.PARAMETER File
    Optional examples/Policies JSON file to validate instead of the registry.
.PARAMETER DiagnosticsPath
    Optional path to RebootManager.Diagnostics.exe (for example a build output folder).
.EXAMPLE
    .\Test-Configuration.ps1
.EXAMPLE
    .\Test-Configuration.ps1 -File .\examples\Policies\Strict.json
.NOTES
    Windows PowerShell 5.1. Exit codes: 0 valid, 1 invalid or error.
#>
[CmdletBinding()]
param([string]$File, [string]$DiagnosticsPath)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$module = Join-Path $PSScriptRoot 'RebootManager.Common.psm1'
if (-not (Test-Path -LiteralPath $module)) { $module = Join-Path $PSScriptRoot '..\Common\RebootManager.Common.psm1' }
Import-Module $module -Force
$paths = Get-RmPaths
$exe = $paths.DiagnosticsExe
if ($DiagnosticsPath) { $exe = $DiagnosticsPath }
if (-not (Test-Path -LiteralPath $exe)) { Write-Error ('Diagnostics tool not found: {0}' -f $exe); exit 1 }

if ($File) {
    $full = (Resolve-Path -LiteralPath $File).Path
    & $exe validate-policy --file $full
}
else {
    & $exe validate-policy
}
exit $LASTEXITCODE
