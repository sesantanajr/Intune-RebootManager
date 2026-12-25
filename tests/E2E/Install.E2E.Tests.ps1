#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.5.0' }

<#
.SYNOPSIS
    End-to-end tests: installs, upgrades, breaks, repairs and removes the real product on a disposable Windows computer.
.DESCRIPTION
    Automatic restart is never enabled: only the default policy (audit) and the NotificationOnly profile are used. Needs out\package and
    out\intune (build\Build.ps1 and build\Build-IntunePackage.ps1) and an elevated session on a throwaway computer such as a CI runner.
    Never run these tests on a development or production computer.
#>

BeforeAll {
    $repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
    $package = Join-Path $repo 'out\package'
    $intune = Join-Path $repo 'out\intune'
    $version = (Get-Content (Join-Path $package 'manifest.json') -Raw | ConvertFrom-Json).version
    $app = 'C:\Program Files\Jornada365\RebootManager'
    $data = 'C:\ProgramData\Jornada365\RebootManager'
    $diag = Join-Path $app 'RebootManager.Diagnostics.exe'
    $policyKey = 'HKLM:\SOFTWARE\Policies\Jornada365\RebootManager'
    $productKey = 'HKLM:\SOFTWARE\Jornada365\RebootManager'
    $statusKey = "$productKey\Status"
    $uninstallKey = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Jornada365.RebootManager'
    $serviceKey = 'HKLM:\SYSTEM\CurrentControlSet\Services\J365RebootManager'
    $ps64 = 'C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe'
    $ps32 = 'C:\Windows\SysWOW64\WindowsPowerShell\v1.0\powershell.exe'

    if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'End-to-end tests need an elevated session on a disposable computer.'
    }
    if ($env:GITHUB_ACTIONS -ne 'true' -and $env:RM_E2E_ALLOWED -ne '1') { throw 'These tests install a service. Set RM_E2E_ALLOWED=1 only on a disposable lab VM.' }

    . (Join-Path $PSScriptRoot '..\IntuneWin.ps1')
    [Diagnostics.Process]::EnterDebugMode() # to be able to end and to stop a process of SYSTEM

    # Runs a script in its own process, as the current administrator. The error output is captured, not raised.
    function Invoke-Script([string]$Path, [string[]]$Arguments = @(), [string]$PowerShell = $ps64) {
        $ErrorActionPreference = 'Continue'
        $out = & $PowerShell -NoProfile -ExecutionPolicy Bypass -File $Path @Arguments 2>&1
        return [pscustomobject]@{ Exit = $LASTEXITCODE; Output = ($out | Out-String).Trim() }
    }

    # Runs a script as Intune does: SYSTEM, started from a 32-bit process.
    function Invoke-AsIntune([string]$Path) {
        $file = 'C:\Windows\Temp\rm-e2e.txt'
        $command = '/d /s /c "powershell.exe -NoProfile -ExecutionPolicy Bypass -File "{0}" > "{1}" 2>&1"' -f $Path, $file
        Register-ScheduledTask -TaskName 'rm-e2e' -Action (New-ScheduledTaskAction -Execute 'C:\Windows\SysWOW64\cmd.exe' -Argument $command) -User 'SYSTEM' -Force | Out-Null
        Start-ScheduledTask -TaskName 'rm-e2e'
        do { Start-Sleep -Seconds 1; $info = Get-ScheduledTaskInfo -TaskName 'rm-e2e' } while ($info.LastTaskResult -in 267009, 267011) # running, not started yet
        Unregister-ScheduledTask -TaskName 'rm-e2e' -Confirm:$false
        return [pscustomobject]@{ Exit = [int]$info.LastTaskResult; Output = [IO.File]::ReadAllText($file).Trim() }
    }

    function Wait-Until([scriptblock]$Condition, [int]$Seconds = 60, [int]$Every = 1000) {
        $deadline = (Get-Date).AddSeconds($Seconds)
        do {
            $result = & $Condition
            if ($result) { return $result }
            Start-Sleep -Milliseconds $Every
        } while ((Get-Date) -lt $deadline)
    }

    function Get-Live {
        $answer = & $diag status --json
        if ($LASTEXITCODE -eq 0) { return $answer -join "`n" | ConvertFrom-Json }
    }

    function Get-Service64 { Get-CimInstance Win32_Service -Filter "Name='J365RebootManager'" }

    # A copy of the package with other content and a manifest that matches it.
    function New-PackageVariant([string]$Version, [hashtable]$Replace = @{}) {
        $copy = Join-Path $TestDrive ('package-' + [guid]::NewGuid().ToString('N'))
        Copy-Item $package $copy -Recurse
        foreach ($name in $Replace.Keys) { Copy-Item $Replace[$name] (Join-Path $copy $name) -Force }
        $manifest = Get-Content (Join-Path $copy 'manifest.json') -Raw | ConvertFrom-Json
        $manifest.version = $Version
        foreach ($entry in $manifest.files) { $entry.sha256 = (Get-FileHash (Join-Path $copy $entry.path) -Algorithm SHA256).Hash.ToLowerInvariant() }
        $manifest | ConvertTo-Json -Depth 4 | Set-Content (Join-Path $copy 'manifest.json')
        return $copy
    }

    # A program that is not a service: Windows cannot start it as one.
    function New-BrokenPackage { New-PackageVariant -Version '99.0.0' -Replace @{ 'bin\RebootManager.Service.exe' = 'C:\Windows\System32\find.exe' } }

    # Starts a setup and ends its process at a definite moment: while it saves the old files or places the new ones (it waits there for a
    # file that this function keeps open), or while it tries to start the service of the broken package.
    function Stop-Setup([string]$Package, [string]$While) {
        $source = @{ 'saving the old files' = $app; 'placing the new files' = "$app.new"; 'starting the service' = $null }[$While]
        $setup = Start-Process $ps64 -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$Package\Install.ps1`"" -WindowStyle Hidden -PassThru
        $held = @{}
        try {
            $reached = Wait-Until -Every 50 -Seconds 90 {
                if ($source -and -not $held.File) { try { $held.File = [IO.File]::Open("$source\RebootManager.UI.exe", 'Open', 'Read', 'Read') } catch { $null = $_ } } # not there yet
                if (Test-Path "$app.undo") {
                    switch ($While) { # the files are moved in the order of their names
                        'saving the old files' { Test-Path "$app.old\RebootManager.Core.dll" }
                        'placing the new files' { (Test-Path "$app\RebootManager.Core.dll") -and -not (Test-Path "$app.new\RebootManager.Core.dll") }
                        'starting the service' { -not (Test-Path "$app.new\Scripts\Uninstall.ps1") -and (Get-ItemProperty $serviceKey -ErrorAction SilentlyContinue).Start -eq 2 }
                    }
                }
            }
            $reached | Should -BeTrue -Because "the setup has to be $While"
            $setup.HasExited | Should -BeFalse
            Stop-Process -Id $setup.Id -Force
            $setup.WaitForExit()
        }
        finally { if ($held.File) { $held.File.Dispose() } }
        [IO.File]::GetAccessControl("$app.undo").GetAccessRules($true, $true, [Security.Principal.SecurityIdentifier]).IdentityReference.Value |
            Should -Be 'S-1-5-18', 'S-1-5-32-544' -Because 'whoever can read the note can also keep it open'
    }

    function Get-Folder { (Get-ChildItem 'C:\Program Files\Jornada365').Name }

    # Shortcuts in the Start menu of all users that open the product.
    function Get-Shortcut {
        Get-ChildItem 'C:\ProgramData\Microsoft\Windows\Start Menu\Programs' -Recurse -Filter *.lnk |
            Where-Object { [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($_.FullName)) -like '*RebootManager.UI.exe*' }
    }

    # Makes the current cycle older, as if the computer had been running longer, with the library of the product itself.
    function Add-CycleHours([double]$Hours) {
        $tool = Join-Path $TestDrive 'age'
        if (-not (Test-Path $tool)) {
            Copy-Item (Join-Path $package 'bin') $tool -Recurse
            Add-Type -OutputType ConsoleApplication -OutputAssembly "$tool\Age.exe" -ReferencedAssemblies "$tool\RebootManager.Core.dll" -TypeDefinition @'
using System; using System.Globalization; using RebootManager.Core.State;
static class Age {
    static void Main(string[] args) {
        var store = new StateStore(args[0]); var state = store.Load().get_State(); // the old compiler of Windows does not know this kind of property
        var ms = (long)(double.Parse(args[1], CultureInfo.InvariantCulture) * 3600000);
        state.Cycle.AccumulatedBiasedMs += ms; state.Cycle.AccumulatedUnbiasedMs += ms; store.Save(state);
    }
}
'@
            Copy-Item "$tool\RebootManager.Diagnostics.exe.config" "$tool\Age.exe.config"
        }
        Stop-Service J365RebootManager
        & "$tool\Age.exe" "$data\State" $Hours.ToString([Globalization.CultureInfo]::InvariantCulture)
        $LASTEXITCODE | Should -Be 0
        Start-Service J365RebootManager
        Wait-Until { $s = Get-Live; $s -and $s.State -ne 'Starting' } | Should -BeTrue
    }

    # Version 1.0.0 as it was published.
    function Get-Version1 {
        $name = 'x64-Intel-AMD'
        if ((Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Environment').PROCESSOR_ARCHITECTURE -eq 'ARM64') { $name = 'ARM64' }
        [Net.ServicePointManager]::SecurityProtocol = 'Tls12'
        (New-Object Net.WebClient).DownloadFile("https://github.com/sesantanajr/Intune-RebootManager/releases/download/v1.0.0/Intune-RebootManager-1.0.0-$name.intunewin", "$TestDrive\1.0.0.intunewin")
        Expand-IntuneWin "$TestDrive\1.0.0.intunewin" "$TestDrive\1.0.0" | Out-Null
        return "$TestDrive\1.0.0"
    }

    if (Test-Path $policyKey) { Remove-Item $policyKey -Recurse -Force }
}

AfterAll {
    if (Test-Path $policyKey) { Remove-Item $policyKey -Recurse -Force }
}

Describe 'First installation, as Intune does it (SYSTEM, from a 32-bit process)' {
    BeforeAll {
        # Somebody without rights was faster and created the data folder, to be able to change it later.
        $password = ConvertTo-SecureString ([guid]::NewGuid().ToString() + 'aA1!') -AsPlainText -Force
        New-LocalUser -Name 'rm-user' -Password $password | Out-Null
        New-Item -ItemType Directory "$data\Cache" -Force | Out-Null
        Set-Content "$data\Cache\planted.txt" 'x'
        & icacls.exe 'C:\ProgramData\Jornada365' /grant 'rm-user:(OI)(CI)F' /T /Q | Out-Null
        & icacls.exe 'C:\ProgramData\Jornada365' /setowner 'rm-user' /T /Q | Out-Null
        $r = Invoke-AsIntune (Join-Path $package 'Install.ps1')
    }

    AfterAll { Remove-LocalUser -Name 'rm-user' }

    It 'succeeds, and the service runs as LocalSystem and answers' {
        $r.Exit | Should -Be 0 -Because $r.Output
        $service = Get-Service64
        $service.State | Should -Be 'Running'
        $service.StartName | Should -Be 'LocalSystem'
        $live = Get-Live
        $live.ServiceVersion | Should -Be $version
        $live.Mode | Should -Be 'AuditOnly' -Because 'there is no policy'
        $live.PolicyValid | Should -BeTrue
        $live.LastEvaluationUtc | Should -Not -BeNullOrEmpty
    }

    It 'registers the service with a quoted path, a delayed start and a restart after a failure' {
        $service = Get-ItemProperty $serviceKey
        $service.ImagePath | Should -Be ('"{0}\RebootManager.Service.exe"' -f $app)
        $service.Start | Should -Be 2
        $service.DelayedAutostart | Should -Be 1
        $service.FailureActionsOnNonCrashFailures | Should -Be 1
        $actions = $service.FailureActions # reset period, two pointers, number of actions, a pointer; then type and delay of each one
        [BitConverter]::ToInt32($actions, 0) | Should -Be 86400
        [BitConverter]::ToInt32($actions, 12) | Should -Be 3
        0..2 | ForEach-Object { [BitConverter]::ToInt32($actions, 20 + 8 * $_) } | Should -Be @(1, 1, 1) # 1 = restart the service
        0..2 | ForEach-Object { [BitConverter]::ToInt32($actions, 24 + 8 * $_) } | Should -Be @(60000, 60000, 300000)
    }

    It 'did not use the folder that the user had created' {
        Get-ChildItem 'C:\ProgramData' -Directory -Filter 'Jornada365.untrusted-*' | Should -Not -BeNullOrEmpty
        Test-Path "$data\Cache\planted.txt" | Should -BeFalse
        foreach ($folder in 'C:\ProgramData\Jornada365', $data) {
            [IO.Directory]::GetAccessControl($folder).GetOwner([Security.Principal.SecurityIdentifier]).Value | Should -BeIn 'S-1-5-18', 'S-1-5-32-544'
        }
        Remove-Item 'C:\ProgramData\Jornada365.untrusted-*' -Recurse -Force
    }

    It 'lets users read the images only, and write nowhere' {
        $trusted = 'S-1-5-18', 'S-1-5-32-544', 'S-1-3-0' # SYSTEM, Administrators, CREATOR OWNER
        $write = [Security.AccessControl.FileSystemRights]'WriteData, AppendData, WriteExtendedAttributes, WriteAttributes, Delete, DeleteSubdirectoriesAndFiles, ChangePermissions, TakeOwnership'
        foreach ($item in @(Get-Item 'C:\ProgramData\Jornada365', $data, $app) + @(Get-ChildItem $data, $app -Recurse)) {
            $others = @($item.GetAccessControl().GetAccessRules($true, $true, [Security.Principal.SecurityIdentifier]) | Where-Object {
                    $_.IdentityReference.Value -notin $trusted -and $_.IdentityReference.Value -notlike 'S-1-5-80-*' -and
                    -not ($_.PropagationFlags -band [Security.AccessControl.PropagationFlags]::InheritOnly) })
            @($others | Where-Object { $_.FileSystemRights -band $write }).Count | Should -Be 0 -Because $item.FullName
            if ($item.FullName -match '\\ProgramData\\.+\\(State|Logs|Diagnostics)') { $others.Count | Should -Be 0 -Because $item.FullName }
        }
        foreach ($name in 'Assets', 'Cache') { (Get-Acl "$data\$name").Sddl | Should -Match ';;;BU\)' }
    }

    It 'is detected by Intune in both kinds of PowerShell, and appears in the list of installed apps' {
        foreach ($powerShell in $ps64, $ps32) {
            $d = Invoke-Script (Join-Path $intune 'Win32-app\Detect.ps1') -PowerShell $powerShell
            $d.Exit | Should -Be 0
            $d.Output | Should -BeLike "*$version detected*"
        }
        $entry = Get-ItemProperty $uninstallKey
        $entry.DisplayName | Should -Be 'Jornada 365 Reboot Manager'
        $entry.DisplayVersion | Should -Be $version
        $entry.QuietUninstallString | Should -BeLike "*$app\Scripts\Uninstall.ps1*"
        @(Get-Shortcut).Count | Should -Be 1 -Because 'Windows shows notifications only of apps in the Start menu'
    }

    It 'wrote a log and left nothing behind' {
        $log = Get-ChildItem 'C:\ProgramData\Microsoft\IntuneManagementExtension\Logs', "$data\Logs" -Filter 'J365-RebootManager-Install.log' -ErrorAction SilentlyContinue
        $log | Should -Not -BeNullOrEmpty
        [IO.File]::ReadAllText($log[0].FullName) | Should -Match "Version $([regex]::Escape($version)) installed"
        Get-ChildItem 'C:\Program Files\Jornada365' | ForEach-Object Name | Should -Be 'RebootManager'
    }
}

Describe 'Policy' {
    It 'is applied without a restart of the service, here the NotificationOnly profile' {
        & cmd.exe /c ('reg.exe import "{0}\examples\Registry\NotificationOnly.reg" >nul 2>&1' -f $repo) # reg.exe reports success on the error output
        $LASTEXITCODE | Should -Be 0
        Wait-Until { (Get-Live).Mode -eq 'NotifyOnly' } | Should -BeTrue
        Wait-Until { (Get-ItemProperty $statusKey).Mode -eq 'NotifyOnly' } | Should -BeTrue
    }

    It 'is reported when it is invalid, and the last valid one stays in use' {
        Set-ItemProperty $policyKey -Name WarningThresholdHours -Value 500 -Type DWord
        Wait-Until { -not (Get-Live).PolicyValid } | Should -BeTrue
        (Get-Live).Mode | Should -Be 'NotifyOnly'
        & $diag validate-policy | Out-Null
        $LASTEXITCODE | Should -Be 1
        $h = Invoke-Script (Join-Path $intune 'Remediations\Detect-RebootManagerHealth.ps1')
        $h.Exit | Should -Be 1
        $h.Output | Should -Match 'policy invalid'
        Set-ItemProperty $policyKey -Name WarningThresholdHours -Value 120 -Type DWord
        Wait-Until { (Get-Live).PolicyValid } | Should -BeTrue
    }
}

Describe 'Scripts for Intune, in the <Bits>-bit PowerShell' -ForEach @(@{ Bits = 64 }, @{ Bits = 32 }) {
    BeforeAll {
        $shell = $ps64
        if ($Bits -eq 32) { $shell = $ps32 }
    }

    AfterAll {
        Remove-ItemProperty $policyKey -Name ComplianceReporting -ErrorAction SilentlyContinue
        Wait-Until { Test-Path $statusKey } | Should -BeTrue
    }

    It 'health and compliance are fine, with and without the status in the registry' {
        foreach ($reporting in 1, 0) {
            Set-ItemProperty $policyKey -Name ComplianceReporting -Value $reporting -Type DWord
            Wait-Until { (Test-Path $statusKey) -eq [bool]$reporting } | Should -BeTrue
            $h = Invoke-Script (Join-Path $intune 'Remediations\Detect-RebootManagerHealth.ps1') -PowerShell $shell
            $h.Exit | Should -Be 0 -Because $h.Output
            $h.Output | Should -Match ([regex]::Escape($version))
            $u = Invoke-Script (Join-Path $intune 'Remediations\Detect-RebootCompliance.ps1') -PowerShell $shell
            $u.Exit | Should -Be 0 -Because $u.Output
            $u.Output | Should -Match '^Compliance=Compliant; UptimeHours=[\d.]+; Stage=None; Mode=NotifyOnly;'
            $c = (Invoke-Script (Join-Path $intune 'Compliance\Discovery-RebootCompliance.ps1') -PowerShell $shell).Output | ConvertFrom-Json
            foreach ($name in 'RebootManagerInstalled', 'ServiceRunning', 'PolicyValid', 'WithinMaximumUptime') { $c.$name | Should -BeTrue -Because $name }
            $c.ManagementMode | Should -Be 'NotifyOnly'
        }
    }

    It 'a service that is disabled is found and repaired' {
        Stop-Service J365RebootManager
        Set-Service J365RebootManager -StartupType Disabled
        $h = Invoke-Script (Join-Path $intune 'Remediations\Detect-RebootManagerHealth.ps1') -PowerShell $shell
        $h.Exit | Should -Be 1
        $h.Output | Should -Match 'service disabled'
        $f = Invoke-Script (Join-Path $intune 'Remediations\Remediate-RebootManagerHealth.ps1') -PowerShell $shell
        $f.Exit | Should -Be 0 -Because $f.Output
        (Get-Live).ServiceVersion | Should -Be $version
        (Get-ItemProperty $serviceKey).DelayedAutostart | Should -Be 1
    }

    It 'the time without a restart goes on when the service is stopped' {
        Set-ItemProperty $policyKey -Name ComplianceReporting -Value 1 -Type DWord
        Wait-Until { Test-Path $statusKey } | Should -BeTrue
        Stop-Service J365RebootManager
        try {
            # The last evaluation was at 160 hours, some minutes ago (after the start of Windows): within the limit of 168.
            Set-ItemProperty $statusKey -Name UptimeHours -Value '160'
            Set-ItemProperty $statusKey -Name LastEvaluationUtc -Value ((Get-Date).ToUniversalTime().AddMinutes(-1).ToString('o'))
            (Invoke-Script (Join-Path $intune 'Remediations\Detect-RebootCompliance.ps1') -PowerShell $shell).Output | Should -Match '^Compliance=Compliant; UptimeHours=160'
            Set-ItemProperty $statusKey -Name UptimeHours -Value '170'
            $u = Invoke-Script (Join-Path $intune 'Remediations\Detect-RebootCompliance.ps1') -PowerShell $shell
            $u.Exit | Should -Be 1
            $u.Output | Should -Match '^Compliance=Overdue; UptimeHours=170'
            ((Invoke-Script (Join-Path $intune 'Compliance\Discovery-RebootCompliance.ps1') -PowerShell $shell).Output | ConvertFrom-Json).WithinMaximumUptime | Should -BeFalse
            # The last evaluation was before Windows started: the restart has happened.
            Set-ItemProperty $statusKey -Name LastEvaluationUtc -Value ((Get-Date).ToUniversalTime().AddDays(-3).ToString('o'))
            (Invoke-Script (Join-Path $intune 'Remediations\Detect-RebootCompliance.ps1') -PowerShell $shell).Exit | Should -Be 0
        }
        finally { Start-Service J365RebootManager }
        Wait-Until { (Get-Live).State -ne 'Starting' } | Should -BeTrue
    }
}

Describe 'Support scripts' {
    It 'Get-Status.ps1 shows what the service answers' {
        $r = Invoke-Script "$app\Scripts\Get-Status.ps1" '-AsJson'
        $r.Exit | Should -Be 0 -Because $r.Output
        $s = $r.Output | ConvertFrom-Json
        $s.Source | Should -Be 'service'
        $s.InstalledVersion | Should -Be $version
        $s.Version | Should -Be $version
    }

    It 'Get-Configuration.ps1 lists the policy, also in the 32-bit PowerShell' {
        $r = Invoke-Script "$app\Scripts\Get-Configuration.ps1" -PowerShell $ps32
        $r.Output | Should -Match 'ManagementMode'
        (Invoke-Script "$app\Scripts\Get-Configuration.ps1" '-Effective').Output | Should -Match '"MaximumUptimeHours": 168'
        (Invoke-Script "$app\Scripts\Test-Configuration.ps1").Exit | Should -Be 0
    }

    It 'Export-Diagnostics.ps1 collects everything without the name of the computer' {
        $r = Invoke-Script "$app\Scripts\Export-Diagnostics.ps1"
        $r.Exit | Should -Be 0 -Because $r.Output
        $zip = Get-Item "$data\Diagnostics\J365-RebootManager-Diagnostics-*.zip"
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $content = Join-Path $TestDrive 'diagnostics'
        [IO.Compression.ZipFile]::ExtractToDirectory($zip.FullName, $content)
        Get-ChildItem $content | Select-String 'Could not be collected' | Should -BeNullOrEmpty
        @(Get-ChildItem $content | Select-String -SimpleMatch $env:COMPUTERNAME).Count | Should -Be 0
        (Get-ChildItem $content).Name | Should -Contain 'state.json'
        [IO.File]::ReadAllText("$content\installation.txt") | Should -Match 'Damaged or missing files: none'
    }

    It 'Reset-State.ps1 starts a new cycle' {
        $before = (Get-Live).CycleId
        $r = Invoke-Script "$app\Scripts\Reset-State.ps1" '-Force'
        $r.Exit | Should -Be 0 -Because $r.Output
        Wait-Until { $s = Get-Live; $s -and $s.CycleId -and $s.CycleId -ne $before } | Should -BeTrue
        Get-ChildItem "$data\Diagnostics\state.json.reset-*" | Should -Not -BeNullOrEmpty
    }
}

Describe 'Reminder in the session of the user' {
    It 'starts the agent and shows the reminder after 130 hours' {
        $before = (Get-Live).CycleId
        Add-CycleHours 130
        $live = Get-Live
        $live.CycleId | Should -Be $before
        $live.State | Should -Be 'Warning'
        $users = @(Get-Process explorer -ErrorAction SilentlyContinue)
        if (-not $users) { Set-ItResult -Skipped -Because 'nobody is signed in on this computer'; return }
        $agent = Wait-Until { Get-Process RebootManager.UI -ErrorAction SilentlyContinue }
        $agent | Should -Not -BeNullOrEmpty
        $agent[0].SessionId | Should -BeIn $users.SessionId
        $shown = Wait-Until { Get-Content "$data\Logs\J365-RebootManager-Service.log" | Where-Object { $_ -match 'Notification .+ shown' } }
        $shown | Should -Not -BeNullOrEmpty
        Write-Host ('  ' + ($shown[-1] -replace '^<!\[LOG\[' -replace '\]LOG\].*$'))
    }

    It 'can be replaced by a message of Windows, for a final countdown that no agent shows' {
        $user = Get-Process explorer -ErrorAction SilentlyContinue | Select-Object -First 1
        if (-not $user) { Set-ItResult -Skipped -Because 'nobody is signed in on this computer'; return }
        # The call of the service, made as SYSTEM like there. The countdown itself is left out: these tests never let one run.
        $script = Join-Path $TestDrive 'message.ps1'
        Set-Content $script -Encoding ASCII -Value @(
            "`$service = [Reflection.Assembly]::LoadFrom('$package\bin\RebootManager.Service.exe')"
            "`$show = `$service.GetType('RebootManager.Service.Platform.WtsSessions').GetMethod('ShowMessage')"
            "if (`$show.Invoke(`$null, @($($user.SessionId), 'Reboot Manager E2E', 'This message closes by itself.', [TimeSpan]::FromSeconds(15)))) { exit 0 }"
            'exit 1')
        (Invoke-AsIntune $script).Exit | Should -Be 0
        if ((Get-Process -Id $PID).SessionId -ne $user.SessionId) { return } # the window can only be seen from its own session
        Add-Type -Namespace Rm -Name User32 -MemberDefinition '[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowW(string kind, string title);'
        Wait-Until { [Rm.User32]::FindWindowW([NullString]::Value, 'Reboot Manager E2E') -ne [IntPtr]::Zero } -Seconds 10 | Should -BeTrue
        Wait-Until { [Rm.User32]::FindWindowW([NullString]::Value, 'Reboot Manager E2E') -eq [IntPtr]::Zero } -Seconds 40 | Should -BeTrue
    }
}

