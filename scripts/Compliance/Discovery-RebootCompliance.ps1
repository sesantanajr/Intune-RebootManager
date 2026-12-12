<#
.SYNOPSIS
    Intune custom compliance discovery script for Jornada 365 Reboot Manager.
.DESCRIPTION
    Returns one line of compressed JSON with the settings evaluated by RebootCompliance.json. Intune runs custom compliance
    discovery scripts as SYSTEM in a 32-bit host by default, so the registry is read through the 64-bit view explicitly.
    Read-only. It never restarts the computer.
.NOTES
    Windows PowerShell 5.1. Standalone file. Upload with RebootCompliance.json.
#>
$ErrorActionPreference = 'Stop'

function Get-Value64 {
    param([string]$SubKey, [string]$Name)
    $base = [Microsoft.Win32.RegistryKey]::OpenBaseKey([Microsoft.Win32.RegistryHive]::LocalMachine, [Microsoft.Win32.RegistryView]::Registry64)
    try {
        $key = $base.OpenSubKey($SubKey)
        if ($null -eq $key) { return $null }
        try { return $key.GetValue($Name, $null) } finally { $key.Close() }
    }
    finally { $base.Close() }
}

$result = [ordered]@{
    RebootManagerInstalled = $false
    ServiceRunning         = $false
    PolicyValid            = $false
    WithinMaximumUptime    = $true
    UptimeHours            = 0.0
    ComplianceState        = 'NotEvaluated'
    ManagementMode         = 'Unknown'
}
try {
    $programFiles = $env:ProgramW6432
    if ([string]::IsNullOrEmpty($programFiles)) { $programFiles = $env:ProgramFiles }
    $result.RebootManagerInstalled = Test-Path -LiteralPath (Join-Path $programFiles 'Jornada365\RebootManager\RebootManager.Service.exe')
    $svc = Get-Service -Name 'J365RebootManager' -ErrorAction SilentlyContinue
    $result.ServiceRunning = ($null -ne $svc -and $svc.Status -eq 'Running')

    $status = 'SOFTWARE\Jornada365\RebootManager\Status'
    $compliance = Get-Value64 -SubKey $status -Name 'Compliance'
    if ($compliance) {
        $result.ComplianceState = [string]$compliance
        $result.WithinMaximumUptime = ($compliance -ne 'Overdue')
        $uptime = Get-Value64 -SubKey $status -Name 'UptimeHours'
        if ($uptime) { $result.UptimeHours = [Math]::Round([double]::Parse([string]$uptime, [Globalization.CultureInfo]::InvariantCulture), 1) }
        $result.PolicyValid = ([int](Get-Value64 -SubKey $status -Name 'PolicyValid') -eq 1)
        $mode = Get-Value64 -SubKey $status -Name 'Mode'
        if ($mode) { $result.ManagementMode = [string]$mode }
    }
    else {
        $os = Get-CimInstance -ClassName Win32_OperatingSystem
        $result.UptimeHours = [Math]::Round(((Get-Date) - $os.LastBootUpTime).TotalHours, 1)
        $max = Get-Value64 -SubKey 'SOFTWARE\Policies\Jornada365\RebootManager' -Name 'MaximumUptimeHours'
        if ($null -eq $max) { $max = 168 }
        $result.WithinMaximumUptime = ($result.UptimeHours -le [int]$max)
    }
}
catch {
    $result.ComplianceState = 'Error'
}
return ($result | ConvertTo-Json -Compress)
