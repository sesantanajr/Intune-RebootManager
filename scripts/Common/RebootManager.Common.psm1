#Requires -Version 5.1

<#
.SYNOPSIS
    Shared functions of the Jornada 365 Reboot Manager scripts: locations, log, status and anonymization.
.NOTES
    Windows PowerShell 5.1. ASCII only. No external modules. Detection, remediation and compliance scripts are standalone files and do
    not use this module.
#>

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$script:RmLogFile = $null
$script:RmComponent = 'RebootManager'
$script:RmEcho = $true
$script:RmPending = ''

# SYSTEM, Administrators, TrustedInstaller
$script:RmTrustedOwners = @('S-1-5-18', 'S-1-5-32-544', 'S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464')

function Get-RmPaths {
    [CmdletBinding()]
    param()
    $programFiles = $env:ProgramW6432
    if ([string]::IsNullOrEmpty($programFiles)) { $programFiles = $env:ProgramFiles }
    $data = Join-Path $env:ProgramData 'Jornada365\RebootManager'
    $install = Join-Path $programFiles 'Jornada365\RebootManager'
    return [pscustomobject]@{
        InstallDir      = $install
        SetupLock       = $install + '.setup'
        SetupUndo       = $install + '.undo'
        ScriptsDir      = Join-Path $install 'Scripts'
        ServiceExe      = Join-Path $install 'RebootManager.Service.exe'
        AgentExe        = Join-Path $install 'RebootManager.UI.exe'
        DiagnosticsExe  = Join-Path $install 'RebootManager.Diagnostics.exe'
        DataDir         = $data
        AssetsDir       = Join-Path $data 'Assets'
        StateDir        = Join-Path $data 'State'
        CacheDir        = Join-Path $data 'Cache'
        LogsDir         = Join-Path $data 'Logs'
        DiagnosticsDir  = Join-Path $data 'Diagnostics'
        ImeLogsDir      = Join-Path $env:ProgramData 'Microsoft\IntuneManagementExtension\Logs'
        ServiceName     = 'J365RebootManager'
        ServiceDisplay  = 'Jornada 365 Reboot Manager'
        EventSource     = 'Jornada365-RebootManager'
        ProductKey      = 'HKLM:\SOFTWARE\Jornada365\RebootManager'
        StatusKey       = 'HKLM:\SOFTWARE\Jornada365\RebootManager\Status'
        PolicyKey       = 'HKLM:\SOFTWARE\Policies\Jornada365\RebootManager'
        UninstallKey    = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Jornada365.RebootManager'
    }
}

function Initialize-RmLog {
    <# Log in CMTrace format: in the folder of the Intune Management Extension when it exists (Intune collects it from there), otherwise in
       the Logs folder of the product. With -Echo every line is also written to the console. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Name, [switch]$Echo)
    $script:RmEcho = [bool]$Echo
    $paths = Get-RmPaths
    $dir = $paths.LogsDir
    if (Test-Path -LiteralPath $paths.ImeLogsDir) { $dir = $paths.ImeLogsDir }
    elseif (-not (Test-RmTrustedFolder -Path $paths.DataDir)) { return } # not installed, or a folder made by a user: no log file
    $script:RmLogFile = Join-Path $dir ('J365-RebootManager-{0}.log' -f $Name)
    $script:RmComponent = $Name
    if ((Test-Path -LiteralPath $script:RmLogFile) -and ((Get-Item -LiteralPath $script:RmLogFile).Length -gt 2MB)) {
        try {
            Move-Item -LiteralPath $script:RmLogFile -Destination ($script:RmLogFile -replace '\.log$', ('-{0}.lo_' -f (Get-Date -Format 'yyyyMMddHHmmss')))
            Get-ChildItem -LiteralPath $dir -Filter ('J365-RebootManager-{0}-*.lo_' -f $Name) | Sort-Object LastWriteTime -Descending | Select-Object -Skip 3 | Remove-Item -Force
        }
        catch { $null = $_ } # open in another program: the log goes on growing until the next time
    }
}

