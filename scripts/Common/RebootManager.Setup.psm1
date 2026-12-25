#Requires -Version 5.1

<#
.SYNOPSIS
    Building blocks of Install.ps1, Repair.ps1 and Uninstall.ps1.
.DESCRIPTION
    Verifies and copies the package, replaces the files of an installation without losing the old ones, undoes a setup that failed or
    was interrupted, protects the data folder, registers the service and the application, and waits until the service answers.
    Nothing here restarts the computer.
.NOTES
    Windows PowerShell 5.1. ASCII only. No external modules. An error that has a meaning for Intune carries its exit code in
    Exception.Data['ExitCode'].
#>

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'RebootManager.Common.psm1')

# Exit codes that Intune or Windows Installer already know.
$script:RmExitCode = @{ PackageDamaged = 1603; TryAgain = 1618; NotSupported = 1633; NewerInstalled = 1638 }

# What the setup writes into the key of the product. Other values there belong to the service.
$script:RmProductValues = 'Version', 'InstallPath', 'InstalledUtc'

# Permissions of the data folder. The service uses the same ones when it creates a missing folder (DataFolders.cs; a test compares them).
# The folder of the publisher is shared with other products: below it everything stays as Windows has it in ProgramData, but users cannot
# create anything in the folder itself.
$script:RmVendorSddl = 'D:PAI(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICIIO;GA;;;CO)(A;OICI;0x1200a9;;;BU)(A;CIIO;DCLCRPCR;;;BU)'
$script:RmDataSddl = 'D:PAI(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;;0x1200a9;;;BU)'
$script:RmReadableSddl = 'D:AI(A;OICI;0x1200a9;;;BU)'
$script:RmPrivateSddl = 'D:AI'

# Permissions of the note about the way back. Whoever can read a file can keep it open, and then nobody can delete it.
$script:RmNoteSddl = 'D:PAI(A;;FA;;;SY)(A;;FA;;;BA)'

# What undoes a setup that was interrupted.
$script:RmUndoFiles = 'Scripts\RebootManager.Common.psm1', 'Scripts\RebootManager.Setup.psm1', 'Scripts\Repair.ps1'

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
    <# Writes the files of a verified package to a new folder, in the layout of the installation, and checks every one. Files that are not
       in the manifest stay behind. Returns the number of bytes. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$PackageRoot, [Parameter(Mandatory)]$Manifest, [Parameter(Mandatory)][string]$Destination)
    $bytes = [long]0
    foreach ($entry in $Manifest.files) {
        $relative = Get-RmInstalledPath -PackagePath $entry.path
        if (-not $relative) { continue }
        $target = Join-Path $Destination $relative
        # Written, not copied: a copy keeps the mark of a download, and .NET Framework refuses to load marked libraries.
        $content = [IO.File]::ReadAllBytes((Join-Path $PackageRoot $entry.path))
        Save-RmFile -Path $target -Content $content
        if ((Get-RmFileHash256 -Path $target) -ne $entry.sha256) { throw (New-RmError ('The copy of {0} is not the verified file.' -f $entry.path) PackageDamaged) }
        $bytes += $content.Length
    }
    Save-RmFile -Path (Join-Path $Destination 'Scripts\manifest.json') -Content ([IO.File]::ReadAllBytes((Join-Path $PackageRoot 'manifest.json')))
    return $bytes
}

