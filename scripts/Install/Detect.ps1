<#
.SYNOPSIS
    Intune Win32 app detection script for Jornada 365 Reboot Manager.
.DESCRIPTION
    Detected when the service exists and points to the installed program, the three programs have at least $ExpectedVersion, and the
    setup recorded that version (it does so only when everything else is in place). Intune takes "exit 0 with text on STDOUT" as
    detected and anything else as not detected. Nothing is written to STDERR and nothing is changed.
    Build-IntunePackage.ps1 writes the version of the package into $ExpectedVersion.
.NOTES
    Windows PowerShell 5.1, SYSTEM. Works in 32-bit and 64-bit PowerShell. Standalone file.
#>
$ExpectedVersion = '2.0.0'

$ErrorActionPreference = 'Stop'
try {
    $expected = [version]$ExpectedVersion
    # The 64-bit view on purpose: a 32-bit process would be sent to WOW6432Node and to Program Files (x86).
    $registry = [Microsoft.Win32.RegistryKey]::OpenBaseKey('LocalMachine', 'Registry64')
    $product = $registry.OpenSubKey('SOFTWARE\Jornada365\RebootManager')
    $service = $registry.OpenSubKey('SYSTEM\CurrentControlSet\Services\J365RebootManager')
    if ($null -eq $product -or $null -eq $service) { exit 0 }
    if ([version]$product.GetValue('Version') -lt $expected) { exit 0 }

    $folder = Join-Path $env:ProgramW6432 'Jornada365\RebootManager'
    if ([string]$service.GetValue('ImagePath') -notlike ('*' + $folder + '\RebootManager.Service.exe*')) { exit 0 }
    foreach ($name in 'RebootManager.Service.exe', 'RebootManager.UI.exe', 'RebootManager.Diagnostics.exe') {
        $info = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $folder $name)) # fails when the file is missing
        if ((New-Object version $info.FileMajorPart, $info.FileMinorPart, $info.FileBuildPart) -lt $expected) { exit 0 }
    }
    Write-Output ('Jornada 365 Reboot Manager {0} detected.' -f $product.GetValue('Version'))
}
catch { $null = $_ } # not detected
exit 0
