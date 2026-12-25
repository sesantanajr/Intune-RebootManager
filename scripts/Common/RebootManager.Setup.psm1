#Requires -Version 5.1
<#
.SYNOPSIS
    Building blocks of Install.ps1, Repair.ps1 and Uninstall.ps1.
.DESCRIPTION
    Verifies and copies the package, replaces the files of an installation without losing the old ones, protects the data folder,
    registers the service and the application, and waits until the service answers. Nothing here restarts the computer.
.NOTES
    Windows PowerShell 5.1. ASCII only. No external modules. An error that has a meaning for Intune carries its exit code in
    Exception.Data['ExitCode'].
#>

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'RebootManager.Common.psm1')

# Exit codes that Intune or Windows Installer already know.
$script:RmExitCode = @{ PackageDamaged = 1603; TryAgain = 1618; NotSupported = 1633; NewerInstalled = 1638 }

# Permissions of the data folder. The service uses the same ones when it creates a missing folder (DataFolders.cs; a test compares them).
$script:RmVendorSddl = 'D:PAI(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;0x1200a9;;;BU)'
$script:RmDataSddl = 'D:PAI(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;;0x1200a9;;;BU)'
$script:RmReadableSddl = 'D:AI(A;OICI;0x1200a9;;;BU)'
$script:RmPrivateSddl = 'D:AI'

function New-RmError {
    <# An error with the exit code that the setup has to return. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Message, [Parameter(Mandatory)][ValidateSet('PackageDamaged', 'TryAgain', 'NotSupported', 'NewerInstalled')][string]$Reason)
    $exception = New-Object InvalidOperationException $Message
    $exception.Data['ExitCode'] = $script:RmExitCode[$Reason]
    return $exception
}

function Get-RmExitCode {
    <# Exit code for an error record: the one it carries, otherwise 1. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][Management.Automation.ErrorRecord]$ErrorRecord)
    $code = $ErrorRecord.Exception.Data['ExitCode']
    if ($null -eq $code) { return 1 }
    return [int]$code
}

# ---------------------------------------------------------------- requirements

