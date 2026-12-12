#Requires -Version 5.1
<#
.SYNOPSIS
    Shows the Reboot Manager status on this computer: service, cycle, deadline, snoozes and compliance.
.DESCRIPTION
    Reads the status published by the service (HKLM\SOFTWARE\Jornada365\RebootManager\Status) plus the OS uptime. It does
    not contact the service; use RebootManager.Diagnostics.exe status for the live status. Read-only.
.PARAMETER AsJson
    Returns compressed JSON instead of an object.
.EXAMPLE
    .\Get-Status.ps1
.EXAMPLE
    .\Get-Status.ps1 -AsJson
.NOTES
    Windows PowerShell 5.1. Exit codes: 0 status read, 2 not installed.
#>
[CmdletBinding()]
param([switch]$AsJson)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$module = Join-Path $PSScriptRoot 'RebootManager.Common.psm1'
if (-not (Test-Path -LiteralPath $module)) { $module = Join-Path $PSScriptRoot '..\Common\RebootManager.Common.psm1' }
Import-Module $module -Force

$status = Get-RmStatus
if ($AsJson) {
    $status | ConvertTo-Json -Compress
}
else {
    $status
}
if (-not $status.Installed) { exit 2 }
exit 0
