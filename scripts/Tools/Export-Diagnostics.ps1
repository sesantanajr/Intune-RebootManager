#Requires -Version 5.1

<#
.SYNOPSIS
    Collects what support needs to analyze Reboot Manager in one ZIP file, anonymized by default.
.DESCRIPTION
    Collects the logs of the product (from the folder of the Intune Management Extension and from its own), status, policy, installation
    and service, the events of the product of the last 14 days, the events of the last 30 days that tell how Windows started and stopped
    (12, 27, 41, 109, 1074, 6005, 6006, 6008), and the cycle. The names of the computer, of its domain and of its users, e-mail addresses,
    IPv4 addresses and user SIDs are replaced by tokens unless -NoAnonymize is used. Read the files before you send them: a custom text of
    your policy, for example, is not recognized as a name. No documents, meetings or window titles are collected.
.PARAMETER NoAnonymize
    Keeps names and addresses. Use it only when the support process requires them.
.PARAMETER OutputDirectory
    Folder of the ZIP file. Default: C:\ProgramData\Jornada365\RebootManager\Diagnostics.
.EXAMPLE
    .\Export-Diagnostics.ps1
.NOTES
    Windows PowerShell 5.1, administrator or SYSTEM. Returns the path of the ZIP file. Exit codes: 0 success, 1 failure.
#>
[CmdletBinding()]
param([switch]$NoAnonymize, [string]$OutputDirectory)

$ErrorActionPreference = 'Stop'
$modules = $PSScriptRoot
if (-not (Test-Path -LiteralPath (Join-Path $modules 'RebootManager.Common.psm1'))) { $modules = Join-Path $PSScriptRoot '..\Common' }
Import-Module (Join-Path $modules 'RebootManager.Common.psm1') -Force
$exe, $arguments = Get-RmRelaunchCommand -ScriptPath $PSCommandPath -Parameters $PSBoundParameters -WindowsPowerShell
if ($exe) { & $exe @arguments; exit $LASTEXITCODE }
Import-Module (Join-Path $modules 'RebootManager.Setup.psm1') -Force
Set-StrictMode -Version Latest

$paths = Get-RmPaths
$exitCode = 0
$work = Join-Path $env:TEMP ('J365RM-{0}' -f [guid]::NewGuid().ToString('N'))

function Save-Text([string]$Name, [string]$Text) {
    if (-not $NoAnonymize) { $Text = ConvertTo-RmAnonymizedText -Text $Text -UserNames $userNames }
    [IO.File]::WriteAllText((Join-Path $work $Name), $Text, (New-Object Text.UTF8Encoding $false))
}

# One part that cannot be read must not cost the others.
function Save-Part([string]$Name, [scriptblock]$Content) {
    try { Save-Text $Name (& $Content | Out-String -Width 4096) }
    catch { Save-Text $Name ('Could not be collected: {0}' -f $_.Exception.Message) }
}

function Get-KeyText([string]$Key) {
    if (-not (Test-Path -LiteralPath $Key)) { return '{0}: not present' -f $Key }
    $Key
    $item = Get-Item -LiteralPath $Key
    foreach ($name in ($item.GetValueNames() | Sort-Object)) { '  {0} ({1}) = {2}' -f $name, $item.GetValueKind($name), ($item.GetValue($name) -join ' ') }
}