Describe 'Failures' {
    It 'Windows starts the service again after it was killed, and the cycle goes on' {
        $before = (Get-Live).CycleId
        Stop-Process -Id (Get-Service64).ProcessId -Force
        Wait-Until { (Get-Live).CycleId -eq $before } -Seconds 120 | Should -BeTrue
    }

    It 'a service that hangs is found and restarted by the health remediation' {
        Add-Type -Namespace Rm -Name Ntdll -MemberDefinition '[DllImport("ntdll.dll")] public static extern int NtSuspendProcess(IntPtr handle);'
        $id = (Get-Service64).ProcessId
        [Rm.Ntdll]::NtSuspendProcess([Diagnostics.Process]::GetProcessById($id).Handle) | Should -Be 0
        $h = Invoke-Script (Join-Path $intune 'Remediations\Detect-RebootManagerHealth.ps1')
        $h.Exit | Should -Be 1
        $h.Output | Should -Match 'does not answer'
        $f = Invoke-Script (Join-Path $intune 'Remediations\Remediate-RebootManagerHealth.ps1')
        $f.Exit | Should -Be 0 -Because $f.Output
        (Get-Live).ServiceVersion | Should -Be $version
        (Get-Service64).ProcessId | Should -Not -Be $id
    }

    It 'a damaged installation is reported by the repair' {
        Copy-Item "$app\RebootManager.IPC.dll" "$TestDrive\RebootManager.IPC.dll"
        Rename-Item "$app\RebootManager.IPC.dll" 'moved.dll'
        $r = Invoke-Script "$app\Scripts\Repair.ps1"
        Rename-Item "$app\moved.dll" 'RebootManager.IPC.dll'
        $r.Exit | Should -Be 2
        $r.Output | Should -Match 'RebootManager\.IPC\.dll'
        (Invoke-Script "$app\Scripts\Repair.ps1").Exit | Should -Be 0
    }
}

