#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.5.0' }
# The standalone scripts that Intune runs: health, reboot compliance and custom compliance. They run here against a simulated
# installation in a temporary folder: a small program answers like the diagnostics tool. No administrator rights, nothing is installed.

BeforeDiscovery {
    $script:HasProduct = Test-Path 'HKLM:\SOFTWARE\Jornada365\RebootManager'
}

BeforeAll {
    $repo = Resolve-Path (Join-Path $PSScriptRoot '..\..')
    $realProgramFiles = $env:ProgramW6432
    $env:ProgramW6432 = Join-Path $TestDrive 'Program Files'
    $app = Join-Path $env:ProgramW6432 'Jornada365\RebootManager'
    [void][IO.Directory]::CreateDirectory((Join-Path $app 'Scripts'))
    # Prints answer.txt when it is called as "status --json" and ends with the code in code.txt.
    Add-Type -OutputType ConsoleApplication -OutputAssembly (Join-Path $app 'RebootManager.Diagnostics.exe') -TypeDefinition @'
using System; using System.IO;
static class Fake {
    static int Main(string[] args) {
        var folder = AppDomain.CurrentDomain.BaseDirectory;
        File.AppendAllText(Path.Combine(folder, "calls.txt"), string.Join(" ", args) + "|");
        Console.Error.WriteLine("text on the error output");
        Console.WriteLine(File.ReadAllText(Path.Combine(folder, "answer.txt")));
        return int.Parse(File.ReadAllText(Path.Combine(folder, "code.txt")));
    }
}
'@
    foreach ($name in 'RebootManager.Service.exe', 'RebootManager.UI.exe') { [IO.File]::WriteAllText((Join-Path $app $name), '') }

    $fake = @{} # not $script: variables, because inside a mock they are those of the script that is running
    function Set-Answer([int]$Code = 0, [hashtable]$Status = @{}) {
        $answer = @{
            ServiceVersion = '2.0.0'; State = 'Monitoring'; Mode = 'NotifyOnly'; Stage = 'None'; Compliance = 'Compliant'; PolicyValid = $true
            LastEvaluationUtc = (Get-Date).ToUniversalTime().ToString('o'); UptimeMs = 36000000; DeadlineUtc = '2026-12-31T10:00:00Z'
            SnoozesUsed = 1; SnoozesRemaining = 4; PendingUpdateRestart = $false
        }
        foreach ($k in $Status.Keys) { $answer[$k] = $Status[$k] }
        [IO.File]::WriteAllText((Join-Path $app 'answer.txt'), ($answer | ConvertTo-Json))
        [IO.File]::WriteAllText((Join-Path $app 'code.txt'), [string]$Code)
        [IO.File]::WriteAllText((Join-Path $app 'calls.txt'), '')
    }

    function Set-Computer([string]$Service = 'Running', [string]$StartType = 'Automatic', [double]$UptimeHours = 100) {
        $fake.Service = $null
        if ($Service) { $fake.Service = [pscustomobject]@{ Status = $Service; StartType = $StartType } }
        $fake.Boot = (Get-Date).AddHours(-$UptimeHours)
    }

    # Runs a script in this process, so that the mocks apply, and returns its output and exit code.
    function Invoke-Script([string]$Path) {
        $global:LASTEXITCODE = 0
        $lines = @(& (Join-Path $repo $Path) 2>$null)
        $lines.Count | Should -Be 1 -Because 'Intune reports one line'
        return [pscustomobject]@{ Text = [string]$lines[0]; Code = $LASTEXITCODE }
    }
}

AfterAll {
    $env:ProgramW6432 = $realProgramFiles
}