try {
    if (-not (Test-RmAdministrator)) { throw 'Administrator or SYSTEM rights are required.' }
    [void][IO.Directory]::CreateDirectory($work)
    $userNames = @(Get-RmUserNames)

    foreach ($folder in @($paths.ImeLogsDir, $paths.LogsDir) | Where-Object { Test-Path -LiteralPath $_ }) {
        foreach ($file in @(Get-ChildItem -LiteralPath $folder -File -Filter 'J365-RebootManager-*' | Where-Object { $_.Length -le 20MB })) {
            Save-Part ('log-{0}' -f $file.Name) { [IO.File]::ReadAllText($file.FullName) }.GetNewClosure()
        }
    }
    foreach ($name in 'state.json', 'state.json.bak') {
        $file = Join-Path $paths.StateDir $name
        if (Test-Path -LiteralPath $file) { Save-Part $name { [IO.File]::ReadAllText($file) }.GetNewClosure() }
    }
    $file = Join-Path $paths.DiagnosticsDir 'last-decision.json'
    if (Test-Path -LiteralPath $file) { Save-Part 'last-decision.json' { [IO.File]::ReadAllText($file) } }

    Save-Part 'status.json' { Get-RmStatus | ConvertTo-Json }
    if (Test-Path -LiteralPath $paths.DiagnosticsExe) {
        foreach ($command in 'status', 'validate-policy', 'effective-policy') {
            Save-Part ('diagnostics-{0}.txt' -f $command) { $r = Invoke-RmDiagnostics -Arguments $command; $r.Output; 'Exit code {0}' -f $r.ExitCode }.GetNewClosure()
        }
    }
    Save-Part 'policy.txt' { Get-KeyText $paths.PolicyKey }
    Save-Part 'installation.txt' {
        foreach ($key in $paths.ProductKey, $paths.StatusKey, $paths.UninstallKey, "HKLM:\SYSTEM\CurrentControlSet\Services\$($paths.ServiceName)") { Get-KeyText $key; '' }
        & sc.exe queryex $paths.ServiceName
        & sc.exe qfailure $paths.ServiceName
        if (Test-Path -LiteralPath $paths.InstallDir) {
            'Damaged or missing files: {0}' -f ((@(Test-RmInstalledFiles -InstallDir $paths.InstallDir) -join ', ') -replace '^$', 'none')
            Get-ChildItem -LiteralPath $paths.InstallDir -Recurse -File | ForEach-Object { '{0,10} {1:yyyy-MM-dd HH:mm} {2,-12} {3}' -f $_.Length, $_.LastWriteTime, $_.VersionInfo.FileVersion, $_.FullName }
        }
        foreach ($folder in (Split-Path $paths.DataDir -Parent), $paths.DataDir, $paths.AssetsDir, $paths.CacheDir, $paths.StateDir, $paths.LogsDir, $paths.DiagnosticsDir) {
            if (Test-Path -LiteralPath $folder) { '{0} {1}' -f $folder, (Get-Acl -LiteralPath $folder).Sddl }
        }
    }
    Save-Part 'system.txt' {
        $os = Get-CimInstance -ClassName Win32_OperatingSystem
        $facts = Get-RmSystemFacts
        'Windows: {0} {1}, {2}' -f $os.Caption, $os.Version, $facts.Architecture
        '.NET Framework release: {0}' -f $facts.NetRelease
        'Started: {0:o}' -f $os.LastBootUpTime
        'Collected: {0:o}' -f (Get-Date)
        'Anonymized: {0}' -f (-not $NoAnonymize)
    }
    Save-Part 'events-product.txt' {
        # XPath, because a hashtable with a provider that is not registered is an error.
        Get-WinEvent -LogName Application -FilterXPath ("*[System[Provider[@Name='{0}'] and TimeCreated[timediff(@SystemTime) <= 1209600000]]]" -f $paths.EventSource) -ErrorAction SilentlyContinue |
            Format-List TimeCreated, Id, LevelDisplayName, Message
    }
    Save-Part 'events-boot.txt' {
        Get-WinEvent -FilterHashtable @{ LogName = 'System'; Id = 12, 27, 41, 109, 1074, 6005, 6006, 6008; StartTime = (Get-Date).AddDays(-30) } -ErrorAction SilentlyContinue |
            Where-Object { $_.ProviderName -in 'Microsoft-Windows-Kernel-General', 'Microsoft-Windows-Kernel-Boot', 'Microsoft-Windows-Kernel-Power', 'User32', 'EventLog' } |
            Format-List TimeCreated, Id, ProviderName, Message
    }

    if (-not $OutputDirectory) {
        $OutputDirectory = $env:TEMP
        if (Test-RmTrustedFolder -Path $paths.DataDir) { $OutputDirectory = $paths.DiagnosticsDir }
    }
    [void][IO.Directory]::CreateDirectory($OutputDirectory)
    $zip = Join-Path (Resolve-Path -LiteralPath $OutputDirectory).ProviderPath ('J365-RebootManager-Diagnostics-{0}.zip' -f (Get-Date -Format 'yyyyMMdd-HHmmss'))
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($work, $zip)
    Write-Output $zip
}
catch {
    Write-Error ('Export failed: {0}' -f $_.Exception.Message) -ErrorAction Continue
    $exitCode = 1
}
finally { if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue } }
exit $exitCode
