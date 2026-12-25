#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.5.0' }
# Checks what build\Build.ps1 and build\Build-IntunePackage.ps1 produced in the out folder. Skipped when nothing was built.

BeforeDiscovery {
    $script:Built = Test-Path (Join-Path $PSScriptRoot '..\..\out\package\manifest.json')
}

Describe 'Package' -Skip:(-not $Built) {
    BeforeAll {
        $repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
        $package = Join-Path $repo 'out\package'
        $intune = Join-Path $repo 'out\intune'
        $release = Join-Path $repo 'out\release'
        $manifest = Get-Content (Join-Path $package 'manifest.json') -Raw | ConvertFrom-Json
        $version = [regex]::Match([IO.File]::ReadAllText((Join-Path $repo 'Directory.Build.props')), '<RmVersion>([^<]+)<').Groups[1].Value
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        function Get-RelativePath([string]$Root) {
            Get-ChildItem -LiteralPath $Root -Recurse -File | ForEach-Object { $_.FullName.Substring($Root.Length + 1) } | Sort-Object
        }
        function Get-ZipName([string]$Name) {
            $zip = [IO.Compression.ZipFile]::OpenRead((Join-Path $release ($Name -f $version)))
            try { $zip.Entries | ForEach-Object { $_.FullName } | Sort-Object } finally { $zip.Dispose() }
        }
    }

    It 'lists every file with its checksum' {
        $manifest.version | Should -Be $version
        ($manifest.files.path | Sort-Object) -join '|' | Should -Be ((Get-RelativePath $package | Where-Object { $_ -ne 'manifest.json' }) -join '|')
        Import-Module (Join-Path $package 'Scripts\RebootManager.Setup.psm1') -Force
        try { { Test-RmPackageManifest -PackageRoot $package 6>$null } | Should -Not -Throw }
        finally { Get-Module RebootManager.* | Remove-Module -Force } # the other tests use the modules of the repository
    }

    It 'has the programs in the version of the repository, without a runtime and without debugging files' {
        foreach ($name in 'Service', 'UI', 'Diagnostics') {
            $file = Join-Path $package "bin\RebootManager.$name.exe"
            (Get-Item $file).VersionInfo.FileVersion | Should -Be "$version.0"
            Test-Path "$file.config" | Should -BeTrue
        }
        Get-RelativePath $package | Where-Object { $_ -match '\.(pdb|xml|runtimeconfig\.json|deps\.json)$|coreclr|hostfxr' } | Should -BeNullOrEmpty
        (Get-ChildItem $package -Recurse -File | Measure-Object Length -Sum).Sum | Should -BeLessThan 5MB
    }

    It 'can check itself: Install.ps1 -WhatIf changes nothing and accepts the package' {
        $out = & "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File (Join-Path $package 'Install.ps1') -WhatIf
        $LASTEXITCODE | Should -Be 0
        $out -join "`n" | Should -Match "Package verified: version $([regex]::Escape($version))"
        $out -join "`n" | Should -Match 'meets the requirements'
    }

    It 'comes with everything that the Intune admin center asks for' {
        $expected = @(
            'ADMX\en-US\Intune-RebootManager.adml', 'ADMX\Intune-RebootManager.admx', 'ADMX\pt-BR\Intune-RebootManager.adml', 'Compliance\Discovery-RebootCompliance.ps1'
            'Compliance\RebootCompliance.json', 'README.txt', 'Remediations\Detect-RebootCompliance.ps1', 'Remediations\Detect-RebootManagerHealth.ps1'
            'Remediations\Remediate-RebootCompliance.ps1', 'Remediations\Remediate-RebootManagerHealth.ps1', 'Win32-app\Detect.ps1'
        )
        (Get-RelativePath $intune) -join '|' | Should -Be (($expected | Sort-Object) -join '|')
        [IO.File]::ReadAllText((Join-Path $intune 'Win32-app\Detect.ps1')) | Should -Match ([regex]::Escape("`$ExpectedVersion = '$version'"))
    }

    It 'gives ZIP files that open everywhere: names with forward slashes' {
        (Get-ZipName 'Intune-RebootManager-{0}-Intune-files.zip') -join '|' | Should -Be (((Get-RelativePath $intune) -replace '\\', '/') -join '|')
        (Get-ZipName 'Intune-RebootManager-{0}-Package.zip') -join '|' | Should -Be (((Get-RelativePath $package) -replace '\\', '/') -join '|')
    }

    It 'has the checksums of the release files' {
        $lines = [IO.File]::ReadAllLines((Join-Path $release 'SHA256SUMS.txt'))
        $files = Get-ChildItem $release -File | Where-Object { $_.Name -ne 'SHA256SUMS.txt' }
        $lines.Count | Should -Be @($files).Count
        foreach ($file in $files) { $lines | Should -Contain ('{0}  {1}' -f (Get-FileHash $file.FullName).Hash.ToLowerInvariant(), $file.Name) }
    }
}
