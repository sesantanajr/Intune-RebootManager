#Requires -Version 5.1

<#
.SYNOPSIS
    Assembles the setup package, the files for the Intune admin center and the release files from out\bin.
.DESCRIPTION
    out\package  Setup: Install.ps1, Uninstall.ps1, Repair.ps1, Scripts, bin and manifest.json with the SHA-256 of every file.
    out\intune   Everything else that Intune asks for: ADMX/ADML, detection script, custom compliance and Remediations.
    out\release  Both as ZIP files, the .intunewin file and SHA256SUMS.txt.
    The .intunewin file needs the Microsoft Win32 Content Prep Tool (IntuneWinAppUtil.exe), which is not part of this repository.
.PARAMETER IntuneWinAppUtilPath
    Path of IntuneWinAppUtil.exe. Without it no .intunewin file is created.
.PARAMETER AssetsPath
    Folder with branding images (png, jpg, ico) that the setup copies to the computers.
.PARAMETER SigningCertificateThumbprint
    Signs our programs and all scripts with this code signing certificate of the certificate store. Needed where only signed scripts or
    programs may run (execution policy AllSigned, App Control for Business, some attack surface reduction rules).
.PARAMETER TimestampServer
    Time stamp server for the signatures. An empty text signs without a time stamp.
.PARAMETER Version
    Version of the package; default: RmVersion of Directory.Build.props.
.PARAMETER OutputRoot
    Output folder instead of out.
.EXAMPLE
    .\build\Build-IntunePackage.ps1 -IntuneWinAppUtilPath C:\Tools\IntuneWinAppUtil.exe
.NOTES
    Run Build.ps1 first. Exit codes: 0 success, 1 failure.