Describe 'Installation over an existing one' {
    It 'keeps the cycle while the files are in use' {
        $before = (Get-Live).CycleId
        $running = @(
            Start-Process "$app\RebootManager.UI.exe" -ArgumentList '--preview', 'Warning' -PassThru
            Start-Process $ps64 -ArgumentList '-NoProfile', '-Command', "[void][Reflection.Assembly]::LoadFrom('$app\RebootManager.Core.dll'); Start-Sleep 300" -WindowStyle Hidden -WorkingDirectory "$app\Scripts" -PassThru
        )
        Start-Sleep -Seconds 5
        try {
            $r = Invoke-Script (Join-Path $package 'Install.ps1')
            $r.Exit | Should -Be 0 -Because $r.Output
            (Get-Live).CycleId | Should -Be $before
            $running[1].HasExited | Should -BeFalse -Because 'programs of others are not ended'
        }
        finally { $running | Where-Object { -not $_.HasExited } | Stop-Process -Force }
        # What was in use is removed the next time.
        (Invoke-Script (Join-Path $package 'Install.ps1')).Exit | Should -Be 0
        Get-ChildItem 'C:\Program Files\Jornada365' | ForEach-Object Name | Should -Be 'RebootManager'
    }

    It 'asks Intune to try again when a file cannot be replaced, and nothing has changed' {
        $before = Get-Live
        $handle = [IO.File]::Open("$app\RebootManager.IPC.dll", 'Open', 'Read', 'Read')
        try { $r = Invoke-Script (Join-Path $package 'Install.ps1') } finally { $handle.Dispose() }
        $r.Exit | Should -Be 1618 -Because $r.Output
        (Get-Live).CycleId | Should -Be $before.CycleId
        (Invoke-Script "$app\Scripts\Repair.ps1").Exit | Should -Be 0
    }

    It 'refuses a package that was changed, before it touches anything' {
        $id = (Get-Service64).ProcessId
        $copy = Join-Path $TestDrive 'changed'
        Copy-Item $package $copy -Recurse
        Add-Content (Join-Path $copy 'bin\RebootManager.Core.dll') 'x'
        $r = Invoke-Script (Join-Path $copy 'Install.ps1')
        $r.Exit | Should -Be 1603
        $r.Output | Should -Match 'Checksum mismatch'
        (Get-Service64).ProcessId | Should -Be $id
    }

    It 'refuses an older package, before it touches anything' {
        $id = (Get-Service64).ProcessId
        $r = Invoke-Script (Join-Path (New-PackageVariant -Version '1.5.0') 'Install.ps1')
        $r.Exit | Should -Be 1638
        (Get-Service64).ProcessId | Should -Be $id
    }

    It 'puts the installed version back when the new one does not start' {
        $before = Get-Live
        $r = Invoke-Script (Join-Path (New-BrokenPackage) 'Install.ps1')
        $r.Exit | Should -Be 1 -Because $r.Output
        $r.Output | Should -Match 'previous version is back'
        $live = Get-Live
        $live.ServiceVersion | Should -Be $version
        $live.CycleId | Should -Be $before.CycleId
        (Get-ItemProperty $productKey).Version | Should -Be $version
        (Get-ItemProperty $uninstallKey).DisplayVersion | Should -Be $version
        (Get-ItemProperty $serviceKey).DelayedAutostart | Should -Be 1
        (Invoke-Script "$app\Scripts\Repair.ps1").Exit | Should -Be 0 -Because 'every file is the one of the installed version again'
    }
}

