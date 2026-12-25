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

# App Control and AppLocker let scripts that they do not trust run in the Constrained Language Mode only.
Describe 'Scripts for Intune, in the <Bits>-bit PowerShell, <Mode>' -ForEach @(
    @{ Bits = 64; Folder = 'System32'; Mode = 'FullLanguage' }, @{ Bits = 32; Folder = 'SysWOW64'; Mode = 'FullLanguage' }
    @{ Bits = 64; Folder = 'System32'; Mode = 'ConstrainedLanguage' }, @{ Bits = 32; Folder = 'SysWOW64'; Mode = 'ConstrainedLanguage' }) {
    BeforeAll {
        $installed = Test-Path 'HKLM:\SOFTWARE\Jornada365\RebootManager'
        $ps = "$env:SystemRoot\$Folder\WindowsPowerShell\v1.0\powershell.exe"
        function Invoke-Script([string]$Path) {
            if (-not [IO.Path]::IsPathRooted($Path)) { $Path = Join-Path $repo $Path }
            $run = "`$ExecutionContext.SessionState.LanguageMode = '$Mode'; & '$Path'; exit `$LASTEXITCODE"
            $lines = @(& $ps -NoProfile -ExecutionPolicy Bypass -Command $run)
            return [pscustomobject]@{ Lines = $lines; Code = $LASTEXITCODE }
        }

        # A copy of a script that reads keys of this test instead of the ones of the product.
        $test = 'Software\RebootManagerTest-' + [guid]::NewGuid().ToString('N')
        function New-TestCopy([string]$Path) {
            $text = [IO.File]::ReadAllText((Join-Path $repo $Path))
            foreach ($pair in @(
                    @('HKLM:\SYSTEM\CurrentControlSet\Services\J365RebootManager', "HKCU:\$test\Service"),
                    @('HKLM\SOFTWARE\Jornada365\RebootManager\Status', "HKCU\$test\Status"),
                    @('HKLM\SOFTWARE\Policies\Jornada365\RebootManager', "HKCU\$test\Policy"))) { $text = $text.Replace($pair[0], $pair[1]) }
            $copy = Join-Path $TestDrive ('copy-' + (Split-Path $Path -Leaf))
            [IO.File]::WriteAllText($copy, $text)
            return $copy
        }
    }

    AfterEach { Remove-Item "HKCU:\$test" -Recurse -Force -ErrorAction SilentlyContinue }

    Context 'on a computer with programs of version 10' {
        BeforeEach {
            $before = $env:ProgramW6432
            $env:ProgramW6432 = Join-Path $TestDrive ([guid]::NewGuid().ToString('N'))
            $program = "$env:ProgramW6432\Jornada365\RebootManager"
            [void](New-Item -ItemType Directory $program)
            foreach ($name in 'Service', 'UI', 'Diagnostics') { Copy-Item "$env:SystemRoot\System32\PING.EXE" "$program\RebootManager.$name.exe" }
            [void](New-Item "HKCU:\$test\Service" -Force)
            Set-ItemProperty "HKCU:\$test\Service" -Name ImagePath -Value ('"{0}\RebootManager.Service.exe"' -f $program)
            Set-ItemProperty "HKCU:\$test\Service" -Name Start -Value 2 -Type DWord
            $detect = New-TestCopy 'scripts\Install\Detect.ps1'
        }

        AfterEach { $env:ProgramW6432 = $before }

        It 'Detect.ps1 detects it, and says which version it found' {
            $r = Invoke-Script $detect
            $r.Lines.Count | Should -Be 1
            $r.Lines[0] | Should -Match '^Jornada 365 Reboot Manager 10\.0\.\d+ detected\.$'
            $r.Code | Should -Be 0
        }

        It 'Detect.ps1 does not detect it when <Why>' -ForEach @(
            @{ Why = 'a setup is running or was interrupted'; Change = { Set-Content "$program.undo" 'x' } }
            @{ Why = 'the service is disabled'; Change = { Set-ItemProperty "HKCU:\$test\Service" -Name Start -Value 4 } }
            @{ Why = 'the service starts something else'; Change = { Set-ItemProperty "HKCU:\$test\Service" -Name ImagePath -Value 'C:\other.exe' } }
            @{ Why = 'there is no service'; Change = { Remove-Item "HKCU:\$test\Service" } }
            @{ Why = 'a program is missing'; Change = { Remove-Item "$program\RebootManager.UI.exe" } }
            @{ Why = 'a newer version is expected'; Change = { [IO.File]::WriteAllText($detect, ([IO.File]::ReadAllText($detect) -replace "ExpectedVersion = '[^']+'", "ExpectedVersion = '10.0.99999'")) } }) {
            . $Change
            $r = Invoke-Script $detect
            $r.Lines | Should -BeNullOrEmpty
            $r.Code | Should -Be 0
        }

        It 'Remediate-RebootManagerHealth.ps1 runs the repair of <Which>' -ForEach @(
            @{ Which = 'the installed version'; Folder = @(''); Note = $false; Expected = 'RebootManager' }
            @{ Which = 'the installed version, although files of another setup are left'; Folder = @('', '.new'); Note = $false; Expected = 'RebootManager' }
            @{ Which = 'the version whose setup was interrupted'; Folder = @('', '.new'); Note = $true; Expected = 'RebootManager.new' }
            @{ Which = 'the version whose first setup was interrupted'; Folder = @('.new'); Note = $true; Expected = 'RebootManager.new' }
            @{ Which = 'the installed version when nothing else is left'; Folder = @(''); Note = $true; Expected = 'RebootManager' }) {
            foreach ($suffix in $Folder) {
                [void](New-Item -ItemType Directory "$program$suffix\Scripts")
                Set-Content "$program$suffix\Scripts\Repair.ps1" '"Repaired by $(Split-Path (Split-Path $PSScriptRoot) -Leaf)"'
            }
            if ($Note) { Set-Content "$program.undo" 'x' }
            $r = Invoke-Script 'scripts\Remediations\Remediate-RebootManagerHealth.ps1'
            $r.Lines | Should -Be "Repair of Reboot Manager ended with code 0: Repaired by $Expected"
            $r.Code | Should -Be 0
        }

        It 'Remediate-RebootManagerHealth.ps1 asks for the Win32 app when there is no repair' {
            $r = Invoke-Script 'scripts\Remediations\Remediate-RebootManagerHealth.ps1'
            $r.Lines | Should -Be 'Reboot Manager is not installed or incomplete: deploy the Win32 app again.'
            $r.Code | Should -Be 1
        }

        It 'Detect-RebootManagerHealth.ps1 reports a setup that was interrupted, but not one that is running' {
            Set-Content "$program.undo" 'x'
            $r = Invoke-Script 'scripts\Remediations\Detect-RebootManagerHealth.ps1'
            $r.Lines | Should -Be 'Reboot Manager has a problem: the last setup was interrupted'
            $r.Code | Should -Be 1
            $handle = [IO.File]::Open("$program.setup", 'Create', 'ReadWrite', 'None')
            try { $r = Invoke-Script 'scripts\Remediations\Detect-RebootManagerHealth.ps1' } finally { $handle.Dispose() }
            $r.Lines | Should -Match 'setup of Reboot Manager is running'
            $r.Code | Should -Be 0
        }
    }

    It 'the compliance scripts go on counting from the last evaluation, against the limit of the policy' {
        $discovery = New-TestCopy 'scripts\Compliance\Discovery-RebootCompliance.ps1'
        $detection = New-TestCopy 'scripts\Remediations\Detect-RebootCompliance.ps1'
        [void](New-Item "HKCU:\$test\Status", "HKCU:\$test\Policy" -Force)
        Set-ItemProperty "HKCU:\$test\Status" -Name LastEvaluationUtc -Value ([datetime]::UtcNow.AddMinutes(-3).ToString('o')) # after the start of Windows
        Set-ItemProperty "HKCU:\$test\Status" -Name UptimeHours -Value '99.25'
        foreach ($case in @(@(120, 'Compliant', 0, $true), @(99, 'Overdue', 1, $false))) {
            $limit, $state, $code, $within = $case
            Set-ItemProperty "HKCU:\$test\Policy" -Name MaximumUptimeHours -Value $limit -Type DWord
            $r = Invoke-Script $detection
            $r.Lines | Should -Match ('^Compliance={0}; UptimeHours=99\.3; estimated, because the service does not answer \(limit {1} h\)$' -f $state, $limit)
            $r.Code | Should -Be $code
            $r = Invoke-Script $discovery
            $answer = $r.Lines | ConvertFrom-Json
            $answer.ComplianceState | Should -Be $state
            $answer.WithinMaximumUptime | Should -Be $within
            $answer.UptimeHours | Should -Be 99.3
        }
    }

    It 'Detect.ps1 writes nothing and exits 0 without the product: not detected' {
        if ($installed) { Set-ItResult -Skipped -Because 'the product is installed'; return }
        $r = Invoke-Script 'scripts\Install\Detect.ps1'
        $r.Lines | Should -BeNullOrEmpty
        $r.Code | Should -Be 0
    }

    It 'Discovery-RebootCompliance.ps1 returns one line of JSON' {
        $r = Invoke-Script 'scripts\Compliance\Discovery-RebootCompliance.ps1'
        $r.Lines.Count | Should -Be 1
        $answer = $r.Lines[0] | ConvertFrom-Json
        $answer.RebootManagerInstalled | Should -Be $installed
        $answer.ComplianceState | Should -BeIn 'Compliant', 'WarningPeriod', 'Overdue'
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

Describe 'Install.ps1, Repair.ps1 and Uninstall.ps1 where App Control or AppLocker does not trust them' {
    It '<_> says so and does nothing' -ForEach 'Install.ps1', 'Repair.ps1', 'Uninstall.ps1' {
        $folder = Join-Path $TestDrive ('package-' + $_)
        [void](New-Item -ItemType Directory "$folder\Scripts")
        Copy-Item (Join-Path $repo "scripts\Install\$_") $folder
        Copy-Item (Join-Path $repo 'scripts\Common\*.psm1') "$folder\Scripts"
        $ErrorActionPreference = 'Continue'
        $run = "`$ExecutionContext.SessionState.LanguageMode = 'ConstrainedLanguage'; & '$folder\$_' -WhatIf; exit `$LASTEXITCODE"
        $out = (& "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -Command $run 2>&1 | Out-String) -replace '\s+', ' '
        $LASTEXITCODE | Should -Be 1
        $out | Should -Match 'App Control or AppLocker'
    }
}

Describe 'The support tools where App Control or AppLocker does not trust them' {
    It '<_> says so and does nothing' -ForEach (Get-ChildItem "$PSScriptRoot\..\..\scripts\Tools\*.ps1").Name {
        $folder = Join-Path $TestDrive ('tools-' + $_)
        [void](New-Item -ItemType Directory $folder)
        Copy-Item (Join-Path $repo "scripts\Tools\$_"), (Join-Path $repo 'scripts\Common\*.psm1') $folder
        $ErrorActionPreference = 'Continue'
        $run = "`$ExecutionContext.SessionState.LanguageMode = 'ConstrainedLanguage'; & '$folder\$_'; exit `$LASTEXITCODE"
        $out = (& "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -Command $run 2>&1 | Out-String) -replace '\s+', ' '
        $LASTEXITCODE | Should -Be 1
        $out | Should -Match 'App Control or AppLocker'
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
        [IO.File]::ReadAllText("$content\events-boot.txt") | Should -Match 'ProviderName +: (Microsoft-Windows-Kernel-|User32|EventLog)'
    }

    It 'does not contain the names of the computer and of its users' {
        foreach ($name in @($env:COMPUTERNAME, $env:USERNAME) + @(Get-RmUserNames) | Where-Object { $_.Length -ge 3 } | Select-Object -Unique) {
            @(Get-ChildItem $content | Select-String -SimpleMatch $name).Count | Should -Be 0
        }
    }
}
