#Requires -Version 5.1

<#
.SYNOPSIS
    Runs the tests of the scripts, of the package and of the installed product in Windows PowerShell 5.1, the version that Intune uses.
.DESCRIPTION
    Pester and PSScriptAnalyzer are saved in fixed versions in the temporary folder; nothing is installed on the computer.
.PARAMETER Suite
    Scripts   Pester tests of scripts, modules and, after a build, of the package (default).
    Analyzer  PSScriptAnalyzer for scripts, build and tools. Every finding is a failure.
    E2E       Installs, breaks, repairs and removes the real product. Elevated, and only on a disposable computer.
.EXAMPLE
    .\tests\Invoke-ScriptTests.ps1 -Suite Analyzer
.NOTES
    Exit codes: 0 success, otherwise the number of failures (1 for the analyzer).
#>
[CmdletBinding()]
param([ValidateSet('Scripts', 'Analyzer', 'E2E')][string]$Suite = 'Scripts')

$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$modules = Join-Path ([IO.Path]::GetTempPath()) 'rm-test-modules'
$results = Join-Path $repo 'out\test-results'
[void][IO.Directory]::CreateDirectory($modules)
[void][IO.Directory]::CreateDirectory($results)

$name, $version = 'Pester', '5.7.1'
if ($Suite -eq 'Analyzer') { $name, $version = 'PSScriptAnalyzer', '1.25.0' }
$module = Join-Path $modules "$name\$version\$name.psd1"
if (-not (Test-Path -LiteralPath $module)) {
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    if (-not (Get-PackageProvider -ListAvailable -Name NuGet -ErrorAction SilentlyContinue)) { Install-PackageProvider -Name NuGet -Scope CurrentUser -Force | Out-Null }
    Save-Module -Name $name -RequiredVersion $version -Path $modules -Force
}
Import-Module $module

if ($Suite -eq 'Analyzer') {
    $findings = @('scripts', 'build', 'tools' | ForEach-Object { Invoke-ScriptAnalyzer -Path (Join-Path $repo $_) -Recurse -Settings (Join-Path $repo 'PSScriptAnalyzerSettings.psd1') })
    foreach ($f in $findings) { Write-Host ('{0} {1} {2}:{3} {4}' -f $f.Severity, $f.RuleName, $f.ScriptPath, $f.Line, $f.Message) }
    Write-Host ('PSScriptAnalyzer: {0} findings' -f $findings.Count)
    exit [int]($findings.Count -gt 0)
}

$folder = 'Pester'
if ($Suite -eq 'E2E') { $folder = 'E2E' }
$configuration = New-PesterConfiguration
$configuration.Run.Path = Join-Path $PSScriptRoot $folder
$configuration.Run.PassThru = $true
$configuration.TestResult.Enabled = $true
$configuration.TestResult.OutputPath = Join-Path $results "$folder.xml"
$configuration.Output.Verbosity = 'Detailed'
$run = Invoke-Pester -Configuration $configuration
if ($env:GITHUB_ACTIONS -eq 'true') {
    # Shown on the page of the run, also to people who are not signed in to GitHub.
    $clean = { param($Text) $Text -replace '%', '%25' -replace "`r", '' -replace "`n", '%0A' }
    foreach ($test in $run.Failed) {
        Write-Host ('::error title={0}::{1}' -f ((& $clean $test.ExpandedName) -replace '[:,]', ' '), (& $clean (($test.ErrorRecord | ForEach-Object { $_.Exception.Message }) -join "`n")))
    }
    Write-Host ('::notice title={0} on {1}::{2} passed, {3} failed, {4} skipped in {5:N0} s' -f $Suite, [Environment]::OSVersion.VersionString, $run.PassedCount, $run.FailedCount, $run.SkippedCount, $run.Duration.TotalSeconds)
}
exit [Math]::Min(255, $run.FailedCount + $run.FailedBlocksCount + $run.FailedContainersCount)