Describe 'A setup that is interrupted while <_>' -ForEach 'saving the old files', 'placing the new files', 'starting the service' {
    BeforeEach {
        $cycle = (Get-Live).CycleId
        Stop-Setup -Package (New-BrokenPackage) -While $_
    }

    It 'is not taken for an installation, and the health remediation undoes it' {
        (Invoke-Script (Join-Path $intune 'Win32-app\Detect.ps1')).Output | Should -BeNullOrEmpty
        $h = Invoke-Script (Join-Path $intune 'Remediations\Detect-RebootManagerHealth.ps1')
        $h.Exit | Should -Be 1
        $h.Output | Should -Match 'the last setup was interrupted'
        $f = Invoke-AsIntune (Join-Path $intune 'Remediations\Remediate-RebootManagerHealth.ps1')
        $f.Exit | Should -Be 0 -Because $f.Output
        $f.Output | Should -Match 'previous version is back'
        Get-Folder | Should -Be 'RebootManager'
        (Invoke-Script "$app\Scripts\Repair.ps1").Exit | Should -Be 0 -Because 'every file is the one of the installed version again'
        (Get-Live).CycleId | Should -Be $cycle
        (Invoke-Script (Join-Path $intune 'Win32-app\Detect.ps1')).Output | Should -BeLike "*$version detected*"
    }

    It 'does not keep the next one from installing' {
        $r = Invoke-AsIntune (Join-Path $package 'Install.ps1')
        $r.Exit | Should -Be 0 -Because $r.Output
        $r.Output | Should -Match 'interrupted'
        Get-Folder | Should -Be 'RebootManager'
        $live = Get-Live
        $live.ServiceVersion | Should -Be $version
        $live.CycleId | Should -Be $cycle
        (Get-ItemProperty $uninstallKey).DisplayVersion | Should -Be $version
    }
}