#>
[CmdletBinding()]
param(
    [string]$IntuneWinAppUtilPath,
    [string]$AssetsPath,
    [ValidatePattern('^[0-9A-Fa-f]{40}$')][string]$SigningCertificateThumbprint,
    [string]$TimestampServer = 'http://timestamp.digicert.com',
    [ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [string]$OutputRoot
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = Split-Path $PSScriptRoot -Parent
if (-not $OutputRoot) { $OutputRoot = Join-Path $repo 'out' }
$utf8 = New-Object Text.UTF8Encoding $false

function Copy-File([string]$Source, [string]$Folder) {
    [void][IO.Directory]::CreateDirectory($Folder)
    Copy-Item -Path (Join-Path $repo $Source) -Destination $Folder
}

function Get-Sha256([string]$Path) { return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() }

function Compress-Folder([string]$Folder, [string]$Zip) {
    # Not Compress-Archive: in Windows PowerShell it writes names with backslashes, which other systems do not take for folders.
    $archive = [IO.Compression.ZipFile]::Open($Zip, 'Create')
    try {
        foreach ($file in Get-ChildItem -LiteralPath $Folder -Recurse -File) {
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, ($file.FullName.Substring($Folder.Length + 1) -replace '\\', '/'))
        }
    }
    finally { $archive.Dispose() }
}

try {
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    if ($Version) { $number = $Version } # another name, because assigning to the parameter would validate again
    else { $number = [regex]::Match([IO.File]::ReadAllText((Join-Path $repo 'Directory.Build.props')), '<RmVersion>([^<]+)<').Groups[1].Value }
    $bin, $package, $intune, $release = 'bin', 'package', 'intune', 'release' | ForEach-Object { Join-Path $OutputRoot $_ }
    if (-not (Test-Path -LiteralPath (Join-Path $bin 'RebootManager.Service.exe'))) { throw ('Programs not found in {0}. Run build\Build.ps1 first.' -f $bin) }
    foreach ($folder in $package, $intune, $release) {
        if (Test-Path -LiteralPath $folder) { Remove-Item -LiteralPath $folder -Recurse -Force }
        [void][IO.Directory]::CreateDirectory($folder)
    }

    Copy-Item -LiteralPath $bin -Destination $package -Recurse
    foreach ($name in 'Install.ps1', 'Uninstall.ps1', 'Repair.ps1') { Copy-File "scripts\Install\$name" $package }
    Copy-File 'scripts\Common\*.psm1' (Join-Path $package 'Scripts')
    Copy-File 'scripts\Tools\*.ps1' (Join-Path $package 'Scripts')
    if ($AssetsPath) {
        $assets = Join-Path $package 'Assets'
        [void][IO.Directory]::CreateDirectory($assets)
        Get-ChildItem -LiteralPath $AssetsPath -File | Where-Object { $_.Extension -match '^\.(png|jpg|jpeg|ico)$' } | Copy-Item -Destination $assets
    }

    Copy-File 'build\Intune-files-README.txt' $intune
    Rename-Item -LiteralPath (Join-Path $intune 'Intune-files-README.txt') -NewName 'README.txt'
    Copy-File 'policies\Intune-RebootManager.admx' (Join-Path $intune 'ADMX')
    foreach ($language in 'en-US', 'pt-BR') { Copy-File "policies\$language\Intune-RebootManager.adml" (Join-Path $intune "ADMX\$language") }
    Copy-File 'scripts\Compliance\*' (Join-Path $intune 'Compliance')
    Copy-File 'scripts\Remediations\*.ps1' (Join-Path $intune 'Remediations')
    $detect = [IO.File]::ReadAllText((Join-Path $repo 'scripts\Install\Detect.ps1')) -replace "(?<=\`$ExpectedVersion = ')[0-9.]+", $number
    [void][IO.Directory]::CreateDirectory((Join-Path $intune 'Win32-app'))
    [IO.File]::WriteAllText((Join-Path $intune 'Win32-app\Detect.ps1'), $detect, (New-Object Text.UTF8Encoding $true)) # Microsoft recommends the byte order mark

    if ($SigningCertificateThumbprint) {
        $certificate = Get-ChildItem -Path Cert:\CurrentUser\My, Cert:\LocalMachine\My | Where-Object { $_.Thumbprint -eq $SigningCertificateThumbprint -and $_.HasPrivateKey } | Select-Object -First 1
        if (-not $certificate) { throw ('Certificate {0} with a private key was not found in the certificate store.' -f $SigningCertificateThumbprint) }
        $signing = @{ Certificate = $certificate; HashAlgorithm = 'SHA256'; IncludeChain = 'NotRoot' }
        if ($TimestampServer) { $signing.TimestampServer = $TimestampServer }
        $ours = @(Get-ChildItem -LiteralPath $package, $intune -Recurse -File | Where-Object { $_.Name -match '\.psm?1$|^RebootManager\..+\.(exe|dll)$' })
        foreach ($file in $ours) {
            $signature = Set-AuthenticodeSignature -FilePath $file.FullName @signing
            if (-not $signature.SignerCertificate) { throw ('{0} could not be signed: {1}' -f $file.Name, $signature.StatusMessage) }
        }
        Write-Host ('Signed {0} files with {1}.' -f $ours.Count, $certificate.Subject)
    }

    # Install.ps1 refuses a package that does not match this list. Branding images are not in it, so they can be added later.
    $files = @(Get-ChildItem -LiteralPath $package -Recurse -File | Where-Object { $_.DirectoryName -ne (Join-Path $package 'Assets') } | Sort-Object FullName |
            ForEach-Object { [ordered]@{ path = $_.FullName.Substring($package.Length + 1); size = $_.Length; sha256 = Get-Sha256 $_.FullName } })
    $commit = [string](& git -C $repo rev-parse HEAD)
    $manifest = [ordered]@{ product = 'Jornada 365 Reboot Manager'; version = $number; builtUtc = (Get-Date).ToUniversalTime().ToString('o'); commit = $commit; files = $files }
    [IO.File]::WriteAllText((Join-Path $package 'manifest.json'), ($manifest | ConvertTo-Json -Depth 4), $utf8)

    Compress-Folder $package (Join-Path $release "Intune-RebootManager-$number-Package.zip")
    Compress-Folder $intune (Join-Path $release "Intune-RebootManager-$number-Intune-files.zip")
    if ($IntuneWinAppUtilPath) {
        & $IntuneWinAppUtilPath -c $package -s 'Install.ps1' -o $release -q
        if ($LASTEXITCODE -ne 0) { throw ('IntuneWinAppUtil.exe failed with exit code {0}.' -f $LASTEXITCODE) }
        Rename-Item -LiteralPath (Join-Path $release 'Install.intunewin') -NewName "Intune-RebootManager-$number.intunewin"
    }
    else { Write-Host 'No .intunewin file: pass -IntuneWinAppUtilPath to create it.' }
    $sums = Get-ChildItem -LiteralPath $release -File | ForEach-Object { '{0}  {1}' -f (Get-Sha256 $_.FullName), $_.Name }
    [IO.File]::WriteAllText((Join-Path $release 'SHA256SUMS.txt'), (($sums -join "`n") + "`n"), $utf8)

    Write-Host ('Version {0}, {1} files in the package:' -f $number, $files.Count)
    Get-ChildItem -LiteralPath $release -File | ForEach-Object { Write-Host ('  {0,8:N0} KB  {1}' -f [Math]::Ceiling($_.Length / 1KB), $_.FullName) }
    exit 0
}
catch {
    Write-Error $_.Exception.Message -ErrorAction Continue
    exit 1
}
