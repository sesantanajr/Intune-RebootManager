#Requires -Version 5.1

<#
.SYNOPSIS
    Tests and compiles Jornada 365 Reboot Manager into out\bin.
.DESCRIPTION
    Runs the unit tests and compiles service, agent and diagnostics tool for .NET Framework 4.7.2 or later, which is part of Windows.
    One build serves x64 and ARM64. Requires the .NET SDK of global.json on Windows.
.PARAMETER SkipTests
    Does not run the unit tests.
.PARAMETER Version
    Overrides RmVersion of Directory.Build.props (x.y.z).
.PARAMETER OutputRoot
    Output folder instead of out.
.EXAMPLE
    .\build\Build.ps1
.NOTES
    Then run Build-IntunePackage.ps1. Exit codes: 0 success, 1 failure.
#>
[CmdletBinding()]
param(
    [switch]$SkipTests,
    [ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [string]$OutputRoot
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = Split-Path $PSScriptRoot -Parent
if (-not $OutputRoot) { $OutputRoot = Join-Path $repo 'out' }

function Invoke-Dotnet([string[]]$Arguments) {
    Write-Host ('dotnet {0}' -f ($Arguments -join ' '))
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw ('dotnet {0} failed with exit code {1}.' -f $Arguments[0], $LASTEXITCODE) }
}

# Shown on the page of a GitHub run, also to people who are not signed in.
function Write-TestSummary([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return } # the tests did not even start
    $run = ([xml](Get-Content -LiteralPath $Path -Raw -Encoding UTF8)).TestRun
    foreach ($test in @($run.Results.UnitTestResult | Where-Object { $_.outcome -eq 'Failed' })) {
        $message = $test.Output.ErrorInfo.Message -replace '%', '%25' -replace "`r", '' -replace "`n", '%0A'
        Write-Host ('::error title={0}::{1}' -f ($test.testName -replace '[:,]', ' '), $message)
    }
    Write-Host ('::notice title=Unit tests::{0} passed, {1} failed' -f $run.ResultSummary.Counters.passed, $run.ResultSummary.Counters.failed)
}

try {
    if (-not $SkipTests) {
        $results = Join-Path $OutputRoot 'test-results'
        try { Invoke-Dotnet @('test', (Join-Path $repo 'tests\RebootManager.Core.Tests'), '-c', 'Release', '--logger', 'trx;LogFileName=unit-tests.trx', '--results-directory', $results) }
        finally { if ($env:GITHUB_ACTIONS -eq 'true') { Write-TestSummary (Join-Path $results 'unit-tests.trx') } }
    }
    $bin = Join-Path $OutputRoot 'bin'
    if (Test-Path -LiteralPath $bin) { Remove-Item -LiteralPath $bin -Recurse -Force }
    foreach ($project in 'RebootManager.Service', 'RebootManager.Diagnostics', 'RebootManager.UI') {
        $arguments = @('publish', (Join-Path $repo "src\$project"), '-c', 'Release', '-o', $bin, '-p:DebugType=none', '-p:GenerateDocumentationFile=false')
        if ($Version) { $arguments += "-p:RmVersion=$Version" }
        Invoke-Dotnet $arguments
    }
    $files = Get-ChildItem -LiteralPath $bin -Recurse -File
    Write-Host ('{0}: {1} files, {2:N1} MB' -f $bin, @($files).Count, (($files | Measure-Object -Property Length -Sum).Sum / 1MB))
    exit 0
}
catch {
    Write-Error $_.Exception.Message -ErrorAction Continue
    exit 1
}