function Get-RmSystemFacts {
    [CmdletBinding()]
    param()
    $windows = Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
    $net = Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full' -ErrorAction SilentlyContinue
    $release = 0
    if ($net -and ($net.PSObject.Properties.Name -contains 'Release')) { $release = [int]$net.Release }
    return [pscustomobject]@{
        Build        = [int]$windows.CurrentBuildNumber
        # The machine value: the one of the process says AMD64 for an x64 program on ARM64.
        Architecture = [string](Get-ItemProperty -LiteralPath 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Environment').PROCESSOR_ARCHITECTURE
        NetRelease   = $release
        FreeBytes    = [long](New-Object IO.DriveInfo $env:SystemDrive).AvailableFreeSpace
    }
}

function Get-RmPrerequisiteProblem {
    <# One sentence for each requirement that the computer does not meet; nothing when it meets all of them. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)]$Facts)
    if ($Facts.Architecture -notin @('AMD64', 'ARM64')) { return 'Windows has to be 64-bit (x64 or ARM64), and this one is {0}.' -f $Facts.Architecture }
    if ($Facts.Architecture -eq 'ARM64' -and $Facts.Build -lt 22000) { 'On ARM64, Windows 11 or later is required (build 22000); this is build {0}.' -f $Facts.Build }
    elseif ($Facts.Build -lt 17763) { 'Windows 10 version 1809 or later is required (build 17763); this is build {0}.' -f $Facts.Build }
    if ($Facts.NetRelease -lt 461808) { '.NET Framework 4.7.2 or later is required (release 461808), a component of Windows; found release {0}.' -f $Facts.NetRelease }
    if ($Facts.FreeBytes -lt 50MB) { 'At least 50 MB free on the system drive are required; {0:N0} MB found.' -f ($Facts.FreeBytes / 1MB) }
}

function Enter-RmSetup {
    <# Lets one setup run at a time. Returns an object to dispose at the end, or nothing when another one is still running after the wait. #>
    [CmdletBinding()]
    param([int]$TimeoutSeconds = 120)
    $paths = Get-RmPaths
    # A file in Program Files, not a named mutex: any user could create the mutex first and block every update.
    [void][IO.Directory]::CreateDirectory((Split-Path $paths.InstallDir -Parent))
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ($true) {
        try { return New-Object IO.FileStream($paths.SetupLock, [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None, 1, [IO.FileOptions]::DeleteOnClose) }
        catch {
            $reason = $_.Exception.GetBaseException()
            if ($reason -isnot [IO.IOException]) { throw }
            if ((Get-Date) -ge $deadline) { return }
            Start-Sleep -Seconds 1
        }
    }
}

# ---------------------------------------------------------------- package and files

function Get-RmInstalledPath {
    <# Where a file of the package goes, relative to the installation folder; nothing when it is not installed. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$PackagePath)
    if ($PackagePath -like 'bin\*') { return $PackagePath.Substring(4) }
    if ($PackagePath -like 'Scripts\*') { return $PackagePath }
    if ($PackagePath -in @('Uninstall.ps1', 'Repair.ps1')) { return 'Scripts\' + $PackagePath }
}

function Test-RmPackageManifest {
    <# Verifies every file listed in manifest.json (relative path and SHA-256). Fails on any difference; returns the manifest. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$PackageRoot)
    $path = Join-Path $PackageRoot 'manifest.json'
    if (-not (Test-Path -LiteralPath $path)) { throw (New-RmError 'manifest.json not found in the package.' PackageDamaged) }
    $manifest = Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($entry in $manifest.files) {
        if ($entry.path -match '\.\.|^[\\/]|:') { throw (New-RmError ('Invalid path in manifest: {0}' -f $entry.path) PackageDamaged) }
        $file = Join-Path $PackageRoot $entry.path
        if (-not (Test-Path -LiteralPath $file)) { throw (New-RmError ('Missing package file: {0}' -f $entry.path) PackageDamaged) }
        if ((Get-RmFileHash256 -Path $file) -ne $entry.sha256) { throw (New-RmError ('Checksum mismatch: {0}' -f $entry.path) PackageDamaged) }
    }
    Write-RmLog ('Package verified: version {0}, {1} files.' -f $manifest.version, @($manifest.files).Count)
    return $manifest
}

function Copy-RmPackage {
    <# Copies the files of a verified package to a new folder, in the layout of the installation, and checks every copy. Files that are not
       in the manifest stay behind. Returns the number of bytes. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$PackageRoot, [Parameter(Mandatory)]$Manifest, [Parameter(Mandatory)][string]$Destination)
    $bytes = [long]0
    foreach ($entry in $Manifest.files) {
        $relative = Get-RmInstalledPath -PackagePath $entry.path
        if (-not $relative) { continue }
        $target = Join-Path $Destination $relative
        [void][IO.Directory]::CreateDirectory((Split-Path $target -Parent))
        [IO.File]::Copy((Join-Path $PackageRoot $entry.path), $target, $true)
        if ((Get-RmFileHash256 -Path $target) -ne $entry.sha256) { throw (New-RmError ('The copy of {0} is not the verified file.' -f $entry.path) PackageDamaged) }
        # A package downloaded with a browser marks its files, and .NET Framework refuses to load marked libraries.
        Unblock-File -LiteralPath $target
        $bytes += (Get-Item -LiteralPath $target).Length
    }
    [IO.File]::Copy((Join-Path $PackageRoot 'manifest.json'), (Join-Path $Destination 'Scripts\manifest.json'), $true)
    return $bytes
}

function Test-RmInstalledFiles {
    <# Installed files that are missing or are not the ones of the package, by relative path. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$InstallDir)
    $path = Join-Path $InstallDir 'Scripts\manifest.json'
    if (-not (Test-Path -LiteralPath $path)) { return 'Scripts\manifest.json' }
    foreach ($entry in (Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json).files) {
        $relative = Get-RmInstalledPath -PackagePath $entry.path
        if (-not $relative) { continue }
        $file = Join-Path $InstallDir $relative
        if (-not (Test-Path -LiteralPath $file) -or (Get-RmFileHash256 -Path $file) -ne $entry.sha256) { $relative }
    }
}

function Move-RmTree {
    <# Moves every file below From to the same place below To. Waits for a file that another program holds. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$From, [Parameter(Mandatory)][string]$To, [int]$TimeoutSeconds = 60)
    if (-not (Test-Path -LiteralPath $From)) { return }
    $root = (Get-Item -LiteralPath $From -Force).FullName.TrimEnd('\')
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    foreach ($file in @(Get-ChildItem -LiteralPath $root -Recurse -File -Force)) {
        $relative = $file.FullName.Substring($root.Length + 1)
        $target = Join-Path $To $relative
        [void][IO.Directory]::CreateDirectory((Split-Path $target -Parent))
        while ($true) {
            try { [IO.File]::Move($file.FullName, $target); break }
            catch {
                if ((Get-Date) -ge $deadline) {
                    throw (New-RmError ('{0} is still in use by another program: {1}' -f $relative, $_.Exception.GetBaseException().Message) TryAgain)
                }
                Start-Sleep -Milliseconds 250
            }
        }
    }
}

function Switch-RmFolder {
    <#
    Replaces the files of Target by the files of New and keeps the old ones in Old. If anything fails, everything goes back.
    It moves file by file. Renaming the folder would fail while any program or console uses it, and a program that is running can be
    renamed but not overwritten or deleted.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$New, [Parameter(Mandatory)][string]$Target, [Parameter(Mandatory)][string]$Old, [int]$TimeoutSeconds = 60)
    $placing = $false
    try {
        Move-RmTree -From $Target -To $Old -TimeoutSeconds $TimeoutSeconds
        $placing = $true
        Move-RmTree -From $New -To $Target -TimeoutSeconds $TimeoutSeconds
    }
    catch {
        $failure = $_
        if ($placing) { Move-RmTree -From $Target -To $New }
        Move-RmTree -From $Old -To $Target
        throw $failure
    }
    # Folders that the new version does not have. One that is somebody's current folder stays, empty.
    Get-ChildItem -LiteralPath $Target -Recurse -Directory -Force | Sort-Object { $_.FullName.Length } -Descending |
        Where-Object { -not (Get-ChildItem -LiteralPath $_.FullName -Force) } | Remove-Item -Force -ErrorAction SilentlyContinue
}

function Remove-RmFolder {
    <# Deletes a folder and waits for files that are in use. Returns whether it is gone. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Path, [int]$TimeoutSeconds = 20)
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while (Test-Path -LiteralPath $Path) {
        try { Remove-Item -LiteralPath $Path -Recurse -Force -ErrorAction Stop }
        catch {
            if ((Get-Date) -ge $deadline) { return $false }
            Start-Sleep -Milliseconds 500
        }
    }
    return $true
}

# ---------------------------------------------------------------- data folder

function Set-RmFolderSddl {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Path, [Parameter(Mandatory)][string]$Sddl)
    $security = New-Object Security.AccessControl.DirectorySecurity
    $security.SetSecurityDescriptorSddlForm($Sddl, 'Access')
    if (Test-Path -LiteralPath $Path) { [IO.Directory]::SetAccessControl($Path, $security); return }
    # The descriptor at creation is only for the folders that do not inherit: Windows does not merge what the parent passes on into it.
    if ($security.AreAccessRulesProtected) { [void][IO.Directory]::CreateDirectory($Path, $security); return }
    [void][IO.Directory]::CreateDirectory($Path)
    [IO.Directory]::SetAccessControl($Path, $security)
}

function Protect-RmDataFolder {
    <#
    C:\ProgramData\Jornada365\RebootManager: only SYSTEM and Administrators write. Users read Assets and Cache, where the agent finds the
    images, and see nothing of State, Logs and Diagnostics.
    Any user can create folders in ProgramData. One that already exists and does not belong to SYSTEM or the administrators, or is a link,
    is put aside instead of used: its creator could change its permissions again, or point it at another place.
    #>
    [CmdletBinding()]
    param()
    $paths = Get-RmPaths
    foreach ($folder in @(@((Split-Path $paths.DataDir -Parent), $script:RmVendorSddl), @($paths.DataDir, $script:RmDataSddl))) {
        $path, $sddl = $folder
        if ((Get-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue) -and -not (Test-RmTrustedFolder -Path $path)) {
            $aside = '{0}.untrusted-{1}' -f $path, (Get-Date -Format 'yyyyMMddHHmmss')
            [IO.Directory]::Move($path, $aside)
            Write-RmLog ('{0} was a link or did not belong to SYSTEM or the administrators. It was not used and is now {1}.' -f $path, $aside) 'Warning'
        }
        Set-RmFolderSddl -Path $path -Sddl $sddl
        if (-not (Test-RmTrustedFolder -Path $path)) { throw ('{0} could not be protected.' -f $path) }
    }
    foreach ($folder in @(@($paths.AssetsDir, $script:RmReadableSddl), @($paths.CacheDir, $script:RmReadableSddl), @($paths.StateDir, $script:RmPrivateSddl),
            @($paths.LogsDir, $script:RmPrivateSddl), @($paths.DiagnosticsDir, $script:RmPrivateSddl))) {
        Set-RmFolderSddl -Path $folder[0] -Sddl $folder[1]
        if (Get-ChildItem -LiteralPath $folder[0] -Force | Select-Object -First 1) {
            & icacls.exe (Join-Path $folder[0] '*') /reset /T /C /Q | Out-Null
            if ($LASTEXITCODE -ne 0) { Write-RmLog ('Permissions below {0} could not all be reset (icacls returned {1}).' -f $folder[0], $LASTEXITCODE) 'Warning' }
        }
    }
}

# ---------------------------------------------------------------- service

function Wait-RmServiceStatus {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Status, [int]$TimeoutSeconds = 60)
    $name = (Get-RmPaths).ServiceName
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ($true) {
        $svc = Get-Service -Name $name -ErrorAction SilentlyContinue
        $now = 'Missing'
        if ($null -ne $svc) { $now = $svc.Status.ToString() }
        if ($now -eq $Status) { return $true }
        if ((Get-Date) -ge $deadline) { return $false }
        Start-Sleep -Milliseconds 250
    }
}

