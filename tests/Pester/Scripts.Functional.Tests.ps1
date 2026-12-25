#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.5.0' }
# Functional tests that need Windows but no administrator rights and no installation. Nothing here restarts the computer.

BeforeAll {
    $repo = Resolve-Path (Join-Path $PSScriptRoot '..\..')
    Import-Module (Join-Path $repo 'scripts\Common\RebootManager.Common.psm1') -Force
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

    It 'anonymizes names of the same length' {
        $twin = ('x' * ($env:COMPUTERNAME.Length - 1)) + 'q'
        $out = ConvertTo-RmAnonymizedText -Text "$env:COMPUTERNAME $twin S-1-12-1-1111-2222-3333-4444" -UserNames @($twin)
        $out | Should -Be '<computer> <user> <user-sid>'
    }

    It 'keeps lines until the log can be written' {
        InModuleScope RebootManager.Common -Parameters @{ File = (Join-Path $TestDrive 'late.log') } {
            param($File)
            $script:RmPending = ''
            $script:RmEcho = $false
            $script:RmLogFile = $null
            Write-RmLog 'before the log exists'
            $script:RmLogFile = $File
            $hold = [IO.File]::Open($File, 'Create', 'Write', 'None')
            Write-RmLog 'while it is locked'
            $hold.Dispose()
            Write-RmLog 'afterwards'
            (Get-Content $File | ForEach-Object { ($_ -split '\]LOG\]!')[0] -replace '^<!\[LOG\[' }) -join '; ' | Should -Be 'before the log exists; while it is locked; afterwards'
        }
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
}

Describe 'A script that needs the 64-bit Windows PowerShell' {
    BeforeAll {
        $child = Join-Path $TestDrive 'child script.ps1'
        Set-Content -LiteralPath $child -Value @"
param([switch]`$Flag, [switch]`$Other, [string]`$Text)
Import-Module '$repo\scripts\Common\RebootManager.Common.psm1'
`$exe, `$arguments = Get-RmRelaunchCommand -ScriptPath `$PSCommandPath -Parameters `$PSBoundParameters -WindowsPowerShell
if (`$exe) { & `$exe @arguments; exit `$LASTEXITCODE }
'{0}-bit {1} {2} {3} {4}' -f ([IntPtr]::Size * 8), `$PSVersionTable.PSEdition, `$Flag, `$Other, `$Text
exit 7
"@
        $hosts = @{ '32-bit' = "$env:SystemRoot\SysWOW64\WindowsPowerShell\v1.0\powershell.exe"; '64-bit' = "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe"; 'PowerShell 7' = '' }
        $pwsh = Get-Command pwsh.exe -ErrorAction SilentlyContinue
        if ($pwsh) { $hosts['PowerShell 7'] = $pwsh.Source }
    }

    It 'gets there from <_> with its parameters, and returns output and exit code' -ForEach '32-bit', '64-bit', 'PowerShell 7' {
        if (-not $hosts[$_]) { Set-ItResult -Skipped -Because 'PowerShell 7 is not installed'; return }
        $out = & $hosts[$_] -NoProfile -ExecutionPolicy Bypass -File $child -Flag -Text 'two words'
        $LASTEXITCODE | Should -Be 7
        $out | Should -Be '64-bit Desktop True False two words'
    }

    It 'keeps a path with spaces and a backslash at the end in one piece' {
        InModuleScope RebootManager.Common {
            Mock Test-RmOtherPowerShellNeeded { $true }
            $exe, $arguments = Get-RmRelaunchCommand -ScriptPath 'C:\x y.ps1' -Parameters @{ Folder = 'C:\two words\'; No = [switch]$false; Yes = [switch]$true; Root = 'C:\' }
            $exe | Should -Exist
            $arguments | Should -Contain 'C:\two words'
            $arguments | Should -Contain 'C:\'
            $arguments | Should -Contain '-Yes'
            $arguments | Should -Not -Contain '-No'
        }
    }
}

Describe 'Scripts for Intune on a computer without the product, in the <Bits>-bit PowerShell' -ForEach @(@{ Bits = 64; Folder = 'System32' }, @{ Bits = 32; Folder = 'SysWOW64' }) {
    BeforeAll {
        $installed = Test-Path 'HKLM:\SOFTWARE\Jornada365\RebootManager'
        $ps = "$env:SystemRoot\$Folder\WindowsPowerShell\v1.0\powershell.exe"
        function Invoke-Script([string]$Path) {
            $lines = @(& $ps -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repo $Path))
            return [pscustomobject]@{ Lines = $lines; Code = $LASTEXITCODE }
        }
    }

    It 'Detect.ps1 writes nothing and exits 0: not detected' {
        if ($installed) { Set-ItResult -Skipped -Because 'the product is installed'; return }
        $r = Invoke-Script 'scripts\Install\Detect.ps1'
        $r.Lines | Should -BeNullOrEmpty
        $r.Code | Should -Be 0
    }

    It 'Discovery-RebootCompliance.ps1 returns one line of JSON' {
        $r = Invoke-Script 'scripts\Compliance\Discovery-RebootCompliance.ps1'
        $r.Lines.Count | Should -Be 1
        ($r.Lines[0] | ConvertFrom-Json).RebootManagerInstalled | Should -Be $installed
    }

    It 'Detect-RebootCompliance.ps1 returns one line that fits in the report' {
        $r = Invoke-Script 'scripts\Remediations\Detect-RebootCompliance.ps1'
        $r.Lines.Count | Should -Be 1
        $r.Lines[0] | Should -Match '^Compliance=(Compliant|WarningPeriod|Overdue); UptimeHours=[\d.]+;'
        $r.Lines[0].Length | Should -BeLessThan 2048
        $r.Code | Should -Be ([int]($r.Lines[0] -like 'Compliance=Overdue*'))
    }

    It 'Detect-RebootManagerHealth.ps1 reports the missing product' {
        if ($installed) { Set-ItResult -Skipped -Because 'the product is installed'; return }
        $r = Invoke-Script 'scripts\Remediations\Detect-RebootManagerHealth.ps1'
        $r.Lines.Count | Should -Be 1
        $r.Lines[0] | Should -Match 'service not installed'
        $r.Code | Should -Be 1
    }
}

Describe 'Get-Status.ps1' {
    It 'describes a computer without the product and exits 2' {
        if (Test-Path 'HKLM:\SOFTWARE\Jornada365\RebootManager') { Set-ItResult -Skipped -Because 'the product is installed'; return }
        $out = & "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repo 'scripts\Tools\Get-Status.ps1') -AsJson
        $LASTEXITCODE | Should -Be 2
        $s = $out | ConvertFrom-Json
        $s.Installed | Should -BeFalse
        $s.ServiceStatus | Should -Be 'Missing'
        $s.Source | Should -BeNullOrEmpty
        $s.OsUptimeHours | Should -BeGreaterThan 0
    }

    It 'prefers the answer of the service to what the registry says' {
        InModuleScope RebootManager.Common {
            Mock Test-Path { $true }
            Mock Get-Service { [pscustomobject]@{ Status = 'Running'; StartType = 'Automatic' } }
            Mock Get-ItemProperty { [pscustomobject]@{ Version = '2.0.0'; State = 'Old'; UptimeHours = '1.5'; PendingUpdateRestart = 1; PolicyValid = 1; LastValidBootUtc = 'registry' } }
            $script:answer = [pscustomobject]@{ ExitCode = 0; Output = '{ "ServiceVersion": "2.0.0", "State": "Warning", "UptimeMs": 450000000, "PolicyValid": false, "LastBootUtc": "service", "SnoozesRemaining": 3 }' }
            Mock Invoke-RmDiagnostics { $script:answer }
            $live = Get-RmStatus
            '{0} {1} {2} {3} {4} {5}' -f $live.Source, $live.State, $live.CycleUptimeHours, $live.PolicyValid, $live.LastValidBootUtc, $live.SnoozesRemaining | Should -Be 'service Warning 125 False service 3'
            $script:answer = [pscustomobject]@{ ExitCode = 2; Output = '' }
            $old = Get-RmStatus
            '{0} {1} {2} {3}' -f $old.Source, $old.State, $old.PendingUpdateRestart, $old.LastValidBootUtc | Should -Be 'registry Old True registry'
            $old.CycleUptimeHours | Should -Be 1.5
        }
    }
}

Describe 'Get-Configuration.ps1' {
    # As administrators and tools start it: a process of its own. PowerShell drops a table that is not finished when a script calls exit.
    It 'writes every configured value in the <Bits>-bit PowerShell' -ForEach @(@{ Bits = 64; System = 'System32' }, @{ Bits = 32; System = 'SysWOW64' }) {
        $folder = Join-Path $TestDrive "configuration $Bits"
        New-Item -ItemType Directory $folder | Out-Null
        Copy-Item (Join-Path $repo 'scripts\Tools\Get-Configuration.ps1') $folder
        $name = 'Software\RebootManagerTest-' + [guid]::NewGuid().ToString('N')
        $module = [IO.File]::ReadAllText((Join-Path $repo 'scripts\Common\RebootManager.Common.psm1')).Replace('HKLM:\SOFTWARE\Policies\Jornada365\RebootManager', "HKCU:\$name")
        [IO.File]::WriteAllText((Join-Path $folder 'RebootManager.Common.psm1'), $module)
        New-Item "HKCU:\$name" -Force | Out-Null
        try {
            Set-ItemProperty "HKCU:\$name" -Name MaximumUptimeHours -Value 168 -Type DWord
            Set-ItemProperty "HKCU:\$name" -Name SnoozeSequence -Value '480,240' -Type String
            $out = & "$env:SystemRoot\$System\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File (Join-Path $folder 'Get-Configuration.ps1') | Out-String
            $LASTEXITCODE | Should -Be 0
        }
        finally { Remove-Item "HKCU:\$name" -Recurse -Force }
        $out | Should -Match 'MaximumUptimeHours +DWord +168'
        $out | Should -Match 'SnoozeSequence +String +480,240'
    }
}

Describe 'Export-Diagnostics.ps1' {
    BeforeAll {
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        Mock Test-RmAdministrator { $true } # reading is enough for this test
        $folder = Join-Path $TestDrive 'support files'
        $zip = & (Join-Path $repo 'scripts\Tools\Export-Diagnostics.ps1') -OutputDirectory $folder
        $code = $LASTEXITCODE
        $content = Join-Path $TestDrive 'content'
        if ($zip) { [IO.Compression.ZipFile]::ExtractToDirectory($zip, $content) }
    }

    It 'returns the path of one ZIP file and leaves nothing else behind' {
        $code | Should -Be 0
        @($zip).Count | Should -Be 1
        $zip | Should -BeLike "$folder\J365-RebootManager-Diagnostics-*.zip"
        Get-ChildItem $env:TEMP -Directory -Filter 'J365RM-*' | Should -BeNullOrEmpty
    }

    It 'contains every part, and none that could not be collected' {
        $names = (Get-ChildItem $content).Name
        foreach ($name in 'status.json', 'policy.txt', 'installation.txt', 'system.txt', 'events-product.txt', 'events-boot.txt') { $names | Should -Contain $name }
        Get-ChildItem $content | Select-String 'Could not be collected' | Should -BeNullOrEmpty
        [IO.File]::ReadAllText("$content\system.txt") | Should -Match 'Windows: .*10\.0\.\d+'
        [IO.File]::ReadAllText("$content\events-boot.txt") | Should -Match 'Kernel-General'
    }

    It 'does not contain the names of the computer and of its users' {
        foreach ($name in @($env:COMPUTERNAME, $env:USERNAME) + @(Get-RmUserNames) | Where-Object { $_.Length -ge 3 } | Select-Object -Unique) {
            @(Get-ChildItem $content | Select-String -SimpleMatch $name).Count | Should -Be 0
        }
    }
}