Describe 'A setup that cannot go back at once' {
    It 'asks Intune to try again, is not detected, and the next one goes back first' {
        $cycle = (Get-Live).CycleId
        $setup = Start-Process $ps64 -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$(New-BrokenPackage)\Install.ps1`"" -WindowStyle Hidden -PassThru
        $null = $setup.Handle # keeps the exit code
        Wait-Until -Every 50 -Seconds 90 { Test-Path "$app.old\Scripts\Uninstall.ps1" } | Should -BeTrue
        $handle = [IO.File]::Open("$app.old\RebootManager.IPC.dll", 'Open', 'Read', 'Read')
        try {
            $setup.WaitForExit(300000) | Should -BeTrue
            $setup.ExitCode | Should -Be 1618
            (Invoke-Script (Join-Path $intune 'Win32-app\Detect.ps1')).Output | Should -BeNullOrEmpty
        }
        finally { $handle.Dispose() }
        $r = Invoke-Script (Join-Path $package 'Install.ps1')
        $r.Exit | Should -Be 0 -Because $r.Output
        (Get-Live).CycleId | Should -Be $cycle
        Get-Folder | Should -Be 'RebootManager'
    }

    It 'has the installed version running again even while its note is in use, and an uninstall then changes nothing' {
        $before = Get-Live
        $setup = Start-Process $ps64 -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$package\Install.ps1`"" -WindowStyle Hidden -PassThru
        $null = $setup.Handle # keeps the exit code
        $held = @{}
        try {
            Wait-Until -Every 50 -Seconds 90 { try { $held.File = [IO.File]::Open("$app.undo", 'Open', 'Read', 'Read') } catch { $null = $_ }; $held.File } | Should -Not -BeNullOrEmpty
            $setup.WaitForExit(600000) | Should -BeTrue
            $setup.ExitCode | Should -Be 1618
            (Get-Live).CycleId | Should -Be $before.CycleId
            $id = (Get-Service64).ProcessId
            (Invoke-Script "$app\Scripts\Uninstall.ps1").Exit | Should -Be 1618
            (Get-Service64).ProcessId | Should -Be $id
        }
        finally { if ($held.File) { $held.File.Dispose() } }
        $r = Invoke-Script "$app\Scripts\Repair.ps1"
        $r.Exit | Should -Be 0 -Because $r.Output
        Get-Folder | Should -Be 'RebootManager'
        (Get-Live).ServiceVersion | Should -Be $version
    }
}

