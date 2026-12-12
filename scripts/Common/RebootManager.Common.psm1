#Requires -Version 5.1
<#
.SYNOPSIS
    Shared functions for the Jornada 365 Reboot Manager scripts (install, uninstall, repair, status, diagnostics).
.NOTES
    Windows PowerShell 5.1. ASCII only. No external modules. Remediation and compliance scripts are standalone and do not use this module.
#>

Set-StrictMode -Version Latest

$script:RmLogFile = $null
$script:RmComponent = 'RebootManager'

function Get-RmPaths {
    [CmdletBinding()]
    param()
    $programFiles = $env:ProgramW6432
    if ([string]::IsNullOrEmpty($programFiles)) { $programFiles = $env:ProgramFiles }
    $data = Join-Path $env:ProgramData 'Jornada365\RebootManager'
    $install = Join-Path $programFiles 'Jornada365\RebootManager'
    return [pscustomobject]@{
        InstallDir      = $install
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
    }
}

function Initialize-RmLog {
    <# Log in CMTrace format: IME logs folder when present, otherwise the product Logs folder. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Name)
    $paths = Get-RmPaths
    $dir = $paths.LogsDir
    if (Test-Path -LiteralPath $paths.ImeLogsDir) { $dir = $paths.ImeLogsDir }
    if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    $script:RmLogFile = Join-Path $dir ('J365-RebootManager-{0}.log' -f $Name)
    $script:RmComponent = $Name
    if ((Test-Path -LiteralPath $script:RmLogFile) -and ((Get-Item -LiteralPath $script:RmLogFile).Length -gt 2MB)) {
        $archive = $script:RmLogFile -replace '\.log$', ('-{0}.lo_' -f (Get-Date -Format 'yyyyMMddHHmmss'))
        Move-Item -LiteralPath $script:RmLogFile -Destination $archive -Force
        Get-ChildItem -LiteralPath $dir -Filter ('J365-RebootManager-{0}-*.lo_' -f $Name) |
            Sort-Object LastWriteTime -Descending | Select-Object -Skip 3 | Remove-Item -Force -ErrorAction SilentlyContinue
    }
    return $script:RmLogFile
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
    if ($script:RmLogFile) {
        # Logging must never break the caller (file locked by CMTrace or rotation in progress): the line is dropped.
        try { [IO.File]::AppendAllText($script:RmLogFile, $line + "`r`n", [Text.UTF8Encoding]::new($false)) } catch { $null = $_ }
    }
    Write-Verbose ('[{0}] {1}' -f $Level, $Message)
}

function Test-RmAdministrator {
    [CmdletBinding()]
    param()
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    return ($identity.IsSystem -or $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator))
}

function Invoke-RmSysNativeRelaunch {
    <# Returns $true when the caller must exit because the script was relaunched in 64-bit PowerShell. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$ScriptPath, [hashtable]$Parameters = @{})
    if ($env:PROCESSOR_ARCHITEW6432 -eq 'AMD64' -and -not [Environment]::Is64BitProcess) {
        $ps64 = Join-Path $env:WINDIR 'SysNative\WindowsPowerShell\v1.0\powershell.exe'
        $argList = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $ScriptPath)
        foreach ($key in $Parameters.Keys) {
            $value = $Parameters[$key]
            if ($value -is [switch] -or $value -is [bool]) {
                if ($value) { $argList += ('-{0}' -f $key) }
            }
            else {
                $argList += ('-{0}' -f $key)
                $argList += [string]$value
            }
        }
        & $ps64 @argList
        $global:LASTEXITCODE = $LASTEXITCODE
        return $true
    }
    return $false
}

function Invoke-RmIcacls {
    <# Runs icacls.exe with /C /Q and throws on a non-zero exit code. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string[]]$Arguments)
    $out = & icacls.exe @Arguments /C /Q 2>&1
    if ($LASTEXITCODE -ne 0) { throw ('icacls {0} failed ({1}): {2}' -f ($Arguments -join ' '), $LASTEXITCODE, ($out -join ' ')) }
}

