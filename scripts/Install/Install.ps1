#Requires -Version 5.1
<#
.SYNOPSIS
    Installs or upgrades Jornada 365 Reboot Manager (install command of the Intune Win32 app).
.DESCRIPTION
    The package and the computer are checked and the new files are prepared while the installed version keeps running. Only then the
    service stops, the files are replaced and the new version starts. The installation is complete when the new service answers; if
    anything fails before that, the previous version is put back and started again. The cycle (time since the last restart, snoozes)
    is kept. One package serves x64 and ARM64.
    It never restarts the computer and does not change policies, Defender, UAC, the execution policy or Windows Update.
.PARAMETER NoStart
    Installs without starting the service (lab use).
.PARAMETER AllowDowngrade
    Replaces a newer installed version by this one.
.EXAMPLE
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install.ps1
.EXAMPLE
    .\Install.ps1 -WhatIf
    Checks the package and this computer, says what would be done and changes nothing.
.NOTES
    Windows PowerShell 5.1, SYSTEM or administrator.
    Exit codes: 0 installed; 1 failed, the previous version is back; 1603 damaged package; 1618 another setup is running or files are in
    use, try again later (Intune does); 1633 Windows version, architecture, .NET Framework or disk space not supported; 1638 a newer
    version is installed. Log: J365-RebootManager-Install.log in the log folder of the Intune Management Extension.
#>
[CmdletBinding(SupportsShouldProcess)]
param([switch]$NoStart, [switch]$AllowDowngrade)

$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'Scripts\RebootManager.Common.psm1') -Force
$exe, $arguments = Get-RmRelaunchCommand -ScriptPath $PSCommandPath -Parameters $PSBoundParameters -WindowsPowerShell
if ($exe) { & $exe @arguments; exit $LASTEXITCODE }
Import-Module (Join-Path $PSScriptRoot 'Scripts\RebootManager.Setup.psm1') -Force
Set-StrictMode -Version Latest

$paths = Get-RmPaths
$new = $paths.InstallDir + '.new'
$old = $paths.InstallDir + '.old'
$productValues = 'Version', 'InstallPath', 'InstalledUtc'
$appValues = @((Get-RmUninstallEntry -Version '0' -Bytes 0).Keys)
$lock = $null
$changing = $false
$switched = $false
$exitCode = 0

function Restore-PreviousVersion {
    Stop-RmProduct
    if ($switched) { Switch-RmFolder -New $old -Target $paths.InstallDir -Old $new }
    Restore-RmValues -Key $paths.ProductKey -Name $productValues -Values $productBefore
    Restore-RmValues -Key $paths.UninstallKey -Name $appValues -Values $appBefore
    if ($hadService) {
        Register-RmService
        if ($wasRunning) {
            Start-RmService
            if (-not (Wait-RmServiceStatus -Status 'Running')) { throw 'the service of the previous version did not start' }
        }
    }
    else {
        Unregister-RmService
        [void](Remove-RmFolder -Path $paths.InstallDir)
    }
}

