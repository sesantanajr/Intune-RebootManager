#Requires -Version 5.1
<#
.SYNOPSIS
    Collects Reboot Manager diagnostics into a ZIP file, anonymized by default.
.DESCRIPTION
    Collects the J365-RebootManager-*.log files (IME logs folder and product Logs folder), the status and policy registry values,
    the service configuration, the product events of the last 14 days, the boot-related system events (6005, 6006, 6008, 1074,
    Kernel-Boot 27, Kernel-Power 41) of the last 30 days, the cycle state file and the live status. Computer name, domain, user names, e-mail
    addresses, IPv4 addresses and user SIDs are replaced with tokens unless -NoAnonymize is used. No content of documents,
    meetings or windows is collected. The ZIP is written to C:\ProgramData\Jornada365\RebootManager\Diagnostics.
.PARAMETER NoAnonymize
    Keeps names and addresses (use only when your support process requires it).
.PARAMETER OutputDirectory
    Folder for the ZIP file.
.EXAMPLE
    .\Export-Diagnostics.ps1
.NOTES
    Windows PowerShell 5.1, administrator or SYSTEM. Exit codes: 0 success, 1 failure.
#>
[CmdletBinding()]
param([switch]$NoAnonymize, [string]$OutputDirectory)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$module = Join-Path $PSScriptRoot 'RebootManager.Common.psm1'
if (-not (Test-Path -LiteralPath $module)) { $module = Join-Path $PSScriptRoot '..\Common\RebootManager.Common.psm1' }
Import-Module $module -Force
$paths = Get-RmPaths
Initialize-RmLog -Name 'Diagnostics' | Out-Null
if (-not $OutputDirectory) { $OutputDirectory = $paths.DiagnosticsDir }

$exitCode = 0
$work = Join-Path $env:TEMP ('J365RM-Diag-{0}' -f [guid]::NewGuid().ToString('N'))
try {
    if (-not (Test-RmAdministrator)) { throw 'Administrator or SYSTEM rights are required.' }
    New-Item -ItemType Directory -Path $work -Force | Out-Null
    $userNames = @()
    if (Test-Path -LiteralPath (Join-Path $env:SystemDrive 'Users')) {
        $userNames = @(Get-ChildItem -LiteralPath (Join-Path $env:SystemDrive 'Users') -Directory -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -notin @('Public', 'Default', 'Default User', 'All Users') } | ForEach-Object { $_.Name })
    }

    function Save-Text {
        param([string]$Name, [AllowEmptyString()][string]$Text)
        if (-not $NoAnonymize) { $Text = ConvertTo-RmAnonymizedText -Text $Text -UserNames $userNames }
        [IO.File]::WriteAllText((Join-Path $work $Name), $Text, [Text.UTF8Encoding]::new($false))
    }

    # Logs
    $logDirs = @($paths.ImeLogsDir, $paths.LogsDir) | Where-Object { Test-Path -LiteralPath $_ }
    foreach ($dir in $logDirs) {
        Get-ChildItem -LiteralPath $dir -File -Filter 'J365-RebootManager-*' -ErrorAction SilentlyContinue | ForEach-Object {
            if ($_.Length -le 20MB) { Save-Text -Name ('log-{0}' -f $_.Name) -Text ([IO.File]::ReadAllText($_.FullName)) }
        }
    }

    # Status, policy, product registry
    Save-Text -Name 'status.json' -Text ((Get-RmStatus) | ConvertTo-Json)
    foreach ($pair in @(@('policy.txt', $paths.PolicyKey), @('product.txt', $paths.ProductKey))) {
        $text = 'Key not present.'
        if (Test-Path -LiteralPath $pair[1]) {
            $text = (Get-ItemProperty -LiteralPath $pair[1] | Select-Object * -ExcludeProperty PS* | Format-List | Out-String -Width 4096)
        }
        Save-Text -Name $pair[0] -Text $text
    }

    # Service configuration
    $sc = (& sc.exe qc $paths.ServiceName 2>&1 | Out-String) + (& sc.exe qfailure $paths.ServiceName 2>&1 | Out-String)
    Save-Text -Name 'service.txt' -Text $sc

    # Product events and boot events
    $since = (Get-Date).AddDays(-14)
    $events = @(Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = $paths.EventSource; StartTime = $since } -ErrorAction SilentlyContinue |
        Select-Object TimeCreated, Id, LevelDisplayName, Message)
    Save-Text -Name 'events-product.txt' -Text ($events | Format-List | Out-String -Width 4096)
    $bootSince = (Get-Date).AddDays(-30)
    $boot = @(Get-WinEvent -FilterHashtable @{ LogName = 'System'; Id = @(6005, 6006, 6008, 1074, 27, 41); StartTime = $bootSince } -ErrorAction SilentlyContinue |
        Where-Object { $_.ProviderName -in @('EventLog', 'User32', 'Microsoft-Windows-Kernel-Boot', 'Microsoft-Windows-Kernel-Power') } |
        Select-Object TimeCreated, Id, ProviderName, Message)
    Save-Text -Name 'events-boot.txt' -Text ($boot | Format-List | Out-String -Width 4096)

    # Cycle state (no personal data besides the user name of the last action, which is anonymized)
    $state = Join-Path $paths.StateDir 'state.json'
    if (Test-Path -LiteralPath $state) { Save-Text -Name 'state.json' -Text ([IO.File]::ReadAllText($state)) }
    $decision = Join-Path $paths.DiagnosticsDir 'last-decision.json'
    if (Test-Path -LiteralPath $decision) { Save-Text -Name 'last-decision.json' -Text ([IO.File]::ReadAllText($decision)) }

    # Live status and policy validation from the product
    if (Test-Path -LiteralPath $paths.DiagnosticsExe) {
        Save-Text -Name 'diagnostics-status.txt' -Text ((& $paths.DiagnosticsExe status 2>&1) | Out-String)
        Save-Text -Name 'diagnostics-validate.txt' -Text ((& $paths.DiagnosticsExe validate-policy 2>&1) | Out-String)
    }

    $os = Get-CimInstance -ClassName Win32_OperatingSystem
    Save-Text -Name 'system.txt' -Text (('OS: {0} {1} build {2}' -f $os.Caption, $os.OSArchitecture, $os.BuildNumber) + "`r`n" +
        ('Last boot: {0:o}' -f $os.LastBootUpTime) + "`r`n" + ('Anonymized: {0}' -f (-not $NoAnonymize)) + "`r`n" +
        ('Collected (UTC): {0:o}' -f (Get-Date).ToUniversalTime()))

    if (-not (Test-Path -LiteralPath $OutputDirectory)) { New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null }
    $zip = Join-Path $OutputDirectory ('J365-RebootManager-Diagnostics-{0}.zip' -f (Get-Date -Format 'yyyyMMdd-HHmmss'))
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($work, $zip)
    Write-RmLog ('Diagnostics exported to {0} (anonymized: {1}).' -f $zip, (-not $NoAnonymize))
    Write-Output $zip
}
catch {
    Write-RmLog ('Export failed: {0}' -f $_.Exception.Message) 'Error'
    Write-Error $_.Exception.Message -ErrorAction Continue
    $exitCode = 1
}
finally {
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
}
exit $exitCode
