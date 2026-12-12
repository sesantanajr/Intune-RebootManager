#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.5.0' }
# Functional tests that need Windows but no administrator rights and no installation. Nothing here restarts the computer.

BeforeAll {
    $repo = Resolve-Path (Join-Path $PSScriptRoot '..\..')
    Import-Module (Join-Path $repo 'scripts\Common\RebootManager.Common.psm1') -Force
    $ps = (Get-Process -Id $PID).Path
}

Describe 'RebootManager.Common' {
    It 'anonymizes computer, domain, users, e-mail, IPv4 and SIDs' {
        $text = "PC $env:COMPUTERNAME user maria.silva mail maria@contoso.com ip 10.1.2.3 sid S-1-5-21-111-222-333-1001"
        $out = ConvertTo-RmAnonymizedText -Text $text -UserNames @('maria.silva')
        $out | Should -Not -Match ([regex]::Escape($env:COMPUTERNAME))
        $out | Should -Not -Match 'maria'
        $out | Should -Match '<computer>'
        $out | Should -Match '<email>'
        $out | Should -Match '<ipv4>'
        $out | Should -Match '<user-sid>'
    }

    It 'writes CMTrace lines' {
        $dir = Join-Path $TestDrive 'logs'
        New-Item -ItemType Directory -Path $dir | Out-Null
        InModuleScope RebootManager.Common -Parameters @{ Dir = $dir } {
            param($Dir)
            $script:RmLogFile = Join-Path $Dir 'J365-RebootManager-Test.log'
            $script:RmComponent = 'Test'
            Write-RmLog -Message 'hello' -Level Warning
            $line = Get-Content $script:RmLogFile -Raw
            $line | Should -Match '^<!\[LOG\[hello\]LOG\]!><time="\d\d:\d\d:\d\d\.\d{3}[+-]\d{3}" date="\d\d-\d\d-\d{4}" component="Test" context="" type="2"'
        }
    }

    It 'accepts a package whose files match the manifest and rejects tampering and traversal' {
        $pkg = Join-Path $TestDrive 'pkg'
        New-Item -ItemType Directory -Path (Join-Path $pkg 'bin') -Force | Out-Null
        Set-Content -Path (Join-Path $pkg 'bin\a.txt') -Value 'abc' -Encoding ASCII
        $hash = (Get-FileHash (Join-Path $pkg 'bin\a.txt') -Algorithm SHA256).Hash.ToLowerInvariant()
        @{ version = '1.0.0'; files = @(@{ path = 'bin\a.txt'; sha256 = $hash }) } | ConvertTo-Json -Depth 3 | Set-Content (Join-Path $pkg 'manifest.json')
        (Test-RmPackageManifest -PackageRoot $pkg).version | Should -Be '1.0.0'

        Set-Content -Path (Join-Path $pkg 'bin\a.txt') -Value 'tampered' -Encoding ASCII
        { Test-RmPackageManifest -PackageRoot $pkg } | Should -Throw '*Checksum mismatch*'

        @{ version = '1.0.0'; files = @(@{ path = '..\evil.txt'; sha256 = $hash }) } | ConvertTo-Json -Depth 3 | Set-Content (Join-Path $pkg 'manifest.json')
        { Test-RmPackageManifest -PackageRoot $pkg } | Should -Throw '*Invalid path*'
    }
}

Describe 'Intune scripts on a computer without the product' -Tag 'NotInstalled' {
    BeforeAll {
        $installed = Test-Path 'HKLM:\SOFTWARE\Jornada365\RebootManager'
    }

    It 'Detect.ps1 writes nothing and exits 0 when not installed' -Skip:$installed {
        $out = & $ps -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repo 'scripts\Install\Detect.ps1') 2>&1
        $LASTEXITCODE | Should -Be 0
        $out | Should -BeNullOrEmpty
    }

    It 'Discovery-RebootCompliance.ps1 returns one line of JSON with the settings used by RebootCompliance.json' {
        $out = & $ps -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repo 'scripts\Compliance\Discovery-RebootCompliance.ps1')
        @($out).Count | Should -Be 1
        $json = $out | ConvertFrom-Json
        $rules = (Get-Content (Join-Path $repo 'scripts\Compliance\RebootCompliance.json') -Raw | ConvertFrom-Json).Rules
        foreach ($rule in $rules) {
            $json.PSObject.Properties.Name | Should -Contain $rule.SettingName
            $json.($rule.SettingName) | Should -BeOfType ([bool])
            $rule.RemediationStrings.Language | Should -Contain 'en_US'
        }
        $json.RebootManagerInstalled | Should -Be $installed
    }

    It 'Detect-RebootCompliance.ps1 prints one line and exits 0 or 1' {
        $out = & $ps -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repo 'scripts\Remediations\Detect-RebootCompliance.ps1')
        $LASTEXITCODE | Should -BeIn @(0, 1)
        @($out).Count | Should -Be 1
        $out.Length | Should -BeLessOrEqual 2048
    }

    It 'Detect-RebootManagerHealth.ps1 reports the missing product as an issue' -Skip:$installed {
        $out = & $ps -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repo 'scripts\Remediations\Detect-RebootManagerHealth.ps1')
        $LASTEXITCODE | Should -Be 1
        $out | Should -Match 'service not installed'
    }
}