function Set-RmDataAcl {
    <#
    ProgramData\Jornada365\RebootManager: inheritance removed; SYSTEM and Administrators full control.
    Users get read access to Assets and Cache only (the agent reads the validated branding images).
    State, Logs and Diagnostics are not readable by standard users.
    #>
    [CmdletBinding(SupportsShouldProcess)]
    param()
    $paths = Get-RmPaths
    foreach ($dir in @($paths.DataDir, $paths.AssetsDir, $paths.StateDir, $paths.CacheDir, $paths.LogsDir, $paths.DiagnosticsDir)) {
        if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    }
    if (-not $PSCmdlet.ShouldProcess($paths.DataDir, 'Set ACL')) { return }
    $system = '*S-1-5-18'
    $admins = '*S-1-5-32-544'
    $users = '*S-1-5-32-545'
    $subDirs = @($paths.AssetsDir, $paths.StateDir, $paths.CacheDir, $paths.LogsDir, $paths.DiagnosticsDir)
    # 1. Root only (no /T): /inheritance:r and (OI)(CI) are folder settings; applied to files with /T they leave an empty DACL.
    Invoke-RmIcacls @($paths.DataDir, '/inheritance:r', '/grant:r', ('{0}:(OI)(CI)F' -f $system), ('{0}:(OI)(CI)F' -f $admins))
    # 2. Subfolders and everything below them go back to inherited ACEs only.
    foreach ($dir in $subDirs) { Invoke-RmIcacls @($dir, '/reset', '/T') }
    # 3. Users: read on the root folder itself (this folder only) and inheritable read on Assets and Cache.
    Invoke-RmIcacls @($paths.DataDir, '/grant', ('{0}:(RX)' -f $users))
    foreach ($dir in @($paths.AssetsDir, $paths.CacheDir)) {
        Invoke-RmIcacls @($dir, '/grant', ('{0}:(OI)(CI)RX' -f $users))
        if (@(Get-ChildItem -LiteralPath $dir -Force -ErrorAction SilentlyContinue).Count -gt 0) {
            Invoke-RmIcacls @((Join-Path $dir '*'), '/reset', '/T')
        }
    }
    Write-RmLog ('ACL applied to {0} (SYSTEM/Administrators full; Users read on Assets and Cache).' -f $paths.DataDir)
}

function Get-RmFileHash256 {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Path)
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Test-RmPackageManifest {
    <# Verifies every file listed in manifest.json (relative path + SHA-256). Throws on any mismatch. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$PackageRoot)
    $manifestPath = Join-Path $PackageRoot 'manifest.json'
    if (-not (Test-Path -LiteralPath $manifestPath)) { throw 'manifest.json not found in the package.' }
    $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $count = 0
    foreach ($entry in $manifest.files) {
        if ($entry.path -match '\.\.|^[\\/]|:') { throw ('Invalid path in manifest: {0}' -f $entry.path) }
        $file = Join-Path $PackageRoot $entry.path
        if (-not (Test-Path -LiteralPath $file)) { throw ('Missing package file: {0}' -f $entry.path) }
        $hash = Get-RmFileHash256 -Path $file
        if ($hash -ne $entry.sha256) { throw ('Checksum mismatch: {0}' -f $entry.path) }
        $count++
    }
    Write-RmLog ('Package manifest verified: version {0}, {1} files.' -f $manifest.version, $count)
    return $manifest
}

function Wait-RmServiceStatus {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Name, [Parameter(Mandatory)][string]$Status, [int]$TimeoutSeconds = 60)
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        $svc = Get-Service -Name $Name -ErrorAction SilentlyContinue
        if ($null -eq $svc) { return ($Status -eq 'Missing') }
        if ($svc.Status.ToString() -eq $Status) { return $true }
        Start-Sleep -Milliseconds 500
    }
    return $false
}

function Stop-RmAgents {
    [CmdletBinding(SupportsShouldProcess)]
    param()
    $paths = Get-RmPaths
    $agents = Get-Process -Name 'RebootManager.UI' -ErrorAction SilentlyContinue
    foreach ($p in @($agents)) {
        if ($null -eq $p) { continue }
        $exe = $null
        # The path of a process in another session can be unreadable; the process name check above still applies.
        try { $exe = $p.Path } catch { $null = $_ }
        if ($exe -and -not $exe.StartsWith($paths.InstallDir, [StringComparison]::OrdinalIgnoreCase)) { continue }
        if ($PSCmdlet.ShouldProcess(('RebootManager.UI pid {0}' -f $p.Id), 'Stop')) {
            Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
        }
    }
}