function Save-RmFile {
    <# Writes a file that is on the disk when the function returns. What is only in the memory of Windows is lost in a power failure. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Path, [Parameter(Mandatory)][AllowEmptyCollection()][byte[]]$Content, [string]$Sddl)
    [void][IO.Directory]::CreateDirectory((Split-Path $Path -Parent))
    if ($Sddl) {
        $security = New-Object Security.AccessControl.FileSecurity
        $security.SetSecurityDescriptorSddlForm($Sddl, 'Access')
        $stream = [IO.File]::Create($Path, 4096, [IO.FileOptions]::None, $security)
    }
    else { $stream = [IO.File]::Create($Path) }
    try { $stream.Write($Content, 0, $Content.Length); $stream.Flush($true) }
    finally { $stream.Dispose() }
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

function Get-RmFileName {
    <# Relative paths of all files below a folder; nothing when there is no such folder. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) { return }
    $root = (Get-Item -LiteralPath $Path -Force).FullName.TrimEnd('\')
    foreach ($file in @(Get-ChildItem -LiteralPath $root -Recurse -File -Force)) { $file.FullName.Substring($root.Length + 1) }
}

function Move-RmFile {
    <# Moves files, given by their relative path, from one folder to the same place below another, or copies them. Waits for a file that
       another program holds. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$From, [Parameter(Mandatory)][string]$To, [string[]]$Name, [int]$TimeoutSeconds = 60, [switch]$Copy)
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    foreach ($file in $Name) {
        $target = Join-Path $To $file
        [void][IO.Directory]::CreateDirectory((Split-Path $target -Parent))
        while ($true) {
            try {
                if ($Copy) { Save-RmFile -Path $target -Content ([IO.File]::ReadAllBytes((Join-Path $From $file))) }
                else { [IO.File]::Move((Join-Path $From $file), $target) }
                break
            }
            catch {
                if ((Get-Date) -ge $deadline) {
                    throw (New-RmError ('{0} is still in use by another program: {1}' -f $file, $_.Exception.GetBaseException().Message) TryAgain)
                }
                Start-Sleep -Milliseconds 250
            }
        }
    }
}

function Remove-RmEmptyFolder {
    <# Deletes the folders below a folder that have no files. One that is somebody's current folder stays, empty. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) { return }
    Get-ChildItem -LiteralPath $Path -Recurse -Directory -Force | Sort-Object { $_.FullName.Length } -Descending |
        Where-Object { -not (Get-ChildItem -LiteralPath $_.FullName -Force) } | Remove-Item -Force -ErrorAction SilentlyContinue
}

function Switch-RmFolder {
    <#
    Replaces the files of Target by the files of New and keeps the old ones in Old. Without New, the files only go away.
    It moves file by file. Renaming the folder would fail while any program or console uses it, and a program that is running can be
    renamed but not overwritten or deleted. Where it stops half way, Restore-RmFolder goes back. The scripts that do this are copied, so
    that all of them are in New at any time.
    #>
    [CmdletBinding()]
    param([string]$New, [Parameter(Mandatory)][string]$Target, [Parameter(Mandatory)][string]$Old, [int]$TimeoutSeconds = 60)
    Move-RmFile -From $Target -To $Old -Name (Get-RmFileName -Path $Target) -TimeoutSeconds $TimeoutSeconds
    if ($New) {
        $name = @(Get-RmFileName -Path $New)
        Move-RmFile -From $New -To $Target -Name @($name | Where-Object { $_ -notin $script:RmUndoFiles }) -TimeoutSeconds $TimeoutSeconds
        Move-RmFile -From $New -To $Target -Name @($name | Where-Object { $_ -in $script:RmUndoFiles }) -TimeoutSeconds $TimeoutSeconds -Copy
    }
    Remove-RmEmptyFolder -Path $Target
}

function Restore-RmFolder {
    <#
    Undoes Switch-RmFolder, wherever it stopped, and can be repeated. File lists what Target had before. What is in Target and is not on
    the list, or is also in Old, belongs to the new version.
    #>
    [CmdletBinding()]
    param([string[]]$File, [Parameter(Mandatory)][string]$New, [Parameter(Mandatory)][string]$Target, [Parameter(Mandatory)][string]$Old, [int]$TimeoutSeconds = 60)
    $added = @(Get-RmFileName -Path $Target | Where-Object { $File -notcontains $_ -or (Test-Path -LiteralPath (Join-Path $Old $_)) })
    foreach ($copy in @($added | Where-Object { Test-Path -LiteralPath (Join-Path $New $_) })) {
        if (-not (Remove-RmFolder -Path (Join-Path $Target $copy) -TimeoutSeconds $TimeoutSeconds)) { throw (New-RmError ('{0} is still in use by another program.' -f $copy) TryAgain) }
    }
    Move-RmFile -From $Target -To $New -Name @($added | Where-Object { Test-Path -LiteralPath (Join-Path $Target $_) }) -TimeoutSeconds $TimeoutSeconds
    Move-RmFile -From $Old -To $Target -Name (Get-RmFileName -Path $Old) -TimeoutSeconds $TimeoutSeconds
    Remove-RmEmptyFolder -Path $Target
}

function Remove-RmFolder {
    <# Deletes a folder, or a file, and waits for what is in use. Returns whether it is gone. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Path, [int]$TimeoutSeconds = 20)
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while (Test-Path -LiteralPath $Path) {
        Remove-Item -LiteralPath $Path -Recurse -Force -ErrorAction SilentlyContinue # a file in use does not keep the others
        if (-not (Test-Path -LiteralPath $Path)) { break }
        if ((Get-Date) -ge $deadline) { return $false }
        Start-Sleep -Milliseconds 500
    }
    return $true
}

# ---------------------------------------------------------------- undoing a setup

function Save-RmUndo {
    <# Writes down files, registration and service as they are before a setup changes them. As long as this note exists the setup is not
       complete, and Undo-RmSetup can go back: at once, or in the next setup when this one was interrupted. #>
    [CmdletBinding()]
    param()
    $paths = Get-RmPaths
    $service = Get-Service -Name $paths.ServiceName -ErrorAction SilentlyContinue
    $startType = $null
    if ($service) { $startType = [string]$service.StartType }
    $note = @{
        File      = @(Get-RmFileName -Path $paths.InstallDir)
        Service   = $null -ne $service
        Running   = $null -ne $service -and $service.Status -ne 'Stopped'
        StartType = $startType
        Product   = Get-RmValues -Key $paths.ProductKey -Name $script:RmProductValues
        App       = Get-RmValues -Key $paths.UninstallKey -Name @((Get-RmUninstallEntry -Version '0' -Bytes 0).Keys)
    }
    Save-RmFile -Path $paths.SetupUndo -Content ([Text.Encoding]::UTF8.GetBytes([Management.Automation.PSSerializer]::Serialize($note, 3))) -Sddl $script:RmNoteSddl
}

function Undo-RmSetup {
    <# Goes back to what Save-RmUndo wrote down, wherever the setup stopped. Can be repeated until it succeeds: the note is deleted last. #>
    [CmdletBinding()]
    param([int]$TimeoutSeconds = 60)
    $paths = Get-RmPaths
    if (-not (Test-Path -LiteralPath $paths.SetupUndo)) { return }
    $text = [IO.File]::ReadAllText($paths.SetupUndo)
    try { $note = [Management.Automation.PSSerializer]::Deserialize($text) }
    catch {
        Write-RmLog 'The last setup stopped before it changed anything.' # the note is on the disk before the first change
        Remove-RmUndo
        return
    }
    Stop-RmProduct
    if (-not $note.Service) {
        Unregister-RmService
        Unregister-RmNotification
    }
    Restore-RmValues -Key $paths.ProductKey -Name $script:RmProductValues -Values $note.Product
    Restore-RmValues -Key $paths.UninstallKey -Name @((Get-RmUninstallEntry -Version '0' -Bytes 0).Keys) -Values $note.App
    Restore-RmFolder -File $note.File -New ($paths.InstallDir + '.new') -Target $paths.InstallDir -Old ($paths.InstallDir + '.old') -TimeoutSeconds $TimeoutSeconds
    $result = 'Everything that the setup had installed was removed.' # but not the event source: its events say why the service did not start
    if ($note.Service) {
        $result = 'The previous version is back.'
        Register-RmService
        if ($note.Running) {
            try { Start-RmService }
            catch { $result = 'The previous version is back, but its service does not start: {0}' -f $_.Exception.Message }
        }
        if ($note.StartType -in 'Manual', 'Disabled') { Set-Service -Name $paths.ServiceName -StartupType $note.StartType }
    }
    Remove-RmUndo -TimeoutSeconds $TimeoutSeconds # not before the service runs: whoever keeps the note open must not keep the product stopped
    foreach ($folder in ($paths.InstallDir + '.new'), ($paths.InstallDir + '.old')) { [void](Remove-RmFolder -Path $folder) }
    if (-not $note.File) { [void](Remove-RmFolder -Path $paths.InstallDir) }
    Write-RmLog $result 'Warning'
}

function Remove-RmUndo {
    <# From here on there is nothing to undo: the new version has proved itself, or everything is as it was before. #>
    [CmdletBinding()]
    param([int]$TimeoutSeconds = 60)
    $file = (Get-RmPaths).SetupUndo
    if (-not (Remove-RmFolder -Path $file -TimeoutSeconds $TimeoutSeconds)) { throw (New-RmError ('{0} is in use by another program.' -f $file) TryAgain) }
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
    foreach ($folder in @(@((Split-Path $paths.DataDir -Parent), $script:RmVendorSddl), @($paths.DataDir, $script:RmDataSddl), @($paths.AssetsDir, $script:RmReadableSddl),
            @($paths.CacheDir, $script:RmReadableSddl), @($paths.StateDir, $script:RmPrivateSddl), @($paths.LogsDir, $script:RmPrivateSddl), @($paths.DiagnosticsDir, $script:RmPrivateSddl))) {
        $path, $sddl = $folder
        if ((Get-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue) -and -not (Test-RmTrustedFolder -Path $path)) {
            $aside = '{0}.untrusted-{1}' -f $path, (Get-Date -Format 'yyyyMMddHHmmss')
            try { [IO.Directory]::Move($path, $aside) }
            catch { throw (New-RmError ('{0} does not belong to SYSTEM or the administrators and could not be put aside: {1}' -f $path, $_.Exception.GetBaseException().Message) TryAgain) }
            Write-RmLog ('{0} was a link or did not belong to SYSTEM or the administrators. It was not used and is now {1}.' -f $path, $aside) 'Warning'
        }
        Set-RmFolderSddl -Path $path -Sddl $sddl
        if (-not (Test-RmTrustedFolder -Path $path)) { throw ('{0} could not be protected.' -f $path) }
    }
    foreach ($path in $paths.AssetsDir, $paths.CacheDir, $paths.StateDir, $paths.LogsDir, $paths.DiagnosticsDir) { Reset-RmFolderContent -Path $path }
}

function Reset-RmFolderContent {
    <# Gives everything below a folder the permissions of the folder and an owner that can be trusted. Links go away: something else could
       be changed through them. For the same reason this works level by level, because "icacls /T" follows links to other places. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Path)
    $ErrorActionPreference = 'Continue' # Windows PowerShell would stop at the first message of icacls
    foreach ($item in @(Get-ChildItem -LiteralPath $Path -Force)) {
        if (-not ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { continue }
        $item.Delete() # only the link, not what it points to
        Write-RmLog ('{0} was a link and was removed.' -f $item.FullName) 'Warning'
    }
    $items = @(Get-ChildItem -LiteralPath $Path -Force)
    if (-not $items) { return }
    foreach ($change in @('/setowner', '*S-1-5-32-544'), @('/reset')) {
        & icacls.exe (Join-Path $Path '*') @change /L /C /Q 2>$null | Out-Null
        if ($LASTEXITCODE -ne 0) { Write-RmLog ('icacls {0} did not succeed for everything in {1} ({2}).' -f $change[0], $Path, $LASTEXITCODE) 'Warning' }
    }
    foreach ($folder in $items) { if ($folder.PSIsContainer) { Reset-RmFolderContent -Path $folder.FullName } }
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

function Test-RmServiceDeletePending {
    <# True while Windows waits for other programs (for example the Services console) to let go of a service that was deleted. Until then it
       can be neither changed nor created again. #>
    [CmdletBinding()]
    param()
    $values = Get-RmValues -Key ('HKLM:\SYSTEM\CurrentControlSet\Services\{0}' -f (Get-RmPaths).ServiceName) -Name 'DeleteFlag'
    return $null -ne $values -and $values['DeleteFlag'] -eq 1
}

function Stop-RmProduct {
    <# Stops the service, the agents in the user sessions and the diagnostics tool. The service stays disabled until Register-RmService. #>
    [CmdletBinding()]
    param([int]$TimeoutSeconds = 40)
    $paths = Get-RmPaths
    $svc = Get-CimInstance -ClassName Win32_Service -Filter ("Name='{0}'" -f $paths.ServiceName)
    if ($svc) {
        # Nothing may start it while its files are replaced: neither the recovery actions of Windows nor a remediation script.
        if (-not (Test-RmServiceDeletePending)) { Set-Service -Name $paths.ServiceName -StartupType Disabled }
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

function Unregister-RmNotification {
    <# Removes what service and agent register so that Windows shows their notifications: the shortcut in the Start menu and, for every
       user who is signed in, name and icon. Other users keep an unused entry. #>
    [CmdletBinding()]
    param()
    $product = Get-RmValues -Key (Get-RmPaths).ProductKey -Name 'ShortcutPath'
    $programs = [Environment]::GetFolderPath('CommonPrograms') + '\'
    if ($product -and $product['ShortcutPath'] -and $product['ShortcutPath'].StartsWith($programs, [StringComparison]::OrdinalIgnoreCase) -and (Test-Path -LiteralPath $product['ShortcutPath'])) {
        Remove-Item -LiteralPath $product['ShortcutPath'] -Force
        Write-RmLog ('Shortcut removed: {0}' -f $product['ShortcutPath'])
    }
    foreach ($user in @(Get-ChildItem -LiteralPath 'Registry::HKEY_USERS' -ErrorAction SilentlyContinue | Where-Object { $_.PSChildName -match '^S-1-(5-21|12-1)-[\d-]+$' })) {
        $entry = 'Registry::HKEY_USERS\{0}\Software\Classes\AppUserModelId\Jornada365.RebootManager' -f $user.PSChildName
        if (Test-Path -LiteralPath $entry) { Remove-Item -LiteralPath $entry -Recurse -Force -ErrorAction SilentlyContinue }
    }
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
        InstallDate          = [datetime]::Now.ToString('yyyyMMdd', [Globalization.CultureInfo]::InvariantCulture)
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
    <# The named values that a registry key has; $null when the key does not exist. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Key, [Parameter(Mandatory)][string[]]$Name)
    if (-not (Test-Path -LiteralPath $Key)) { return $null } # a real null: Save-RmUndo writes it down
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
    Test-RmInstalledFiles, Get-RmFileName, Switch-RmFolder, Restore-RmFolder, Remove-RmFolder, Save-RmUndo, Undo-RmSetup, Remove-RmUndo,
    Protect-RmDataFolder, Wait-RmServiceStatus, Test-RmServiceDeletePending, Stop-RmProduct, Register-RmService, Unregister-RmService, Start-RmService, Wait-RmServiceReady,
    Register-RmEventSource, Unregister-RmNotification, Get-RmUninstallEntry, Get-RmValues, Set-RmValues, Restore-RmValues
