<#
.SYNOPSIS
    Intune Win32 app detection script for Jornada 365 Reboot Manager.
.DESCRIPTION
    Detected when no setup is unfinished, the service points to the installed program and is not disabled, and the three programs have at
    least $ExpectedVersion. Intune takes "exit 0 with text on STDOUT" as detected and anything else as not detected. Nothing is written
    to STDERR and nothing is changed.
    Build-IntunePackage.ps1 writes the version of the package into $ExpectedVersion.
.NOTES
    Windows PowerShell 5.1, SYSTEM. Works in 32-bit and 64-bit PowerShell and in the Constrained Language Mode. Standalone file.
#>
$ExpectedVersion = '2.0.0'

$ErrorActionPreference = 'Stop'
try {
    $folder = Join-Path $env:ProgramW6432 'Jornada365\RebootManager' # not ProgramFiles: in a 32-bit process that is Program Files (x86)
    if (Test-Path -LiteralPath ($folder + '.undo')) { exit 0 } # until its last step, a setup can still go back
    $service = Get-ItemProperty -LiteralPath 'HKLM:\SYSTEM\CurrentControlSet\Services\J365RebootManager'
    if ($service.Start -eq 4 -or $service.ImagePath -notlike ('*' + $folder + '\RebootManager.Service.exe*')) { exit 0 } # 4: disabled
    foreach ($name in 'RebootManager.UI.exe', 'RebootManager.Diagnostics.exe', 'RebootManager.Service.exe') {
        $info = (Get-Item -LiteralPath (Join-Path $folder $name)).VersionInfo
        $version = [version]('{0}.{1}.{2}' -f $info.FileMajorPart, $info.FileMinorPart, $info.FileBuildPart)
        if ($version -lt [version]$ExpectedVersion) { exit 0 }
    }
    Write-Output ('Jornada 365 Reboot Manager {0} detected.' -f $version)
}
catch { $null = $_ } # service or program missing: not detected
exit 0