function Register-RmService {
    <# Creates or updates the service: LocalSystem, automatic (delayed) start, restart on failure. Idempotent. #>
    [CmdletBinding(SupportsShouldProcess)]
    param()
    $paths = Get-RmPaths
    $binPath = '"{0}"' -f $paths.ServiceExe
    $svc = Get-Service -Name $paths.ServiceName -ErrorAction SilentlyContinue
    if (-not $PSCmdlet.ShouldProcess($paths.ServiceName, 'Register service')) { return }
    if ($null -eq $svc) {
        New-Service -Name $paths.ServiceName -BinaryPathName $binPath -DisplayName $paths.ServiceDisplay -StartupType Automatic `
            -Description 'Monitors uptime and manages restart reminders and enforcement according to the Reboot Manager policy.' | Out-Null
        Write-RmLog ('Service {0} created.' -f $paths.ServiceName)
    }
    else {
        & sc.exe config $paths.ServiceName binPath= $binPath start= delayed-auto obj= LocalSystem DisplayName= $paths.ServiceDisplay | Out-Null
        if ($LASTEXITCODE -ne 0) { throw ('sc.exe config failed with {0}.' -f $LASTEXITCODE) }
        Write-RmLog ('Service {0} updated.' -f $paths.ServiceName)
    }
    & sc.exe config $paths.ServiceName start= delayed-auto | Out-Null
    & sc.exe failure $paths.ServiceName reset= 86400 actions= restart/60000/restart/60000/restart/300000 | Out-Null
    & sc.exe failureflag $paths.ServiceName 1 | Out-Null
    & sc.exe sidtype $paths.ServiceName unrestricted | Out-Null
}

function Register-RmEventSource {
    [CmdletBinding(SupportsShouldProcess)]
    param()
    $paths = Get-RmPaths
    if ([Diagnostics.EventLog]::SourceExists($paths.EventSource)) { return }
    if ($PSCmdlet.ShouldProcess($paths.EventSource, 'Register event source')) {
        New-EventLog -LogName Application -Source $paths.EventSource
        Write-RmLog ('Event source {0} registered in the Application log.' -f $paths.EventSource)
    }
}

function Get-RmStatus {
    <# Status published by the service (HKLM\SOFTWARE\Jornada365\RebootManager\Status) plus service and install facts. #>
    [CmdletBinding()]
    param()
    $paths = Get-RmPaths
    $svc = Get-Service -Name $paths.ServiceName -ErrorAction SilentlyContinue
    $status = $null
    if (Test-Path -LiteralPath $paths.StatusKey) { $status = Get-ItemProperty -LiteralPath $paths.StatusKey }
    $product = $null
    if (Test-Path -LiteralPath $paths.ProductKey) { $product = Get-ItemProperty -LiteralPath $paths.ProductKey }
    $os = Get-CimInstance -ClassName Win32_OperatingSystem
    $result = [ordered]@{
        Installed          = (Test-Path -LiteralPath $paths.ServiceExe)
        InstalledVersion   = $null
        ServiceStatus      = 'Missing'
        ServiceStartType   = $null
        State              = $null
        Mode               = $null
        Stage              = $null
        Compliance         = $null
        CycleUptimeHours   = $null
        OsUptimeHours      = [Math]::Round(((Get-Date) - $os.LastBootUpTime).TotalHours, 2)
        LastValidBootUtc   = $null
        DeadlineUtc        = $null
        SnoozesUsed        = $null
        SnoozesRemaining   = $null
        PendingUpdateRestart = $null
        PolicyValid        = $null
        LastEvaluationUtc  = $null
        Version            = $null
    }
    if ($product -and ($product.PSObject.Properties.Name -contains 'Version')) { $result.InstalledVersion = $product.Version }
    if ($svc) {
        $result.ServiceStatus = $svc.Status.ToString()
        $result.ServiceStartType = $svc.StartType.ToString()
    }
    if ($status) {
        foreach ($name in @('State', 'Mode', 'Stage', 'Compliance', 'LastValidBootUtc', 'DeadlineUtc', 'SnoozesUsed', 'SnoozesRemaining', 'LastEvaluationUtc', 'Version')) {
            if ($status.PSObject.Properties.Name -contains $name) { $result[$name] = $status.$name }
        }
        if ($status.PSObject.Properties.Name -contains 'UptimeHours') {
            $result.CycleUptimeHours = [double]::Parse([string]$status.UptimeHours, [Globalization.CultureInfo]::InvariantCulture)
        }
        if ($status.PSObject.Properties.Name -contains 'PendingUpdateRestart') { $result.PendingUpdateRestart = ([int]$status.PendingUpdateRestart -eq 1) }
        if ($status.PSObject.Properties.Name -contains 'PolicyValid') { $result.PolicyValid = ([int]$status.PolicyValid -eq 1) }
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
    $result = [regex]::Replace($result, 'S-1-5-21-\d+-\d+-\d+-\d+', '<user-sid>')
    $names = @($env:COMPUTERNAME, $env:USERDOMAIN) + $UserNames
    foreach ($n in ($names | Where-Object { $_ -and $_.Length -ge 3 } | Sort-Object Length -Descending -Unique)) {
        $token = '<name>'
        if ($n -eq $env:COMPUTERNAME) { $token = '<computer>' }
        elseif ($n -eq $env:USERDOMAIN) { $token = '<domain>' }
        else { $token = '<user>' }
        $result = [regex]::Replace($result, [regex]::Escape($n), $token, [Text.RegularExpressions.RegexOptions]::IgnoreCase)
    }
    return $result
}

Export-ModuleMember -Function Get-RmPaths, Initialize-RmLog, Write-RmLog, Test-RmAdministrator, Invoke-RmSysNativeRelaunch, Set-RmDataAcl,
    Get-RmFileHash256, Test-RmPackageManifest, Wait-RmServiceStatus, Stop-RmAgents, Register-RmService, Register-RmEventSource,
    Get-RmStatus, ConvertTo-RmAnonymizedText
