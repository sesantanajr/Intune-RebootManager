#Requires -Version 5.1

<#
.SYNOPSIS
    Shows the Reboot Manager status of this computer: installation, service, cycle, deadline, snoozes and compliance.
.DESCRIPTION
    Asks the service. When it does not answer, the last status that it published in the registry is shown; "Source" tells which one it
    is. Read-only.
.PARAMETER AsJson
    Returns one line of JSON instead of an object.
.EXAMPLE
    .\Get-Status.ps1
.EXAMPLE
    .\Get-Status.ps1 -AsJson
.NOTES
    Windows PowerShell 5.1 or PowerShell 7. Exit codes: 0 status read, 2 not installed.
#>
[CmdletBinding()]
param([switch]$AsJson)

$ErrorActionPreference = 'Stop'
$module = Join-Path $PSScriptRoot 'RebootManager.Common.psm1'
if (-not (Test-Path -LiteralPath $module)) { $module = Join-Path $PSScriptRoot '..\Common\RebootManager.Common.psm1' }
Import-Module $module -Force
$exe, $arguments = Get-RmRelaunchCommand -ScriptPath $PSCommandPath -Parameters $PSBoundParameters
if ($exe) { & $exe @arguments; exit $LASTEXITCODE }

$status = Get-RmStatus
if ($AsJson) { $status | ConvertTo-Json -Compress } else { $status }
if (-not $status.Installed) { exit 2 }
exit 0
