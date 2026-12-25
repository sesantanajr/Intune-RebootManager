#Requires -Version 5.1

<#
.SYNOPSIS
    Validates the Reboot Manager policy of this computer, or a policy example file, with the validator of the product.
.DESCRIPTION
    Runs "RebootManager.Diagnostics.exe validate-policy", which also tells whether the policy restarts the computer automatically. An
    invalid policy never causes a restart: the service keeps the last valid one and reports the problem. Read-only.
.PARAMETER File
    JSON file to validate (as in examples/Policies) instead of the registry.
.PARAMETER DiagnosticsPath
    Path of RebootManager.Diagnostics.exe when the product is not installed, for example in the bin folder of the package.
.EXAMPLE
    .\Test-Configuration.ps1
.EXAMPLE
    .\Test-Configuration.ps1 -File .\examples\Policies\Strict.json -DiagnosticsPath .\out\bin\RebootManager.Diagnostics.exe
.NOTES
    Windows PowerShell 5.1 or PowerShell 7. Exit codes: 0 valid, 1 invalid or error.
#>
[CmdletBinding()]
param([string]$File, [string]$DiagnosticsPath)

$ErrorActionPreference = 'Stop'
$module = Join-Path $PSScriptRoot 'RebootManager.Common.psm1'
if (-not (Test-Path -LiteralPath $module)) { $module = Join-Path $PSScriptRoot '..\Common\RebootManager.Common.psm1' }
Import-Module $module -Force
$exe, $arguments = Get-RmRelaunchCommand -ScriptPath $PSCommandPath -Parameters $PSBoundParameters
if ($exe) { & $exe @arguments; exit $LASTEXITCODE }

if (-not $DiagnosticsPath) { $DiagnosticsPath = (Get-RmPaths).DiagnosticsExe }
if (-not (Test-Path -LiteralPath $DiagnosticsPath)) { Write-Error ('Diagnostics tool not found: {0}' -f $DiagnosticsPath) -ErrorAction Continue; exit 1 }

if ($File) { & $DiagnosticsPath validate-policy --file (Resolve-Path -LiteralPath $File).ProviderPath } else { & $DiagnosticsPath validate-policy }
exit $LASTEXITCODE