Describe 'Where App Control or AppLocker restricts PowerShell' {
    # The variable with which PowerShell itself simulates such a computer.
    BeforeAll { [Environment]::SetEnvironmentVariable('__PSLockdownPolicy', '4', 'Machine') }
    AfterAll { [Environment]::SetEnvironmentVariable('__PSLockdownPolicy', $null, 'Machine') }

    It 'detection, health and compliance work without a signature in the <Bits>-bit PowerShell' -ForEach @(@{ Bits = 64 }, @{ Bits = 32 }) {
        $shell = $ps64
        if ($Bits -eq 32) { $shell = $ps32 }
        $probe = Join-Path $TestDrive 'mode.ps1'
        Set-Content $probe '$ExecutionContext.SessionState.LanguageMode'
        (Invoke-Script $probe -PowerShell $shell).Output | Should -Be 'ConstrainedLanguage'
        (Invoke-Script (Join-Path $intune 'Win32-app\Detect.ps1') -PowerShell $shell).Output | Should -BeLike "*$version detected*"
        $h = Invoke-Script (Join-Path $intune 'Remediations\Detect-RebootManagerHealth.ps1') -PowerShell $shell
        $h.Exit | Should -Be 0 -Because $h.Output
        (Invoke-Script (Join-Path $intune 'Remediations\Detect-RebootCompliance.ps1') -PowerShell $shell).Output | Should -Match '; Mode=\w+; Deadline='
        $c = (Invoke-Script (Join-Path $intune 'Compliance\Discovery-RebootCompliance.ps1') -PowerShell $shell).Output | ConvertFrom-Json
        foreach ($name in 'RebootManagerInstalled', 'ServiceRunning', 'PolicyValid', 'WithinMaximumUptime') { $c.$name | Should -BeTrue -Because $name }
    }

    It 'the setup says what is missing and changes nothing' {
        $id = (Get-Service64).ProcessId
        $r = Invoke-Script (Join-Path $package 'Install.ps1')
        $r.Exit | Should -Be 1
        ($r.Output -replace '\s+', ' ') | Should -Match 'App Control or AppLocker'
        (Get-Service64).ProcessId | Should -Be $id
    }
}

