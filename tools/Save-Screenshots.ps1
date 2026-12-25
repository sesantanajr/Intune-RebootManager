#Requires -Version 5.1

<#
.SYNOPSIS
    Saves pictures of the reminder window with sample data: every stage, in both languages and themes.
.PARAMETER ProgramFolder
    Folder with RebootManager.UI.exe. Default: out\bin, after build\Build.ps1.
.PARAMETER OutputFolder
    Default: docs\images\ui, the pictures of the documentation.
.NOTES
    Shows no reminder and restarts nothing. Exit codes: 0 success, 1 failure.
#>
[CmdletBinding()]
param([string]$ProgramFolder, [string]$OutputFolder)

$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
if (-not $ProgramFolder) { $ProgramFolder = Join-Path $repo 'out\bin' }
if (-not $OutputFolder) { $OutputFolder = Join-Path $repo 'docs\images\ui' }
$program = Join-Path (Resolve-Path $ProgramFolder).ProviderPath 'RebootManager.UI.exe'
$folder = (New-Item -ItemType Directory $OutputFolder -Force).FullName
foreach ($language in 'en-US', 'pt-BR') {
    foreach ($theme in 'Light', 'Dark') {
        foreach ($stage in 'Normal', 'Warning', 'Critical', 'FinalCountdown', 'Scheduled') {
            $file = Join-Path $folder ('{0}-{1}-{2}.png' -f $language, $stage, $theme.ToLowerInvariant())
            Remove-Item -LiteralPath $file -ErrorAction SilentlyContinue
            $process = Start-Process $program -ArgumentList '--preview', $stage, '--lang', $language, '--theme', $theme, '--screenshot', ('"{0}"' -f $file) -Wait -PassThru
            if ($process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $file)) { Write-Host ('Failed: {0}' -f $file); exit 1 }
            Write-Host ('{0,7:N0} bytes  {1}' -f (Get-Item -LiteralPath $file).Length, $file)
        }
    }
}
exit 0
