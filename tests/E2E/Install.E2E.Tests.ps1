#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.5.0' }
<#
.SYNOPSIS
    End-to-end tests: installs the real package as a LocalSystem service on a disposable Windows runner.
.DESCRIPTION
    Uses only the default policy (audit) and the NotificationOnly profile. Automatic restart is never enabled, and the runner's
    uptime is far below every threshold, so no restart can be requested. Must run elevated on a throwaway machine (CI runner).
    Never run these tests on a development or production computer.
#>

BeforeAll {
    $repo = Resolve-Path (Join-Path $PSScriptRoot '..\..')
    $package = Join-Path $repo 'out\package-win-x64'
    $intune = Join-Path $repo 'out\intune-win-x64'
    $policyKey = 'HKLM:\SOFTWARE\Policies\Jornada365\RebootManager'
    $statusKey = 'HKLM:\SOFTWARE\Jornada365\RebootManager\Status'
    $installDir = Join-Path $env:ProgramFiles 'Jornada365\RebootManager'
    $diag = Join-Path $installDir 'RebootManager.Diagnostics.exe'
    $ps = (Get-Command powershell.exe).Source

    if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'E2E tests require an elevated session on a disposable machine.'
    }
    if ($env:GITHUB_ACTIONS -ne 'true' -and $env:RM_E2E_ALLOWED -ne '1') {
        throw 'E2E tests install a service. Set RM_E2E_ALLOWED=1 only on a disposable lab VM.'
    }

    function Invoke-Script([string]$Path, [string[]]$Arguments = @()) {
        # Child stderr must be captured, not raised: the exit code is what the tests check.
        $ErrorActionPreference = 'Continue'
        $out = & $ps -NoProfile -ExecutionPolicy Bypass -File $Path @Arguments 2>&1
        return [pscustomobject]@{ Exit = $LASTEXITCODE; Output = ($out | Out-String) }
    }

    function Wait-Status([scriptblock]$Condition, [int]$Seconds = 90) {
        $deadline = (Get-Date).AddSeconds($Seconds)
        while ((Get-Date) -lt $deadline) {
            if (Test-Path $statusKey) {
                $s = Get-ItemProperty $statusKey
                if (& $Condition $s) { return $s }
            }
            Start-Sleep -Seconds 2
        }
        return $null
    }

    if (Test-Path $policyKey) { Remove-Item $policyKey -Recurse -Force }
}

AfterAll {
    if (Test-Path $policyKey) { Remove-Item $policyKey -Recurse -Force }
}

Describe 'Install' {
    It 'installs and starts the service' {
        $r = Invoke-Script (Join-Path $package 'Install.ps1')
        $r.Exit | Should -Be 0 -Because $r.Output
        (Get-Service J365RebootManager).Status | Should -Be 'Running'
        (Get-CimInstance Win32_Service -Filter "Name='J365RebootManager'").StartName | Should -Be 'LocalSystem'
    }

    It 'is detected by the Win32 detection script' {
        $r = Invoke-Script (Join-Path $intune 'Detect.ps1')
        $r.Exit | Should -Be 0
        $r.Output | Should -Match 'detected'
    }

    It 'restricts the state folder to SYSTEM and Administrators' {
        $acl = (Get-Acl 'C:\ProgramData\Jornada365\RebootManager\State').Access | ForEach-Object { $_.IdentityReference.Value }
        $acl | Should -Not -Contain 'BUILTIN\Users'
        $acl | Should -Not -Contain 'Everyone'
        ((Get-Acl 'C:\ProgramData\Jornada365\RebootManager\Cache').Access | ForEach-Object { $_.IdentityReference.Value }) | Should -Contain 'BUILTIN\Users'
    }

    It 'publishes status in audit mode when no policy is configured' {
        $s = Wait-Status { param($x) $x.PSObject.Properties.Name -contains 'LastEvaluationUtc' }
        $s | Should -Not -BeNullOrEmpty
        $s.Mode | Should -Be 'AuditOnly'
        $s.PolicyValid | Should -Be 1
    }

    It 'answers status over the named pipe' {
        $out = & $diag status | Out-String
        $LASTEXITCODE | Should -Be 0
        $out | Should -Match 'Mode:\s+AuditOnly'
    }
}