Describe 'Signed package' {
    It 'installs and is detected where only signed scripts may run' {
        $certificate = New-SelfSignedCertificate -Type CodeSigningCert -Subject 'CN=Reboot Manager test' -CertStoreLocation Cert:\LocalMachine\My
        foreach ($name in 'Root', 'TrustedPublisher') {
            $store = New-Object Security.Cryptography.X509Certificates.X509Store $name, 'LocalMachine'
            $store.Open('ReadWrite'); $store.Add($certificate); $store.Close()
        }
        $signed = Join-Path $TestDrive 'signed'
        [void](New-Item -ItemType Directory $signed)
        Copy-Item (Join-Path $package 'bin') $signed -Recurse
        & (Join-Path $repo 'build\Build-IntunePackage.ps1') -OutputRoot $signed -SigningCertificateThumbprint $certificate.Thumbprint -TimestampServer ''
        $LASTEXITCODE | Should -Be 0
        foreach ($script in 'package\Install.ps1', 'intune\Win32-app\Detect.ps1') {
            $out = & $ps64 -NoProfile -ExecutionPolicy AllSigned -File (Join-Path $signed $script) | Out-String
            $LASTEXITCODE | Should -Be 0 -Because "$script $out"
        }
        $out | Should -BeLike "*$version detected*"
        foreach ($file in Get-ChildItem $app -Recurse -Include *.ps1, *.psm1, RebootManager.*.exe, RebootManager.*.dll) { (Get-AuthenticodeSignature $file.FullName).Status | Should -Be 'Valid' -Because $file.Name }
    }
}

Describe 'Removal' {
    It 'with the command of the list of installed apps removes everything but logs and policy' {
        # The command line exactly as it is registered. Windows PowerShell would add quotes of its own.
        $start = New-Object Diagnostics.ProcessStartInfo 'cmd.exe', ('/d /s /c "{0}"' -f (Get-ItemProperty $uninstallKey).QuietUninstallString)
        $start.UseShellExecute = $false
        $start.RedirectStandardOutput = $true
        $process = [Diagnostics.Process]::Start($start)
        $r = $process.StandardOutput.ReadToEnd()
        $process.WaitForExit()
        $process.ExitCode | Should -Be 0 -Because $r
        Get-Service J365RebootManager -ErrorAction SilentlyContinue | Should -BeNullOrEmpty
        Get-Process RebootManager.* | Should -BeNullOrEmpty
        foreach ($gone in 'C:\Program Files\Jornada365', "$data\State", "$data\Cache", 'HKLM:\SOFTWARE\Jornada365', $uninstallKey) { Test-Path $gone | Should -BeFalse -Because $gone }
        Test-Path $policyKey | Should -BeTrue
        (Invoke-Script (Join-Path $intune 'Win32-app\Detect.ps1')).Output | Should -BeNullOrEmpty
        (Invoke-Script (Join-Path $package 'Uninstall.ps1')).Exit | Should -Be 0 -Because 'removing it again is not an error'
    }

    It 'a first installation that fails leaves nothing behind' {
        # The service of this package runs and does its work, but it is not the version that the package promises.
        $r = Invoke-Script (Join-Path (New-PackageVariant -Version '99.0.0') 'Install.ps1')
        $r.Exit | Should -Be 1
        $r.Output | Should -Match 'did not get ready'
        Get-Service J365RebootManager -ErrorAction SilentlyContinue | Should -BeNullOrEmpty
        foreach ($gone in 'C:\Program Files\Jornada365\*', 'HKLM:\SOFTWARE\Jornada365\RebootManager', $uninstallKey) { Test-Path $gone | Should -BeFalse -Because $gone }
        Get-Shortcut | Should -BeNullOrEmpty
    }

    It 'a first installation that is interrupted is undone by the next one' {
        Stop-Setup -Package (New-BrokenPackage) -While 'placing the new files'
        $r = Invoke-Script (Join-Path $package 'Install.ps1')
        $r.Exit | Should -Be 0 -Because $r.Output
        $r.Output | Should -Match 'Everything that the setup had installed was removed'
        (Get-Live).ServiceVersion | Should -Be $version
        Get-Folder | Should -Be 'RebootManager'
    }

    It 'a library that another program uses does not keep the rest, and goes the next time' {
        $other = Start-Process $ps64 -ArgumentList '-NoProfile', '-Command', "[void][Reflection.Assembly]::LoadFrom('$app\RebootManager.Core.dll'); Start-Sleep 300" -WindowStyle Hidden -PassThru
        Start-Sleep -Seconds 5
        try {
            $r = Invoke-Script (Join-Path $package 'Uninstall.ps1')
            $r.Exit | Should -Be 1618 -Because $r.Output
            foreach ($gone in $app, $productKey, $uninstallKey, "$data\State") { Test-Path $gone | Should -BeFalse -Because $gone }
            Get-Service J365RebootManager -ErrorAction SilentlyContinue | Should -BeNullOrEmpty
        }
        finally { $other | Stop-Process -Force }
        (Invoke-Script (Join-Path $package 'Uninstall.ps1')).Exit | Should -Be 0
        Test-Path 'C:\Program Files\Jornada365' | Should -BeFalse
    }

    It 'a service that another program still has open is waited for' {
        (Invoke-Script (Join-Path $package 'Install.ps1')).Exit | Should -Be 0
        $handle = (Get-Service J365RebootManager).ServiceHandle # each reading opens another one, so this one has to be kept
        try {
            $r = Invoke-Script (Join-Path $package 'Uninstall.ps1')
            $r.Exit | Should -Be 0 -Because $r.Output
            $r.Output | Should -Match 'marked for deletion'
            $r = Invoke-Script (Join-Path $package 'Install.ps1')
            $r.Exit | Should -Be 1618 -Because $r.Output
            Test-Path $app | Should -BeFalse
        }
        finally { $handle.Dispose() }
        Wait-Until { -not (Get-Service J365RebootManager -ErrorAction SilentlyContinue) } | Should -BeTrue
        (Invoke-Script (Join-Path $package 'Install.ps1')).Exit | Should -Be 0
        (Invoke-Script (Join-Path $package 'Uninstall.ps1')).Exit | Should -Be 0
    }

    It 'only says what it would do with -WhatIf' {
        (Invoke-Script (Join-Path $package 'Install.ps1')).Exit | Should -Be 0
        $r = Invoke-Script "$app\Scripts\Uninstall.ps1" '-Elevate', '-WhatIf'
        $r.Exit | Should -Be 0 -Because $r.Output
        (Get-Live).ServiceVersion | Should -Be $version
        (Invoke-Script (Join-Path $package 'Uninstall.ps1')).Exit | Should -Be 0
    }
}

