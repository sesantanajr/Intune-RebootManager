<#
.SYNOPSIS
    Intune Win32 app detection script for Jornada 365 Reboot Manager.
.DESCRIPTION
    Detected when the service exists, the binaries are present and the installed version is equal to or newer than
    $ExpectedVersion. Intune treats "exit 0 with text on STDOUT" as detected; anything else (no output) as not detected.
    Nothing is written to STDERR. Build-IntunePackage.ps1 stamps $ExpectedVersion with the package version.
.NOTES
    Windows PowerShell 5.1, runs as SYSTEM (64-bit recommended: "Run script as 32-bit process" = No). Standalone file.
#>
$ExpectedVersion = '1.0.0'

$ErrorActionPreference = 'SilentlyContinue'
try {
    $programFiles = $env:ProgramW6432
    if ([string]::IsNullOrEmpty($programFiles)) { $programFiles = $env:ProgramFiles }
    $installDir = Join-Path $programFiles 'Jornada365\RebootManager'
    $service = Get-Service -Name 'J365RebootManager' -ErrorAction SilentlyContinue
    $exe = Join-Path $installDir 'RebootManager.Service.exe'
    $agent = Join-Path $installDir 'RebootManager.UI.exe'
    if ($null -eq $service -or -not (Test-Path -LiteralPath $exe) -or -not (Test-Path -LiteralPath $agent)) { exit 0 }

    $key = 'Registry::HKEY_LOCAL_MACHINE\SOFTWARE\Jornada365\RebootManager'
    if (-not (Test-Path -LiteralPath $key)) { exit 0 }
    $installed = (Get-ItemProperty -LiteralPath $key -ErrorAction SilentlyContinue).Version
    $installedVersion = $null
    $expected = $null
    if (-not [Version]::TryParse([string]$installed, [ref]$installedVersion)) { exit 0 }
    if (-not [Version]::TryParse($ExpectedVersion, [ref]$expected)) { exit 0 }
    if ($installedVersion -ge $expected) {
        Write-Output ('Jornada 365 Reboot Manager {0} detected.' -f $installedVersion)
    }
    exit 0
}
catch {
    exit 0
}