try {
    if (-not $WhatIfPreference) {
        if (-not (Test-RmAdministrator)) { throw 'Administrator or SYSTEM rights are required.' }
        $lock = Enter-RmSetup
        if (-not $lock) { throw (New-RmError 'Another installation, repair or removal is still running.' TryAgain) }
        Protect-RmDataFolder
        Initialize-RmLog -Name 'Install' -Echo
        Write-RmLog ('Setup started from {0} (PowerShell {1}).' -f $PSScriptRoot, $PSVersionTable.PSVersion)
    }

    $manifest = Test-RmPackageManifest -PackageRoot $PSScriptRoot
    $version = [version]$manifest.version
    $facts = Get-RmSystemFacts
    $problems = @(Get-RmPrerequisiteProblem -Facts $facts)
    if ($problems) { throw (New-RmError ($problems -join ' ') NotSupported) }
    Write-RmLog ('This computer meets the requirements: Windows build {0}, {1}, .NET Framework release {2}.' -f $facts.Build, $facts.Architecture, $facts.NetRelease)

    $productBefore = Get-RmValues -Key $paths.ProductKey -Name $productValues
    $installed = $null
    if ($productBefore) { [void][version]::TryParse([string]$productBefore['Version'], [ref]$installed) }
    if ($installed -and $installed -gt $version -and -not $AllowDowngrade) {
        throw (New-RmError ('Version {0} is installed and is newer than this package ({1}). Use -AllowDowngrade to replace it.' -f $installed, $version) NewerInstalled)
    }
    $what = 'Install version {0}' -f $version
    if ($installed) { $what = 'Replace version {0} by version {1}' -f $installed, $version }

    if ($PSCmdlet.ShouldProcess($paths.InstallDir, $what)) {
        Write-RmLog ('{0}.' -f $what)
        foreach ($folder in @($new, $old, ($paths.InstallDir + '.staging'))) { # left by an interrupted setup, or by version 1.0
            if (-not (Remove-RmFolder -Path $folder)) { throw (New-RmError ('{0} is in use by another program.' -f $folder) TryAgain) }
        }
        $bytes = Copy-RmPackage -PackageRoot $PSScriptRoot -Manifest $manifest -Destination $new
        Write-RmLog ('New files ready ({0:N1} MB). The installed version was not touched so far.' -f ($bytes / 1MB))

        $appBefore = Get-RmValues -Key $paths.UninstallKey -Name $appValues
        $service = Get-Service -Name $paths.ServiceName -ErrorAction SilentlyContinue
        $hadService = $null -ne $service
        $wasRunning = $hadService -and $service.Status -ne 'Stopped'
        $changing = $true
        Stop-RmProduct
        Switch-RmFolder -New $new -Target $paths.InstallDir -Old $old
        $switched = $true
        Write-RmLog ('Files replaced in {0}.' -f $paths.InstallDir)
        Register-RmEventSource
        Register-RmService
        Set-RmValues -Key $paths.ProductKey -Values @{ Version = [string]$version; InstallPath = $paths.InstallDir; InstalledUtc = (Get-Date).ToUniversalTime().ToString('o') }
        Set-RmValues -Key $paths.UninstallKey -Values (Get-RmUninstallEntry -Version $version -Bytes $bytes)
        if ($NoStart) { Write-RmLog 'The service was not started (-NoStart).' }
        else {
            Start-RmService
            Wait-RmServiceReady -Version $version
            Write-RmLog 'The service is running and answers.'
        }
        $changing = $false

        foreach ($folder in @($new, $old)) {
            if (-not (Remove-RmFolder -Path $folder)) { Write-RmLog ('{0} is still in use and will be removed by the next setup.' -f $folder) 'Warning' }
        }
        $assets = Join-Path $PSScriptRoot 'Assets'
        if (Test-Path -LiteralPath $assets) {
            foreach ($file in @(Get-ChildItem -LiteralPath $assets -File | Where-Object { $_.Extension -match '^\.(png|jpg|jpeg|ico)$' -and $_.Length -le 2MB })) {
                try { Copy-Item -LiteralPath $file.FullName -Destination $paths.AssetsDir -Force; Write-RmLog ('Branding image copied: {0}' -f $file.Name) }
                catch { Write-RmLog ('Branding image {0} could not be copied: {1}' -f $file.Name, $_.Exception.Message) 'Warning' }
            }
        }
        if (-not (Test-Path -LiteralPath $paths.PolicyKey)) { Write-RmLog 'There is no policy yet: the product only observes, without reminders and without restarts.' }
        Write-RmLog ('Version {0} installed.' -f $version)
    }
}
catch {
    $exitCode = Get-RmExitCode -ErrorRecord $_
    Write-RmLog ('Setup failed: {0} (line {1})' -f $_.Exception.Message, $_.InvocationInfo.ScriptLineNumber) 'Error'
    if ($changing) {
        try {
            Restore-PreviousVersion
            if ($hadService) { Write-RmLog 'The previous version is back.' 'Warning' } else { Write-RmLog 'Everything this setup had installed was removed.' 'Warning' }
        }
        catch { Write-RmLog ('The previous version could not be put back: {0}. Run the setup again.' -f $_.Exception.Message) 'Error' }
        [void](Remove-RmFolder -Path $new)
    }
}
finally {
    if ($lock) { $lock.Dispose() }
    Write-RmLog ('Exit code {0}.' -f $exitCode)
}
exit $exitCode