Describe 'Upgrade from version 1.0.0' {
    BeforeAll {
        $v1 = Get-Version1
        $r1 = Invoke-Script (Join-Path $v1 'Install.ps1')
        $path1 = (Get-ItemProperty $serviceKey).ImagePath
        Wait-Until { (Get-ItemProperty $statusKey -ErrorAction SilentlyContinue).CycleId } | Out-Null
        $cycle = (Get-ItemProperty $statusKey).CycleId
        $files1 = @(Get-ChildItem $app -Recurse -File).Count
    }

    It 'version 1.0.0 runs' {
        $r1.Exit | Should -Be 0 -Because $r1.Output
        $cycle | Should -Not -BeNullOrEmpty
        # For the record: installed twice, version 1.0.0 registers its service without quotes.
        (Invoke-Script (Join-Path $v1 'Install.ps1')).Exit | Should -Be 0
        Write-Host ('  version 1.0.0: {0} files, service path {1}, after a second installation {2}' -f $files1, $path1, (Get-ItemProperty $serviceKey).ImagePath)
    }

    It 'gets version 1.0.0 back when the upgrade fails' {
        $r = Invoke-Script (Join-Path (New-BrokenPackage) 'Install.ps1')
        $r.Exit | Should -Be 1 -Because $r.Output
        (Get-Service J365RebootManager).Status | Should -Be 'Running'
        (Get-ItemProperty $productKey).Version | Should -Be '1.0.0'
        @(Get-ChildItem $app -Recurse -File).Count | Should -Be $files1
        Test-Path $uninstallKey | Should -BeFalse
    }

    It 'gets version 1.0.0 back when the upgrade is interrupted while <_>' -ForEach 'saving the old files', 'placing the new files', 'starting the service' {
        Stop-Setup -Package (New-BrokenPackage) -While $_
        $f = Invoke-AsIntune (Join-Path $intune 'Remediations\Remediate-RebootManagerHealth.ps1')
        $f.Exit | Should -Be 0 -Because $f.Output
        (Get-Service J365RebootManager).Status | Should -Be 'Running'
        (Get-ItemProperty $productKey).Version | Should -Be '1.0.0'
        @(Get-ChildItem $app -Recurse -File).Count | Should -Be $files1
        Get-Folder | Should -Be 'RebootManager'
    }

    It 'keeps the cycle and removes the files of version 1.0.0' {
        $r = Invoke-AsIntune (Join-Path $package 'Install.ps1')
        $r.Exit | Should -Be 0 -Because $r.Output
        $live = Get-Live
        $live.ServiceVersion | Should -Be $version
        $live.CycleId | Should -Be $cycle
        $listed = (Get-Content "$app\Scripts\manifest.json" -Raw | ConvertFrom-Json).files.path | Where-Object { $_ -notlike 'Install.ps1' }
        @(Get-ChildItem $app -Recurse -File).Count | Should -Be (@($listed).Count + 1) # and the manifest itself
        (Get-ItemProperty $serviceKey).ImagePath | Should -Be ('"{0}\RebootManager.Service.exe"' -f $app)
        (Invoke-Script (Join-Path $intune 'Remediations\Detect-RebootManagerHealth.ps1')).Exit | Should -Be 0
    }

    It 'is removed with all its data on request' {
        $r = Invoke-Script (Join-Path $package 'Uninstall.ps1') '-RemoveAllData'
        $r.Exit | Should -Be 0 -Because $r.Output
        Test-Path 'C:\ProgramData\Jornada365' | Should -BeFalse
        [Diagnostics.EventLog]::SourceExists('Jornada365-RebootManager') | Should -BeFalse
    }
}
