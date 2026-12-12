#Requires -Version 5.1
<#
.SYNOPSIS
    Builds, tests and publishes Jornada 365 Reboot Manager (self-contained, no runtime prerequisite on the endpoint).
.DESCRIPTION
    Runs the unit tests, then publishes the service, the user agent and the diagnostics tool self-contained into one folder per
    runtime: out\<rid>\bin. Requires the .NET SDK from global.json on a Windows build machine.
.PARAMETER Runtime
    win-x64 and/or win-arm64.
.PARAMETER SkipTests
    Skips dotnet test.
.PARAMETER Version
    Overrides RmVersion from Directory.Build.props (x.y.z).
.EXAMPLE
    .\build\Build.ps1
.EXAMPLE
    .\build\Build.ps1 -Runtime win-x64,win-arm64
.NOTES
    Exit codes: 0 success, 1 failure.
#>
[CmdletBinding()]
param(
    [ValidateSet('win-x64', 'win-arm64')][string[]]$Runtime = @('win-x64'),
    [ValidateSet('Release', 'Debug')][string]$Configuration = 'Release',
    [switch]$SkipTests,
    [ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [string]$OutputRoot
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = Split-Path $PSScriptRoot -Parent
if (-not $OutputRoot) { $OutputRoot = Join-Path $repo 'out' }

function Invoke-Dotnet {
    param([string[]]$Arguments)
    Write-Host ('dotnet {0}' -f ($Arguments -join ' '))
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw ('dotnet {0} failed with exit code {1}.' -f $Arguments[0], $LASTEXITCODE) }
}

$versionArg = @()
if ($Version) { $versionArg = @(('-p:RmVersion={0}' -f $Version)) }

try {
    if (-not $SkipTests) {
        Invoke-Dotnet -Arguments @('test', (Join-Path $repo 'tests\RebootManager.Core.Tests\RebootManager.Core.Tests.csproj'), '-c', $Configuration, '--logger', 'trx;LogFileName=unit-tests.trx', '--results-directory', (Join-Path $OutputRoot 'test-results'))
    }
    foreach ($rid in $Runtime) {
        $bin = Join-Path $OutputRoot ('{0}\bin' -f $rid)
        if (Test-Path -LiteralPath $bin) { Remove-Item -LiteralPath $bin -Recurse -Force }
        # The agent (WPF) is published last: its runtime is a superset of the others and the shared files are identical.
        foreach ($project in @('RebootManager.Service', 'RebootManager.Diagnostics', 'RebootManager.UI')) {
            $csproj = Join-Path $repo ('src\{0}\{0}.csproj' -f $project)
            Invoke-Dotnet -Arguments (@('publish', $csproj, '-c', $Configuration, '-r', $rid, '--self-contained', 'true', '-o', $bin,
                '-p:PublishSingleFile=false', '-p:DebugType=none', '-p:GenerateDocumentationFile=false') + $versionArg)
        }
        foreach ($exe in @('RebootManager.Service.exe', 'RebootManager.UI.exe', 'RebootManager.Diagnostics.exe')) {
            if (-not (Test-Path -LiteralPath (Join-Path $bin $exe))) { throw ('Publish output is missing {0}.' -f $exe) }
        }
        $size = (Get-ChildItem -LiteralPath $bin -Recurse -File | Measure-Object -Property Length -Sum).Sum
        Write-Host ('Published {0}: {1} ({2:N1} MB)' -f $rid, $bin, ($size / 1MB))
    }
    exit 0
}
catch {
    Write-Error $_.Exception.Message -ErrorAction Continue
    exit 1
}