Describe 'Intune scripts' {
    BeforeEach {
        Mock Get-Service { $fake.Service }
        Mock Get-CimInstance { [pscustomobject]@{ LastBootUpTime = $fake.Boot } }
        Mock Start-Sleep { }
        Set-Answer
        Set-Computer
    }

    Context 'Detect-RebootManagerHealth.ps1' {
        BeforeAll { $file = 'scripts\Remediations\Detect-RebootManagerHealth.ps1' }

        It 'is healthy when the service answers, whether or not it publishes its status in the registry' {
            $r = Invoke-Script $file
            $r.Text | Should -BeLike '*healthy*2.0.0*'
            $r.Code | Should -Be 0
        }

        It 'reports <Problem>' -ForEach @(
            @{ Problem = 'a missing service'; Service = ''; Start = ''; Code = 0; Status = @{}; Expected = '*service not installed*' }
            @{ Problem = 'a disabled service'; Service = 'Stopped'; Start = 'Disabled'; Code = 2; Status = @{}; Expected = '*service disabled*' }
            @{ Problem = 'a stopped service'; Service = 'Stopped'; Start = 'Automatic'; Code = 2; Status = @{}; Expected = '*service Stopped*' }
            @{ Problem = 'a service that hangs'; Service = 'Running'; Start = 'Automatic'; Code = 2; Status = @{}; Expected = '*does not answer*' }
            @{ Problem = 'an invalid policy'; Service = 'Running'; Start = 'Automatic'; Code = 0; Status = @{ PolicyValid = $false }; Expected = '*policy invalid*' }
        ) {
            Set-Computer -Service $Service -StartType $Start
            Set-Answer -Code $Code -Status $Status
            $r = Invoke-Script $file
            $r.Text | Should -BeLike $Expected
            $r.Code | Should -Be 1
        }

        It 'reports a missing program' {
            Rename-Item (Join-Path $app 'RebootManager.UI.exe') 'away'
            try { $r = Invoke-Script $file } finally { Rename-Item (Join-Path $app 'away') 'RebootManager.UI.exe' }
            $r.Text | Should -BeLike '*missing RebootManager.UI.exe*'
            $r.Code | Should -Be 1
        }

        It 'gives a computer that has just started time for the delayed start of the service' {
            Set-Computer -Service 'Stopped' -UptimeHours 0.1
            Set-Answer -Code 2
            (Invoke-Script $file).Code | Should -Be 0
        }

        It 'does not take a computer that has just woken up for a service that hangs' {
            # The first answer is from before the sleep; the service evaluates again a moment later.
            Set-Answer -Status @{ LastEvaluationUtc = (Get-Date).ToUniversalTime().AddHours(-60).ToString('o') }
            Mock Start-Sleep { Set-Answer }
            (Invoke-Script $file).Code | Should -Be 0
            Should -Invoke Start-Sleep -Times 1
        }

        It 'reports a service that answers but no longer evaluates' {
            Set-Answer -Status @{ LastEvaluationUtc = (Get-Date).ToUniversalTime().AddHours(-60).ToString('o') }
            $r = Invoke-Script $file
            $r.Text | Should -BeLike '*no evaluation*60*'
            $r.Code | Should -Be 1
        }

        It 'reports nothing while a setup replaces the files' {
            Set-Computer -Service 'Stopped' -StartType 'Disabled'
            $lock = [IO.File]::Open($app + '.setup', 'Create', 'ReadWrite', 'None')
            try { (Invoke-Script $file).Code | Should -Be 0 } finally { $lock.Dispose() }
            (Invoke-Script $file).Code | Should -Be 1 -Because 'a file left over by a setup that was cut off does not count'
            Remove-Item ($app + '.setup')
        }

        It 'understands version 1.0, which reports less' {
            [IO.File]::WriteAllText((Join-Path $app 'answer.txt'), '{ "State": "Monitoring", "Mode": "NotifyOnly", "Stage": "None", "UptimeMs": 1000 }')
            (Invoke-Script $file).Code | Should -Be 0
        }
    }

    Context 'Remediate-RebootManagerHealth.ps1' {
        BeforeAll { $file = 'scripts\Remediations\Remediate-RebootManagerHealth.ps1' }

        It 'runs the repair of the product and passes on the result <Code>' -ForEach @(@{ Code = 0; Expected = 0 }, @{ Code = 2; Expected = 1 }) {
            Set-Content (Join-Path $app 'Scripts\Repair.ps1') "Write-Host 'first line'; Write-Host 'The last thing that happened.'; Write-Host 'Exit code $Code.'; exit $Code"
            $r = Invoke-Script $file
            $r.Text | Should -BeLike '*The last thing that happened.*'
            $r.Code | Should -Be $Expected
        }

        It 'asks for a new deployment when there is nothing to repair with' {
            Remove-Item (Join-Path $app 'Scripts\Repair.ps1') -ErrorAction SilentlyContinue
            $r = Invoke-Script $file
            $r.Text | Should -BeLike '*Win32 app*'
            $r.Code | Should -Be 1
        }
    }

    Context 'Detect-RebootCompliance.ps1' {
        BeforeAll { $file = 'scripts\Remediations\Detect-RebootCompliance.ps1' }

        It 'reports what the service answers: <Compliance>' -ForEach @(@{ Compliance = 'WarningPeriod'; Code = 0 }, @{ Compliance = 'Overdue'; Code = 1 }) {
            Set-Answer -Status @{ Compliance = $Compliance; UptimeMs = 450000000 }
            $r = Invoke-Script $file
            $r.Text | Should -BeLike "Compliance=$Compliance; UptimeHours=125*Stage=None; Mode=NotifyOnly; Deadline=2026-12-31*Snoozes=1/4; PendingUpdateRestart=False"
            $r.Code | Should -Be $Code
        }

        It 'counts the time since Windows started when there is no service' -Skip:$HasProduct {
            Set-Answer -Code 2
            Set-Computer -Service '' -UptimeHours 167
            (Invoke-Script $file).Code | Should -Be 0
            Set-Computer -Service '' -UptimeHours 169
            $r = Invoke-Script $file
            $r.Text | Should -BeLike 'Compliance=Overdue; UptimeHours=169*'
            $r.Code | Should -Be 1
        }
    }

    Context 'Remediate-RebootCompliance.ps1' {
        BeforeAll { $file = 'scripts\Remediations\Remediate-RebootCompliance.ps1' }

        It 'asks the service to evaluate, and says when it could not' {
            $r = Invoke-Script $file
            $r.Text | Should -BeLike '*requested*'
            $r.Code | Should -Be 0
            Get-Content (Join-Path $app 'calls.txt') | Should -Be 'reevaluate|'
            Set-Answer -Code 2
            (Invoke-Script $file).Code | Should -Be 1
        }
    }

    Context 'Discovery-RebootCompliance.ps1' {
        BeforeAll { $file = 'scripts\Compliance\Discovery-RebootCompliance.ps1' }

        It 'returns every setting of RebootCompliance.json with the type that the rule expects' {
            $json = (Invoke-Script $file).Text | ConvertFrom-Json
            foreach ($rule in (Get-Content (Join-Path $repo 'scripts\Compliance\RebootCompliance.json') -Raw | ConvertFrom-Json).Rules) {
                $rule.DataType | Should -Be 'Boolean'
                $json.($rule.SettingName) | Should -BeTrue -Because $rule.SettingName
                $rule.RemediationStrings.Language | Should -Contain 'en_US'
            }
            $json.PolicyValid | Should -BeTrue
            $json.UptimeHours | Should -Be 10
            $json.ComplianceState | Should -Be 'Compliant'
            $json.ManagementMode | Should -Be 'NotifyOnly'
        }

        It 'reports a computer that is overdue' {
            Set-Answer -Status @{ Compliance = 'Overdue'; UptimeMs = 720000000 }
            $json = (Invoke-Script $file).Text | ConvertFrom-Json
            $json.WithinMaximumUptime | Should -BeFalse
            $json.UptimeHours | Should -Be 200
        }

        It 'reports a service that is stopped, but not right after the start of Windows' {
            Set-Answer -Code 2
            Set-Computer -Service 'Stopped'
            ((Invoke-Script $file).Text | ConvertFrom-Json).ServiceRunning | Should -BeFalse
            Set-Computer -Service 'Stopped' -UptimeHours 0.1
            ((Invoke-Script $file).Text | ConvertFrom-Json).ServiceRunning | Should -BeTrue
        }
    }
}

Describe 'Standalone scripts' {
    It 'have the same text in the functions that they share' {
        $seen = @{}
        foreach ($script in Get-ChildItem (Join-Path $repo 'scripts\Remediations\*.ps1'), (Join-Path $repo 'scripts\Compliance\*.ps1'), (Join-Path $repo 'scripts\Install\Detect.ps1')) {
            $ast = [Management.Automation.Language.Parser]::ParseFile($script.FullName, [ref]$null, [ref]$null)
            foreach ($function in $ast.FindAll({ param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] }, $true)) {
                if ($seen.ContainsKey($function.Name)) { $function.Extent.Text | Should -Be $seen[$function.Name] -Because ('{0} in {1}' -f $function.Name, $script.Name) }
                $seen[$function.Name] = $function.Extent.Text
            }
        }
        $seen.Count | Should -BeGreaterThan 1
    }
}
