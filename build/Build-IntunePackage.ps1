#Requires -Version 5.1
<#
.SYNOPSIS
    Assembles the Intune Win32 package folder for Jornada 365 Reboot Manager, with checksums and a version manifest.
.DESCRIPTION
    Creates out\package-<rid>\ with Install.ps1, Uninstall.ps1, Repair.ps1, Scripts\ (shared module and support scripts),
    bin\ (published binaries), optional Assets\ (branding images), manifest.json (version and SHA-256 of every file) and
    SHA256SUMS.txt. It also writes out\intune-<rid>\ with the detection script stamped with the version, the Remediations scripts
    and the custom compliance files.
    The .intunewin file is produced only when you pass the path of the Microsoft Win32 Content Prep Tool (IntuneWinAppUtil.exe),
    which is not redistributed with this repository. No placeholder .intunewin is ever created.
.PARAMETER Runtime
    win-x64 or win-arm64. The binaries are taken from out\<rid>\bin (run Build.ps1 first).
.PARAMETER Version
    Version written to manifest.json and the detection script; defaults to RmVersion in Directory.Build.props.
.PARAMETER AssetsPath
    Optional folder with branding images (png, jpg, ico) copied to C:\ProgramData\Jornada365\RebootManager\Assets at install.
.PARAMETER IntuneWinAppUtilPath
    Optional full path to IntuneWinAppUtil.exe (download it from Microsoft).
.EXAMPLE
    .\build\Build-IntunePackage.ps1 -IntuneWinAppUtilPath C:\Tools\IntuneWinAppUtil.exe
.NOTES
    Exit codes: 0 success, 1 failure.
#>
[CmdletBinding()]
param(
    [ValidateSet('win-x64', 'win-arm64')][string]$Runtime = 'win-x64',
    [string]$OutputRoot,
    [ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [string]$AssetsPath,
    [string]$IntuneWinAppUtilPath
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = Split-Path $PSScriptRoot -Parent
if (-not $OutputRoot) { $OutputRoot = Join-Path $repo 'out' }

try {
    $props = [xml](Get-Content -LiteralPath (Join-Path $repo 'Directory.Build.props') -Raw)
    # PowerShell variable names are case-insensitive: use a different name than the validated -Version parameter.
    $pkgVersion = $Version
    if (-not $pkgVersion) { $pkgVersion = [string]($props.Project.PropertyGroup | Where-Object { $_.RmVersion } | Select-Object -First 1).RmVersion }
    if (-not $pkgVersion) { throw 'RmVersion not found in Directory.Build.props.' }
    $bin = Join-Path $OutputRoot ('{0}\bin' -f $Runtime)
    if (-not (Test-Path -LiteralPath (Join-Path $bin 'RebootManager.Service.exe'))) { throw ('Binaries not found in {0}. Run build\Build.ps1 first.' -f $bin) }

    $package = Join-Path $OutputRoot ('package-{0}' -f $Runtime)
    $intune = Join-Path $OutputRoot ('intune-{0}' -f $Runtime)
    foreach ($dir in @($package, $intune)) {
        if (Test-Path -LiteralPath $dir) { Remove-Item -LiteralPath $dir -Recurse -Force }
        New-Item -ItemType Directory -Path $dir -Force | Out-Null
    }

    Copy-Item -LiteralPath $bin -Destination (Join-Path $package 'bin') -Recurse
    foreach ($name in @('Install.ps1', 'Uninstall.ps1', 'Repair.ps1')) {
        Copy-Item -LiteralPath (Join-Path $repo ('scripts\Install\{0}' -f $name)) -Destination $package
    }
    $scripts = Join-Path $package 'Scripts'
    New-Item -ItemType Directory -Path $scripts -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $repo 'scripts\Common\RebootManager.Common.psm1') -Destination $scripts
    Copy-Item -Path (Join-Path $repo 'scripts\Tools\*.ps1') -Destination $scripts
    if ($AssetsPath) {
        $assets = Join-Path $package 'Assets'
        New-Item -ItemType Directory -Path $assets -Force | Out-Null
        Get-ChildItem -LiteralPath $AssetsPath -File | Where-Object { $_.Extension -match '^\.(png|jpg|jpeg|ico)$' } |
            ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $assets }
    }

    # Version manifest with the SHA-256 of every file; Install.ps1 refuses a package that does not match it.
    $files = Get-ChildItem -LiteralPath $package -Recurse -File | Sort-Object FullName | ForEach-Object {
        $relative = $_.FullName.Substring($package.Length + 1)
        [ordered]@{ path = $relative; size = $_.Length; sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() }
    }
    $manifest = [ordered]@{
        product  = 'Jornada 365 Reboot Manager'
        version  = $pkgVersion
        runtime  = $Runtime
        builtUtc = (Get-Date).ToUniversalTime().ToString('o')
        commit   = (& git -C $repo rev-parse --short HEAD 2>$null)
        files    = @($files)
    }
    $utf8 = New-Object Text.UTF8Encoding($false)
    [IO.File]::WriteAllText((Join-Path $package 'manifest.json'), ($manifest | ConvertTo-Json -Depth 4), $utf8)
    $sums = ($files | ForEach-Object { '{0}  {1}' -f $_.sha256, ($_.path -replace '\\', '/') }) -join "`n"
    [IO.File]::WriteAllText((Join-Path $package 'SHA256SUMS.txt'), $sums + "`n", $utf8)

    # Detection script stamped with the version (UTF-8 with BOM, as recommended for Intune detection scripts).
    $detect = (Get-Content -LiteralPath (Join-Path $repo 'scripts\Install\Detect.ps1') -Raw) -replace "\`$ExpectedVersion = '[0-9.]+'", ("`$ExpectedVersion = '{0}'" -f $pkgVersion)
    [IO.File]::WriteAllText((Join-Path $intune 'Detect.ps1'), $detect, (New-Object Text.UTF8Encoding($true)))
    Copy-Item -Path (Join-Path $repo 'scripts\Remediations\*.ps1') -Destination $intune
    Copy-Item -Path (Join-Path $repo 'scripts\Compliance\*') -Destination $intune

    if ($IntuneWinAppUtilPath) {
        if (-not (Test-Path -LiteralPath $IntuneWinAppUtilPath)) { throw ('IntuneWinAppUtil.exe not found: {0}' -f $IntuneWinAppUtilPath) }
        & $IntuneWinAppUtilPath -c $package -s 'Install.ps1' -o $intune -q
        if ($LASTEXITCODE -ne 0) { throw ('IntuneWinAppUtil.exe failed with exit code {0}.' -f $LASTEXITCODE) }
        Write-Host ('Intune package created in {0}.' -f $intune)
    }
    else {
        Write-Host 'No .intunewin created. Run IntuneWinAppUtil.exe (Microsoft Win32 Content Prep Tool) with:'
        Write-Host ('  IntuneWinAppUtil.exe -c "{0}" -s Install.ps1 -o "{1}" -q' -f $package, $intune)
    }
    Write-Host ('Package folder: {0} (version {1}, {2} files)' -f $package, $pkgVersion, @($files).Count)
    exit 0
}
catch {
    Write-Error $_.Exception.Message -ErrorAction Continue
    exit 1
}
