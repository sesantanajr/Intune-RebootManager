#Requires -Version 5.1
<#
.SYNOPSIS
    Installs or upgrades Jornada 365 Reboot Manager (Intune Win32 app install command).
.DESCRIPTION
    Verifies the package checksums, stops the service and user agents, copies the binaries to
    C:\Program Files\Jornada365\RebootManager, creates the data folders with restricted ACLs, registers the event source and the
    LocalSystem service, records the version and starts the service. The cycle state is preserved on upgrade.
    It never restarts the computer, never changes policies, Defender, UAC, the execution policy or Windows Update.
.PARAMETER NoStart
    Installs without starting the service (lab use).
.EXAMPLE
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install.ps1
.NOTES
    Windows PowerShell 5.1, runs as SYSTEM. Exit codes: 0 success, 1 failure, 1603 package verification failed.
#>
[CmdletBinding(SupportsShouldProcess)]
param([switch]$NoStart)

$ErrorActionPreference = 'Stop'
$packageRoot = $PSScriptRoot
Import-Module (Join-Path $packageRoot 'Scripts\RebootManager.Common.psm1') -Force
if (Invoke-RmSysNativeRelaunch -ScriptPath $PSCommandPath -Parameters $PSBoundParameters) { exit $LASTEXITCODE }
Set-StrictMode -Version Latest

$paths = Get-RmPaths
Initialize-RmLog -Name 'Install' | Out-Null
$exitCode = 0
try {
    Write-RmLog ('Install started from {0} (PowerShell {1}, 64-bit {2}).' -f $packageRoot, $PSVersionTable.PSVersion, [Environment]::Is64BitProcess)
    if (-not (Test-RmAdministrator)) { throw 'Administrator or SYSTEM rights are required.' }

    try {
        $manifest = Test-RmPackageManifest -PackageRoot $packageRoot
    }
    catch {
        Write-RmLog ('Package verification failed: {0}' -f $_.Exception.Message) 'Error'
        $exitCode = 1603
        throw
    }

    $previous = $null
    if (Test-Path -LiteralPath $paths.ProductKey) {
        $previous = (Get-ItemProperty -LiteralPath $paths.ProductKey -ErrorAction SilentlyContinue).Version
    }
    Write-RmLog ('Installing version {0} (previous: {1}).' -f $manifest.version, $(if ($previous) { $previous } else { 'none' }))

    # 1. Stop the service and the user agents so the files can be replaced.
    $svc = Get-Service -Name $paths.ServiceName -ErrorAction SilentlyContinue
    if ($svc -and $svc.Status -ne 'Stopped' -and $PSCmdlet.ShouldProcess($paths.ServiceName, 'Stop service')) {
        Stop-Service -Name $paths.ServiceName -Force -ErrorAction SilentlyContinue
        if (-not (Wait-RmServiceStatus -Name $paths.ServiceName -Status 'Stopped' -TimeoutSeconds 60)) {
            throw 'The service did not stop within 60 seconds.'
        }
        Write-RmLog 'Service stopped.'
    }
    Stop-RmAgents

    # 2. Copy binaries: staging folder first, then replace, so a failed copy never leaves a half-updated install.
    $source = Join-Path $packageRoot 'bin'
    $staging = '{0}.staging' -f $paths.InstallDir
    if ($PSCmdlet.ShouldProcess($paths.InstallDir, 'Copy binaries')) {
        if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
        New-Item -ItemType Directory -Path $staging -Force | Out-Null
        Copy-Item -Path (Join-Path $source '*') -Destination $staging -Recurse -Force
        $scriptsTarget = Join-Path $staging 'Scripts'
        New-Item -ItemType Directory -Path $scriptsTarget -Force | Out-Null
        Copy-Item -Path (Join-Path $packageRoot 'Scripts\*') -Destination $scriptsTarget -Recurse -Force
        foreach ($name in @('Uninstall.ps1', 'Repair.ps1', 'manifest.json')) {
            $file = Join-Path $packageRoot $name
            if (Test-Path -LiteralPath $file) { Copy-Item -LiteralPath $file -Destination $scriptsTarget -Force }
        }
        if (Test-Path -LiteralPath $paths.InstallDir) {
            $old = '{0}.old' -f $paths.InstallDir
            if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old -Recurse -Force }
            Rename-Item -LiteralPath $paths.InstallDir -NewName (Split-Path $old -Leaf)
            Rename-Item -LiteralPath $staging -NewName (Split-Path $paths.InstallDir -Leaf)
            Remove-Item -LiteralPath $old -Recurse -Force -ErrorAction SilentlyContinue
        }
        else {
            $parent = Split-Path $paths.InstallDir -Parent
            if (-not (Test-Path -LiteralPath $parent)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
            Rename-Item -LiteralPath $staging -NewName (Split-Path $paths.InstallDir -Leaf)
        }
        Write-RmLog ('Binaries copied to {0}.' -f $paths.InstallDir)
    }

    # 3. Data folders and ACLs. Existing state, cache and logs are kept.
    Set-RmDataAcl
    $assets = Join-Path $packageRoot 'Assets'
    if ((Test-Path -LiteralPath $assets) -and $PSCmdlet.ShouldProcess($paths.AssetsDir, 'Copy branding assets')) {
        Get-ChildItem -LiteralPath $assets -File | Where-Object { $_.Extension -match '^\.(png|jpg|jpeg|ico)$' -and $_.Length -le 2MB } |
            ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $paths.AssetsDir -Force; Write-RmLog ('Branding asset copied: {0}' -f $_.Name) }
    }

    # 4. Event source, service, product registration.
    Register-RmEventSource
    Register-RmService
    if ($PSCmdlet.ShouldProcess($paths.ProductKey, 'Write product registration')) {
        if (-not (Test-Path -LiteralPath $paths.ProductKey)) { New-Item -Path $paths.ProductKey -Force | Out-Null }
        Set-ItemProperty -LiteralPath $paths.ProductKey -Name 'Version' -Value ([string]$manifest.version)
        Set-ItemProperty -LiteralPath $paths.ProductKey -Name 'InstallPath' -Value $paths.InstallDir
        Set-ItemProperty -LiteralPath $paths.ProductKey -Name 'InstalledUtc' -Value ((Get-Date).ToUniversalTime().ToString('o'))
    }

    # 5. Start.
    if (-not $NoStart -and $PSCmdlet.ShouldProcess($paths.ServiceName, 'Start service')) {
        Start-Service -Name $paths.ServiceName
        if (-not (Wait-RmServiceStatus -Name $paths.ServiceName -Status 'Running' -TimeoutSeconds 60)) {
            throw 'The service did not reach the Running state within 60 seconds.'
        }
        Write-RmLog 'Service started.'
    }

    $policy = 'not configured'
    if (Test-Path -LiteralPath $paths.PolicyKey) { $policy = 'present' }
    Write-RmLog ('Install completed. Policy key {0}. Without policy the product runs in audit mode (no notifications, no restarts).' -f $policy)
}
catch {
    Write-RmLog ('Install failed: {0} (line {1})' -f $_.Exception.Message, $_.InvocationInfo.ScriptLineNumber) 'Error'
    if ($exitCode -eq 0) { $exitCode = 1 }
}
finally {
    $staging = '{0}.staging' -f $paths.InstallDir
    if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force -ErrorAction SilentlyContinue }
    Write-RmLog ('Install finished with exit code {0}.' -f $exitCode)
}
exit $exitCode