function Write-RmLog {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][AllowEmptyString()][string]$Message,
        [ValidateSet('Info', 'Warning', 'Error')][string]$Level = 'Info'
    )
    $type = 1
    if ($Level -eq 'Warning') { $type = 2 }
    if ($Level -eq 'Error') { $type = 3 }
    $now = Get-Date
    $bias = -[int][TimeZoneInfo]::Local.GetUtcOffset($now).TotalMinutes
    $sign = '+'
    if ($bias -lt 0) { $sign = '-' }
    $clean = ($Message -replace '[\x00-\x08\x0B\x0C\x0E-\x1F]', ' ') -replace '\]LOG\]', '] LOG]'
    $line = '<![LOG[{0}]LOG]!><time="{1}{2}{3:000}" date="{4}" component="{5}" context="" type="{6}" thread="{7}" file="">' -f `
        $clean, $now.ToString('HH:mm:ss.fff', [Globalization.CultureInfo]::InvariantCulture), $sign, [Math]::Abs($bias),
        $now.ToString('MM-dd-yyyy', [Globalization.CultureInfo]::InvariantCulture), $script:RmComponent, $type, $PID
    # Logging must never break the caller. Lines from before Initialize-RmLog, or while another program holds the file, are written with a later one.
    $script:RmPending += $line + "`r`n"
    if ($script:RmLogFile) {
        try {
            [IO.File]::AppendAllText($script:RmLogFile, $script:RmPending, (New-Object Text.UTF8Encoding $false))
            $script:RmPending = ''
        }
        catch { if ($script:RmPending.Length -gt 100KB) { $script:RmPending = '' } }
    }
    if ($script:RmEcho) { Write-Host $Message } else { Write-Verbose ('[{0}] {1}' -f $Level, $Message) }
}

function Test-RmTrustedFolder {
    <# True when the folder is a real folder (not a link) that belongs to SYSTEM or the administrators. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Path)
    try {
        $item = Get-Item -LiteralPath $Path -Force -ErrorAction Stop
        if (-not $item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { return $false }
        return $script:RmTrustedOwners -contains $item.GetAccessControl('Owner').GetOwner([Security.Principal.SecurityIdentifier]).Value
    }
    catch { return $false } # not even its owner can be read: somebody closed it to SYSTEM
}

function Test-RmAdministrator {
    [CmdletBinding()]
    param()
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    return ($identity.IsSystem -or $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator))
}

function Test-RmOtherPowerShellNeeded([bool]$WindowsPowerShell) {
    if (-not [Environment]::Is64BitProcess) { return [Environment]::Is64BitOperatingSystem }
    return $WindowsPowerShell -and $PSVersionTable.PSEdition -eq 'Core'
}

function Get-RmRelaunchCommand {
    <#
    Program and arguments that run a script again in the 64-bit Windows PowerShell; nothing when the current one will do. A 32-bit
    PowerShell, which Intune starts by default (on ARM64 too), sees other registry keys and folders. With -WindowsPowerShell the script
    does not run in PowerShell 7 either. Where App Control or AppLocker restricts PowerShell, it stops the script. Use:
        $exe, $arguments = Get-RmRelaunchCommand -ScriptPath $PSCommandPath -Parameters $PSBoundParameters
        if ($exe) { & $exe @arguments; exit $LASTEXITCODE }
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$ScriptPath, [Collections.IDictionary]$Parameters = @{}, [switch]$WindowsPowerShell)
    if ($ExecutionContext.SessionState.LanguageMode -ne 'FullLanguage') {
        throw 'App Control or AppLocker restricts PowerShell on this computer, and this script needs all of it. Allow the scripts of the product, for example by signing the package.'
    }
    if (-not (Test-RmOtherPowerShellNeeded $WindowsPowerShell)) { return }
    $folder = 'System32'
    if (-not [Environment]::Is64BitProcess) { $folder = 'SysNative' }
    Join-Path $env:SystemRoot ($folder + '\WindowsPowerShell\v1.0\powershell.exe')
    '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $ScriptPath
    foreach ($name in $Parameters.Keys) {
        $value = $Parameters[$name]
        if ($value -is [switch] -or $value -is [bool]) { if ($value) { '-' + $name } }
        # Between quotes, a backslash at the end would escape the quote.
        elseif ("$value" -match '\s') { ('-' + $name), ("$value" -replace '\\+$') }
        else { ('-' + $name), "$value" }
    }
}

function Invoke-RmDiagnostics {
    <# Runs the diagnostics tool and returns its exit code (-1 when it does not end in time) and everything it wrote. In Windows PowerShell
       "tool.exe 2>&1" turns error output into exceptions; this does not. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string[]]$Arguments, [string]$Path, [int]$TimeoutSeconds = 30)
    if (-not $Path) { $Path = (Get-RmPaths).DiagnosticsExe }
    $start = New-Object Diagnostics.ProcessStartInfo $Path
    $start.Arguments = $Arguments -join ' '
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $process = [Diagnostics.Process]::Start($start)
    try {
        $out = $process.StandardOutput.ReadToEndAsync()
        $problems = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
            $process.Kill()
            return [pscustomobject]@{ ExitCode = -1; Output = ('No answer within {0} seconds.' -f $TimeoutSeconds) }
        }
        return [pscustomobject]@{ ExitCode = $process.ExitCode; Output = ($out.Result + $problems.Result).Trim() }
    }
    finally { $process.Dispose() }
}

function Get-RmFileHash256 {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Path)
    # Not Get-FileHash: with -WhatIf it only says what it would do.
    $stream = [IO.File]::OpenRead($Path)
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '').ToLowerInvariant() }
    finally { $stream.Dispose(); $sha.Dispose() }
}

function Get-RmStatus {
    <# Installation, service and cycle of this computer. The cycle comes from the service or, when it does not answer, from the registry,
       where it publishes its status (HKLM\SOFTWARE\Jornada365\RebootManager\Status); Source says which one. #>
    [CmdletBinding()]
    param()
    $paths = Get-RmPaths
    $result = [ordered]@{
        Installed = Test-Path -LiteralPath $paths.ServiceExe; InstalledVersion = $null; ServiceStatus = 'Missing'; ServiceStartType = $null; Source = $null
        State = $null; Mode = $null; Stage = $null; Compliance = $null; CycleUptimeHours = $null
        OsUptimeHours = [Math]::Round(((Get-Date) - (Get-CimInstance -ClassName Win32_OperatingSystem).LastBootUpTime).TotalHours, 2)
        LastValidBootUtc = $null; DeadlineUtc = $null; SnoozesUsed = $null; SnoozesRemaining = $null; PendingUpdateRestart = $null
        PolicyValid = $null; LastEvaluationUtc = $null; Version = $null
    }
    $svc = Get-Service -Name $paths.ServiceName -ErrorAction SilentlyContinue
    if ($svc) {
        $result.ServiceStatus = $svc.Status.ToString()
        $result.ServiceStartType = $svc.StartType.ToString()
    }
    if (Test-Path -LiteralPath $paths.ProductKey) {
        $product = Get-ItemProperty -LiteralPath $paths.ProductKey
        if ($product.PSObject.Properties.Name -contains 'Version') { $result.InstalledVersion = $product.Version }
    }

    $cycle = $null
    if (Test-Path -LiteralPath $paths.DiagnosticsExe) {
        $answer = Invoke-RmDiagnostics -Arguments 'status', '--json'
        if ($answer.ExitCode -eq 0) { $cycle = $answer.Output | ConvertFrom-Json; $result.Source = 'service' }
    }
    if (-not $cycle -and (Test-Path -LiteralPath $paths.StatusKey)) { $cycle = Get-ItemProperty -LiteralPath $paths.StatusKey; $result.Source = 'registry' }
    if ($cycle) {
        $names = $cycle.PSObject.Properties.Name
        foreach ($name in 'State', 'Mode', 'Stage', 'Compliance', 'LastValidBootUtc', 'DeadlineUtc', 'SnoozesUsed', 'SnoozesRemaining', 'LastEvaluationUtc', 'Version') {
            if ($names -contains $name) { $result[$name] = $cycle.$name }
        }
        foreach ($name in 'PendingUpdateRestart', 'PolicyValid') { if ($names -contains $name) { $result[$name] = [bool]$cycle.$name } }
        if ($names -contains 'LastBootUtc') { $result.LastValidBootUtc = $cycle.LastBootUtc }
        if ($names -contains 'ServiceVersion') { $result.Version = $cycle.ServiceVersion }
        if ($names -contains 'UptimeMs') { $result.CycleUptimeHours = [Math]::Round($cycle.UptimeMs / 3600000, 2) }
        elseif ($names -contains 'UptimeHours') { $result.CycleUptimeHours = [double]::Parse([string]$cycle.UptimeHours, [Globalization.CultureInfo]::InvariantCulture) }
    }
    return [pscustomobject]$result
}

function ConvertTo-RmAnonymizedText {
    <# Replaces the computer name, domain, user names, e-mail addresses, IPv4 addresses and SIDs with neutral tokens. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][AllowEmptyString()][string]$Text, [string[]]$UserNames = @())
    $result = $Text
    $result = [regex]::Replace($result, '[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}', '<email>')
    $result = [regex]::Replace($result, '\b(?:\d{1,3}\.){3}\d{1,3}\b', '<ipv4>')
    $result = [regex]::Replace($result, 'S-1-(?:5-21|12-1)-\d+-\d+-\d+-\d+', '<user-sid>')
    $tokens = @{}
    foreach ($n in $UserNames) { if ($n) { $tokens[$n] = '<user>' } }
    foreach ($n in @($env:USERDOMAIN, $env:USERDNSDOMAIN)) { if ($n) { $tokens[$n] = '<domain>' } }
    $tokens[$env:COMPUTERNAME] = '<computer>'
    # Longest first: a name can be part of another one.
    foreach ($n in @($tokens.Keys | Where-Object { $_.Length -ge 3 } | Sort-Object Length -Descending)) {
        $result = [regex]::Replace($result, [regex]::Escape($n), $tokens[$n], [Text.RegularExpressions.RegexOptions]::IgnoreCase)
    }
    return $result
}

function Get-RmUserNames {
    <# Names under which the users of this computer can appear in a log: their profile folders and their accounts. #>
    [CmdletBinding()]
    param()
    foreach ($entry in @(Get-ChildItem -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList')) {
        if ($entry.PSChildName -notmatch '^S-1-(5-21|12-1)-[\d-]+$') { continue }
        $folder = [string]$entry.GetValue('ProfileImagePath')
        if ($folder) { Split-Path $folder -Leaf }
        try { (New-Object Security.Principal.SecurityIdentifier $entry.PSChildName).Translate([Security.Principal.NTAccount]).Value.Split('\')[-1] }
        catch { $null = $_ } # deleted account
    }
}

Export-ModuleMember -Function Get-RmPaths, Initialize-RmLog, Write-RmLog, Test-RmTrustedFolder, Test-RmAdministrator, Get-RmRelaunchCommand, Invoke-RmDiagnostics,
    Get-RmFileHash256, Get-RmStatus, ConvertTo-RmAnonymizedText, Get-RmUserNames