Describe 'Policy changes' {
    It 'applies the NotificationOnly profile and never enables automatic restart' {
        $reg = Join-Path $repo 'examples\Registry\NotificationOnly.reg'
        # reg.exe writes its success message to stderr; run it through cmd so Windows PowerShell 5.1 does not raise it as an error.
        & cmd.exe /c ('reg.exe import "{0}" >nul 2>&1' -f $reg)
        $LASTEXITCODE | Should -Be 0
        & $diag reevaluate | Out-Null
        $s = Wait-Status { param($x) $x.Mode -eq 'NotifyOnly' } 60
        $s | Should -Not -BeNullOrEmpty
        $s.Mode | Should -Not -BeIn @('MandatoryRestart', 'ForceRestartAfterCountdown', 'GracefulRestart')
    }

    It 'reports an invalid policy and keeps running without automatic restart' {
        Set-ItemProperty $policyKey -Name WarningThresholdHours -Value 500 -Type DWord
        & $diag reevaluate | Out-Null
        $s = Wait-Status { param($x) [int]$x.PolicyValid -eq 0 } 60
        $s | Should -Not -BeNullOrEmpty
        (Get-Service J365RebootManager).Status | Should -Be 'Running'
        & $diag validate-policy | Out-Null
        $LASTEXITCODE | Should -Be 1
        Set-ItemProperty $policyKey -Name WarningThresholdHours -Value 120 -Type DWord
        & $diag reevaluate | Out-Null
        (Wait-Status { param($x) [int]$x.PolicyValid -eq 1 } 60) | Should -Not -BeNullOrEmpty
    }
}

Describe 'Intune scripts against the installed product' {
    It 'health detection reports healthy' {
        $r = Invoke-Script (Join-Path $intune 'Detect-RebootManagerHealth.ps1')
        $r.Exit | Should -Be 0 -Because $r.Output
    }

    It 'custom compliance discovery reports installed and running' {
        $json = (& $ps -NoProfile -ExecutionPolicy Bypass -File (Join-Path $intune 'Discovery-RebootCompliance.ps1')) | ConvertFrom-Json
        $json.RebootManagerInstalled | Should -BeTrue
        $json.ServiceRunning | Should -BeTrue
        $json.WithinMaximumUptime | Should -BeTrue
    }

    It 'repair restarts a stopped service' {
        Stop-Service J365RebootManager -Force
        $r = Invoke-Script (Join-Path $installDir 'Scripts\Repair.ps1')
        $r.Exit | Should -Be 0 -Because $r.Output
        (Get-Service J365RebootManager).Status | Should -Be 'Running'
    }

    It 'exports anonymized diagnostics' {
        $r = Invoke-Script (Join-Path $installDir 'Scripts\Export-Diagnostics.ps1')
        $r.Exit | Should -Be 0 -Because $r.Output
        $zip = Get-ChildItem 'C:\ProgramData\Jornada365\RebootManager\Diagnostics\*.zip' | Sort-Object LastWriteTime | Select-Object -Last 1
        $zip | Should -Not -BeNullOrEmpty
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $archive = [IO.Compression.ZipFile]::OpenRead($zip.FullName)
        try {
            foreach ($entry in $archive.Entries) {
                $reader = New-Object IO.StreamReader($entry.Open())
                $text = $reader.ReadToEnd()
                $reader.Close()
                $text | Should -Not -Match ([regex]::Escape($env:COMPUTERNAME)) -Because $entry.FullName
            }
        }
        finally { $archive.Dispose() }
    }
}

Describe 'Upgrade and integrity' {
    It 'keeps the cycle on reinstall' {
        $before = (Get-ItemProperty $statusKey).CycleId
        $r = Invoke-Script (Join-Path $package 'Install.ps1')
        $r.Exit | Should -Be 0 -Because $r.Output
        $s = Wait-Status { param($x) $x.CycleId -eq $before } 60
        $s | Should -Not -BeNullOrEmpty
    }

    It 'refuses a tampered package' {
        $copy = Join-Path $env:TEMP ('rm-tampered-{0}' -f [guid]::NewGuid().ToString('N'))
        Copy-Item $package $copy -Recurse
        Add-Content (Join-Path $copy 'bin\RebootManager.Service.dll') 'x'
        $r = Invoke-Script (Join-Path $copy 'Install.ps1')
        $r.Exit | Should -Be 1603
        (Get-Service J365RebootManager).Status | Should -Be 'Running'
        Remove-Item $copy -Recurse -Force
    }
}

Describe 'Uninstall' {
    It 'removes the service and binaries and keeps the policy' {
        $r = Invoke-Script (Join-Path $package 'Uninstall.ps1')
        $r.Exit | Should -Be 0 -Because $r.Output
        Get-Service J365RebootManager -ErrorAction SilentlyContinue | Should -BeNullOrEmpty
        Test-Path $installDir | Should -BeFalse
        Test-Path 'HKLM:\SOFTWARE\Jornada365\RebootManager' | Should -BeFalse
        Test-Path $policyKey | Should -BeTrue
        $d = Invoke-Script (Join-Path $intune 'Detect.ps1')
        $d.Output.Trim() | Should -BeNullOrEmpty
    }
}