function Stop-RmProduct {
    <# Stops the service, the agents in the user sessions and the diagnostics tool. The service stays disabled until Register-RmService. #>
    [CmdletBinding()]
    param([int]$TimeoutSeconds = 40)
    $paths = Get-RmPaths
    $svc = Get-CimInstance -ClassName Win32_Service -Filter ("Name='{0}'" -f $paths.ServiceName)
    if ($svc) {
        # Nothing may start it while its files are replaced: neither the recovery actions of Windows nor a remediation script.
        Set-Service -Name $paths.ServiceName -StartupType Disabled
        if ($svc.State -ne 'Stopped') {
            try { (Get-Service -Name $paths.ServiceName).Stop() }
            catch { Write-RmLog ('The service did not accept the stop: {0}' -f $_.Exception.GetBaseException().Message) 'Warning' }
            if (-not (Wait-RmServiceStatus -Status 'Stopped' -TimeoutSeconds $TimeoutSeconds)) {
                $id = (Get-CimInstance -ClassName Win32_Service -Filter ("Name='{0}'" -f $paths.ServiceName)).ProcessId
                Write-RmLog ('The service did not stop within {0} seconds; its process {1} is ended.' -f $TimeoutSeconds, $id) 'Warning'
                if ($id) { Stop-Process -Id $id -Force -ErrorAction SilentlyContinue }
                if (-not (Wait-RmServiceStatus -Status 'Stopped' -TimeoutSeconds 20)) { throw (New-RmError 'The service could not be stopped.' TryAgain) }
            }
            Write-RmLog 'Service stopped.'
        }
    }
    foreach ($process in @(Get-Process -Name 'RebootManager.UI', 'RebootManager.Diagnostics' -ErrorAction SilentlyContinue)) {
        # The path of a process can be unreadable; then the name decides.
        $exe = $null
        try { $exe = $process.Path } catch { $null = $_ }
        if (-not $exe -or $exe.StartsWith($paths.InstallDir + '\', [StringComparison]::OrdinalIgnoreCase)) {
            Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
        }
    }
}

function Register-RmService {
    <# Creates or corrects the service: LocalSystem, automatic (delayed) start, started again by Windows after a failure. #>
    [CmdletBinding()]
    param()
    $paths = Get-RmPaths
    $name = $paths.ServiceName
    $command = '"{0}"' -f $paths.ServiceExe
    $svc = Get-CimInstance -ClassName Win32_Service -Filter ("Name='{0}'" -f $name)
    if ($null -eq $svc) {
        [void](New-Service -Name $name -BinaryPathName $command -DisplayName $paths.ServiceDisplay -StartupType Automatic -ErrorAction Stop)
    }
    else {
        # Not "sc.exe config binPath=": Windows PowerShell drops the quotes, and an unquoted path with spaces lets Windows run C:\Program.exe.
        $change = Invoke-CimMethod -InputObject $svc -MethodName Change -Arguments @{ DisplayName = $paths.ServiceDisplay; PathName = $command; StartMode = 'Automatic' }
        if ($change.ReturnValue -ne 0) { throw ('The service could not be changed (Win32_Service.Change returned {0}).' -f $change.ReturnValue) }
    }
    foreach ($arguments in @(
            @('config', $name, 'start=', 'delayed-auto', 'obj=', 'LocalSystem'),
            @('description', $name, 'Monitors the time since the last restart and reminds users or restarts the computer according to the policy.'),
            @('failure', $name, 'reset=', '86400', 'actions=', 'restart/60000/restart/60000/restart/300000'),
            @('failureflag', $name, '1'),
            @('sidtype', $name, 'unrestricted'))) {
        $out = & sc.exe @arguments
        if ($LASTEXITCODE -ne 0) { throw ('sc.exe {0} failed ({1}): {2}' -f $arguments[0], $LASTEXITCODE, (($out | Out-String).Trim() -replace '\s+', ' ')) }
    }
    $registered = (Get-ItemProperty -LiteralPath ('HKLM:\SYSTEM\CurrentControlSet\Services\{0}' -f $name)).ImagePath
    if ($registered -ne $command) { throw ('The service is registered with {0} instead of {1}.' -f $registered, $command) }
    Write-RmLog ('Service {0} registered.' -f $name)
}

function Unregister-RmService {
    [CmdletBinding()]
    param()
    $name = (Get-RmPaths).ServiceName
    if (-not (Get-Service -Name $name -ErrorAction SilentlyContinue)) { return }
    & sc.exe delete $name | Out-Null
    if (Wait-RmServiceStatus -Status 'Missing' -TimeoutSeconds 30) { Write-RmLog 'Service removed.' }
    else { Write-RmLog 'The service is marked for deletion: Windows removes it when the last program that uses it (for example the Services console) is closed.' 'Warning' }
}

function Start-RmService {
    <# Starts the service. Windows gives a service 30 seconds to report, which a computer that is still being set up can exceed. #>
    [CmdletBinding()]
    param([int]$Attempts = 3)
    $name = (Get-RmPaths).ServiceName
    for ($i = 1; ; $i++) {
        try { Start-Service -Name $name -ErrorAction Stop; return }
        catch {
            if ($i -ge $Attempts) { throw }
            Write-RmLog ('Start {0} of {1} failed: {2}' -f $i, $Attempts, $_.Exception.Message) 'Warning'
            Start-Sleep -Seconds 5
        }
    }
}

function Wait-RmServiceReady {
    <# Waits until the service answers with this version and has evaluated the device once. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Version, [int]$TimeoutSeconds = 90)
    $name = (Get-RmPaths).ServiceName
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    $last = 'no answer'
    while ($true) {
        if ((Get-Service -Name $name).Status.ToString() -eq 'Stopped') { throw 'The service stopped right after its start. See the service log and the Application event log.' }
        $r = Invoke-RmDiagnostics -Arguments 'status', '--json'
        if ($r.ExitCode -eq 0) {
            $status = $r.Output | ConvertFrom-Json
            if ($status.ServiceVersion -eq $Version -and $status.State -ne 'Starting') { return }
            $last = 'version {0}, state {1}' -f $status.ServiceVersion, $status.State
        }
        if ((Get-Date) -ge $deadline) { throw ('The service did not get ready within {0} seconds ({1}).' -f $TimeoutSeconds, $last) }
        Start-Sleep -Seconds 1
    }
}

function Register-RmEventSource {
    [CmdletBinding()]
    param()
    $source = (Get-RmPaths).EventSource
    if ([Diagnostics.EventLog]::SourceExists($source)) { return }
    New-EventLog -LogName Application -Source $source
    Write-RmLog ('Event source {0} registered in the Application log.' -f $source)
}

# ---------------------------------------------------------------- registration of the application

function Get-RmUninstallEntry {
    <# Values of the entry in Settings > Apps, which is also what inventory tools read. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Version, [Parameter(Mandatory)][long]$Bytes)
    $paths = Get-RmPaths
    $command = '"{0}\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "{1}"' -f $env:SystemRoot, (Join-Path $paths.ScriptsDir 'Uninstall.ps1')
    return [ordered]@{
        DisplayName          = $paths.ServiceDisplay
        DisplayVersion       = $Version
        Publisher            = 'Jornada 365'
        DisplayIcon          = $paths.AgentExe
        InstallLocation      = $paths.InstallDir
        InstallDate          = Get-Date -Format 'yyyyMMdd'
        EstimatedSize        = [int][Math]::Floor($Bytes / 1KB)
        UninstallString      = $command + ' -Elevate'
        QuietUninstallString = $command
        URLInfoAbout         = 'https://github.com/sesantanajr/Intune-RebootManager'
        HelpLink             = 'https://github.com/sesantanajr/Intune-RebootManager/wiki'
        NoModify             = 1
        NoRepair             = 1
    }
}

function Get-RmValues {
    <# The named values that a registry key has; nothing when the key does not exist. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Key, [Parameter(Mandatory)][string[]]$Name)
    if (-not (Test-Path -LiteralPath $Key)) { return }
    $item = Get-Item -LiteralPath $Key
    $values = @{}
    foreach ($n in $Name) { if ($item.Property -contains $n) { $values[$n] = $item.GetValue($n) } }
    return $values
}

function Set-RmValues {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Key, [Parameter(Mandatory)][Collections.IDictionary]$Values)
    if (-not (Test-Path -LiteralPath $Key)) { [void](New-Item -Path $Key -Force) }
    foreach ($n in $Values.Keys) {
        $type = 'String'
        if ($Values[$n] -is [int]) { $type = 'DWord' }
        Set-ItemProperty -LiteralPath $Key -Name $n -Value $Values[$n] -Type $type
    }
}

function Restore-RmValues {
    <# Puts back what Get-RmValues returned: other values of the key stay, and a key that did not exist is removed. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Key, [Parameter(Mandatory)][string[]]$Name, [AllowNull()][Collections.IDictionary]$Values)
    if ($null -eq $Values) {
        if (Test-Path -LiteralPath $Key) { Remove-Item -LiteralPath $Key -Recurse -Force }
        return
    }
    foreach ($n in $Name) { if (-not $Values.Contains($n)) { Remove-ItemProperty -LiteralPath $Key -Name $n -ErrorAction SilentlyContinue } }
    Set-RmValues -Key $Key -Values $Values
}

Export-ModuleMember -Function New-RmError, Get-RmExitCode, Get-RmSystemFacts, Get-RmPrerequisiteProblem, Enter-RmSetup, Test-RmPackageManifest, Copy-RmPackage,
    Test-RmInstalledFiles, Switch-RmFolder, Remove-RmFolder, Protect-RmDataFolder, Wait-RmServiceStatus, Stop-RmProduct, Register-RmService,
    Unregister-RmService, Start-RmService, Wait-RmServiceReady, Register-RmEventSource, Get-RmUninstallEntry, Get-RmValues, Set-RmValues, Restore-RmValues
