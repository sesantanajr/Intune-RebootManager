#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.5.0' }
# Building blocks of the installer, on temporary folders and a temporary key of the current user. No administrator rights, nothing is installed.

BeforeAll {
    $repo = Resolve-Path (Join-Path $PSScriptRoot '..\..')
    Import-Module (Join-Path $repo 'scripts\Common\RebootManager.Common.psm1') -Force
    Import-Module (Join-Path $repo 'scripts\Common\RebootManager.Setup.psm1') -Force
    $me = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    $key = 'HKCU:\Software\RebootManager.Tests\Setup'

    function New-Tree([string]$Root, [hashtable]$Files) {
        foreach ($name in $Files.Keys) {
            $file = Join-Path $Root $name
            [void][IO.Directory]::CreateDirectory((Split-Path $file -Parent))
            [IO.File]::WriteAllText($file, $Files[$name])
        }
    }

    function Get-Tree([string]$Root) {
        $base = (Get-Item -LiteralPath $Root).FullName
        (Get-ChildItem -LiteralPath $Root -Recurse -File | Sort-Object FullName | ForEach-Object { '{0}={1}' -f $_.FullName.Substring($base.Length + 1), [IO.File]::ReadAllText($_.FullName) }) -join '; '
    }

    function New-Package([string]$Root, [string]$Version = '2.0.0') {
        New-Tree $Root @{
            'bin\RebootManager.Service.exe' = "service $Version"; 'bin\lib\a.dll' = 'a'; 'Scripts\RebootManager.Common.psm1' = 'module'
            'Install.ps1' = 'install'; 'Uninstall.ps1' = 'uninstall'; 'Repair.ps1' = 'repair'; 'Assets\logo.png' = 'logo'
        }
        $files = Get-ChildItem -LiteralPath $Root -Recurse -File | ForEach-Object {
            @{ path = $_.FullName.Substring($Root.Length + 1); sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() }
        }
        @{ version = $Version; files = @($files) } | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath (Join-Path $Root 'manifest.json')
    }
}

AfterAll {
    Remove-Item 'HKCU:\Software\RebootManager.Tests' -Recurse -Force -ErrorAction SilentlyContinue
}

Describe 'Requirements of the computer' {
    It '<Name>' -ForEach @(
        @{ Name = 'accepts Windows 10 1809 with its own .NET Framework'; Build = 17763; Arch = 'AMD64'; Net = 461814; Free = 1GB; Expected = $null }
        @{ Name = 'accepts Windows 11 on ARM64'; Build = 22000; Arch = 'ARM64'; Net = 528449; Free = 1GB; Expected = $null }
        @{ Name = 'refuses Windows 10 1803'; Build = 17134; Arch = 'AMD64'; Net = 461808; Free = 1GB; Expected = '*1809*17134*' }
        @{ Name = 'refuses Windows 10 on ARM64'; Build = 19045; Arch = 'ARM64'; Net = 528372; Free = 1GB; Expected = '*Windows 11*19045*' }
        @{ Name = 'refuses 32-bit Windows'; Build = 19045; Arch = 'x86'; Net = 528372; Free = 1GB; Expected = '*64-bit*' }
        @{ Name = 'refuses .NET Framework 4.7.1'; Build = 17763; Arch = 'AMD64'; Net = 461308; Free = 1GB; Expected = '*4.7.2*' }
        @{ Name = 'refuses a computer without .NET Framework 4'; Build = 17763; Arch = 'AMD64'; Net = 0; Free = 1GB; Expected = '*4.7.2*' }
        @{ Name = 'refuses a full disk'; Build = 17763; Arch = 'AMD64'; Net = 461808; Free = 10MB; Expected = '*free*' }
    ) {
        $facts = [pscustomobject]@{ Build = $Build; Architecture = $Arch; NetRelease = $Net; FreeBytes = [long]$Free }
        $problems = @(Get-RmPrerequisiteProblem -Facts $facts)
        if ($Expected) { $problems.Count | Should -Be 1; $problems[0] | Should -BeLike $Expected } else { $problems | Should -BeNullOrEmpty }
    }

    It 'reads the facts of this computer' {
        $facts = Get-RmSystemFacts
        $facts.Build | Should -BeGreaterThan 17000
        $facts.Architecture | Should -BeIn @('AMD64', 'ARM64')
        $facts.NetRelease | Should -BeGreaterThan 461000
        $facts.FreeBytes | Should -BeGreaterThan 0
    }
}

Describe 'Package' {
    BeforeEach {
        $pkg = Join-Path $TestDrive ('pkg-' + [guid]::NewGuid().ToString('N'))
        New-Package $pkg
        $target = Join-Path $TestDrive ('new-' + [guid]::NewGuid().ToString('N'))
    }

    It 'accepts a package whose files match the manifest and rejects tampering and traversal' {
        $pkg = Join-Path $TestDrive 'small'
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

    It 'copies only the files of the manifest, in the layout of the installation' {
        New-Tree $pkg @{ 'bin\planted.dll' = 'not in the manifest' }
        $manifest = Test-RmPackageManifest -PackageRoot $pkg
        $bytes = Copy-RmPackage -PackageRoot $pkg -Manifest $manifest -Destination $target
        $names = Get-ChildItem -LiteralPath $target -Recurse -File | ForEach-Object { $_.FullName.Substring($target.Length + 1) } | Sort-Object
        $names -join ' ' | Should -Be 'lib\a.dll RebootManager.Service.exe Scripts\manifest.json Scripts\RebootManager.Common.psm1 Scripts\Repair.ps1 Scripts\Uninstall.ps1'
        $bytes | Should -BeGreaterThan 0
    }

    It 'does not take over the mark of a download, with which .NET Framework may refuse a library' {
        Get-ChildItem -LiteralPath $pkg -Recurse -File | ForEach-Object { Set-Content -LiteralPath $_.FullName -Stream Zone.Identifier -Value '[ZoneTransfer]', 'ZoneId=3' }
        $manifest = Test-RmPackageManifest -PackageRoot $pkg
        [void](Copy-RmPackage -PackageRoot $pkg -Manifest $manifest -Destination $target)
        $files = @(Get-ChildItem -LiteralPath $target -Recurse -File)
        $files.Count | Should -BeGreaterThan 0
        @($files | Get-Item -Stream Zone.Identifier -ErrorAction SilentlyContinue) | Should -BeNullOrEmpty
    }

    It 'refuses a copy that is not the verified file' {
        $manifest = Test-RmPackageManifest -PackageRoot $pkg
        [IO.File]::WriteAllText((Join-Path $pkg 'bin\lib\a.dll'), 'changed after the verification')
        { Copy-RmPackage -PackageRoot $pkg -Manifest $manifest -Destination $target } | Should -Throw '*lib\a.dll*'
    }

    It 'finds installed files that are damaged or missing' {
        $manifest = Test-RmPackageManifest -PackageRoot $pkg
        [void](Copy-RmPackage -PackageRoot $pkg -Manifest $manifest -Destination $target)
        @(Test-RmInstalledFiles -InstallDir $target).Count | Should -Be 0
        [IO.File]::WriteAllText((Join-Path $target 'RebootManager.Service.exe'), 'damaged')
        [IO.File]::Delete((Join-Path $target 'lib\a.dll'))
        (Test-RmInstalledFiles -InstallDir $target | Sort-Object) -join ' ' | Should -Be 'lib\a.dll RebootManager.Service.exe'
    }
}

Describe 'Replacing the files of an installation' {
    BeforeEach {
        $root = Join-Path $TestDrive ([guid]::NewGuid().ToString('N'))
        $app, $new, $old = 'app', 'new', 'old' | ForEach-Object { Join-Path $root $_ }
        New-Tree $app @{ 'a.txt' = 'a1'; 'only-in-old.txt' = 'x1'; 'Scripts\s.txt' = 's1' }
        New-Tree $new @{ 'a.txt' = 'a2'; 'only-in-new.txt' = 'y2'; 'Scripts\s.txt' = 's2' }
        $before = Get-Tree $app
        $after = Get-Tree $new
        $running = @()
    }

    AfterEach {
        $running | ForEach-Object { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue }
    }

    It 'leaves exactly the files of the new version, and the old ones aside' {
        Switch-RmFolder -New $new -Target $app -Old $old
        Get-Tree $app | Should -Be $after
        Get-Tree $old | Should -Be $before
    }

    It 'installs where there was nothing' {
        Remove-Item $app -Recurse -Force
        Switch-RmFolder -New $new -Target $app -Old $old
        Get-Tree $app | Should -Be $after
    }

    It 'works while a program of the old version runs and a console is open in the folder' {
        $exe = Join-Path $app 'tool.exe'
        Copy-Item "$env:SystemRoot\System32\PING.EXE" $exe
        $running = @(
            Start-Process $exe -ArgumentList '-n', '60', '127.0.0.1' -WindowStyle Hidden -PassThru -WorkingDirectory $env:SystemRoot
            Start-Process "$env:SystemRoot\System32\PING.EXE" -ArgumentList '-n', '60', '127.0.0.1' -WindowStyle Hidden -PassThru -WorkingDirectory (Join-Path $app 'Scripts')
        )
        Start-Sleep -Seconds 1
        Switch-RmFolder -New $new -Target $app -Old $old
        Get-Tree $app | Should -Be $after
        $running | ForEach-Object { $_.HasExited | Should -BeFalse }
        $running | ForEach-Object { Stop-Process -Id $_.Id -Force; $_.WaitForExit() }
        Remove-RmFolder -Path $old | Should -BeTrue
    }

    It 'gives up when a file stays in use, asks Intune to try again, and can be undone' {
        $files = Get-RmFileName -Path $app
        $handle = [IO.File]::Open((Join-Path $app 'only-in-old.txt'), 'Open', 'Read', 'Read')
        try {
            $failure = $null
            try { Switch-RmFolder -New $new -Target $app -Old $old -TimeoutSeconds 1 } catch { $failure = $_ }
            $failure.Exception.Message | Should -BeLike '*only-in-old.txt*in use*'
            $failure.Exception.Data['ExitCode'] | Should -Be 1618
            Restore-RmFolder -File $files -New $new -Target $app -Old $old
        }
        finally { $handle.Dispose() }
        Get-Tree $app | Should -Be $before
        Get-Tree $new | Should -Be $after
    }

    It 'can be undone from every point at which it was interrupted, and so can the undoing' {
        # The scripts that undo it are in the new version, and may be in the old one too.
        New-Tree $app @{ 'Scripts\RebootManager.Common.psm1' = 'c1'; 'Scripts\RebootManager.Setup.psm1' = 'm1'; 'Scripts\Repair.ps1' = 'r1' }
        New-Tree $new @{ 'Scripts\RebootManager.Common.psm1' = 'c2'; 'Scripts\RebootManager.Setup.psm1' = 'm2'; 'Scripts\Repair.ps1' = 'r2' }
        $before = Get-Tree $app
        $after = Get-Tree $new
        $files = @(Get-RmFileName -Path $app)
        $points = @($files | ForEach-Object { Join-Path $app $_ }) + @(Get-RmFileName -Path $new | ForEach-Object { Join-Path $new $_ })

        function Step-UntilHeld([string]$Held, [scriptblock]$Step) {
            # A file that somebody else has open stops the work at a definite point, as an interruption does.
            $handle = $null
            if (Test-Path -LiteralPath $Held) { $handle = [IO.File]::Open($Held, 'Open', 'Read', 'Read') }
            try { & $Step } catch { $_.Exception.Data['ExitCode'] | Should -Be 1618 -Because $_.Exception.Message }
            finally { if ($handle) { $handle.Dispose() } }
            foreach ($name in 'RebootManager.Common.psm1', 'RebootManager.Setup.psm1', 'Repair.ps1') { [IO.File]::Exists("$new\Scripts\$name") | Should -BeTrue -Because "$name undoes it ($Held)" }
        }

        foreach ($first in $points) {
            foreach ($second in @(Get-RmFileName -Path $new) + $files | Select-Object -Unique) {
                Step-UntilHeld $first { Switch-RmFolder -New $new -Target $app -Old $old -TimeoutSeconds 0 }
                foreach ($folder in $app, $old) { Step-UntilHeld (Join-Path $folder $second) { Restore-RmFolder -File $files -New $new -Target $app -Old $old -TimeoutSeconds 0 } }
                Restore-RmFolder -File $files -New $new -Target $app -Old $old
                Get-Tree $app | Should -Be $before -Because "it stopped at $first and at $second"
                Get-Tree $new | Should -Be $after -Because "it stopped at $first and at $second"
            }
        }
    }

    It 'waits for a file that is in use only for a moment' {
        $file = Join-Path $app 'a.txt'
        $job = Start-Job -ArgumentList $file -ScriptBlock { param($f) $h = [IO.File]::Open($f, 'Open', 'Read', 'Read'); 'open'; Start-Sleep -Seconds 3; $h.Dispose() }
        while (-not (Receive-Job $job -Keep)) { Start-Sleep -Milliseconds 100 }
        Switch-RmFolder -New $new -Target $app -Old $old -TimeoutSeconds 20
        Get-Tree $app | Should -Be $after
        $job | Wait-Job | Remove-Job
    }

    It 'without a new version only moves the files away' {
        Switch-RmFolder -Target $app -Old $old
        Get-RmFileName -Path $app | Should -BeNullOrEmpty
        Get-Tree $old | Should -Be $before
    }
}

Describe 'Deleting a folder' {
    It 'deletes everything that is not in use, and what was in use the next time' {
        $folder = Join-Path $TestDrive ([guid]::NewGuid().ToString('N'))
        New-Tree $folder @{ 'a.txt' = '1'; 'b.txt' = '2'; 'c\d.txt' = '3' }
        $handle = [IO.File]::Open((Join-Path $folder 'a.txt'), 'Open', 'Read', 'Read')
        try { Remove-RmFolder -Path $folder -TimeoutSeconds 0 | Should -BeFalse } finally { $handle.Dispose() }
        Get-Tree $folder | Should -Be 'a.txt=1'
        Remove-RmFolder -Path $folder -TimeoutSeconds 0 | Should -BeTrue
        Test-Path $folder | Should -BeFalse
    }
}

Describe 'A setup that failed or was interrupted' {
    BeforeEach {
        Remove-Item $key -Recurse -Force -ErrorAction SilentlyContinue
        $app = Join-Path $TestDrive ([guid]::NewGuid().ToString('N') + '\Product')
        $paths = [pscustomobject]@{
            InstallDir = $app; SetupUndo = "$app.undo"; ScriptsDir = "$app\Scripts"; AgentExe = "$app\RebootManager.UI.exe"; ServiceName = 'J365RebootManager'
            ServiceDisplay = 'Jornada 365 Reboot Manager'; ProductKey = "$key\Product"; UninstallKey = "$key\App"
        }
        $service = [pscustomobject]@{ Status = 'Running'; StartType = 'Automatic' }
        Mock Get-RmPaths -ModuleName RebootManager.Setup { $paths }
        Mock Get-Service -ModuleName RebootManager.Setup { $service }
        foreach ($name in 'Stop-RmProduct', 'Register-RmService', 'Unregister-RmService', 'Start-RmService', 'Set-Service', 'Unregister-RmNotification') { Mock $name -ModuleName RebootManager.Setup { } }
        # The account that runs the test may not be elevated: it gets access too.
        InModuleScope RebootManager.Setup -Parameters @{ Entry = "(A;;FA;;;$me)" } { param($Entry) $script:RmNoteSddl = $script:RmNoteSddl.Replace($Entry, '') + $Entry }

        # Version 1.5.0 is installed, version 2.0.0 is prepared next to it.
        New-Tree $app @{ 'a.txt' = 'a1'; 'only-in-old.txt' = 'x1'; 'Scripts\s.txt' = 's1' }
        New-Tree "$app.new" @{ 'a.txt' = 'a2'; 'only-in-new.txt' = 'y2'; 'Scripts\s.txt' = 's2' }
        Set-RmValues -Key $paths.ProductKey -Values @{ Version = '1.5.0'; ShortcutPath = 'not of the installer' }
        Set-RmValues -Key $paths.UninstallKey -Values (Get-RmUninstallEntry -Version '1.5.0' -Bytes 5000000)
        $before = Get-Tree $app

        function Step-Setup {
            Switch-RmFolder -New "$app.new" -Target $app -Old "$app.old"
            Set-RmValues -Key $paths.ProductKey -Values @{ Version = '2.0.0'; InstallPath = $app }
            Set-RmValues -Key $paths.UninstallKey -Values (Get-RmUninstallEntry -Version '2.0.0' -Bytes 2000000)
        }
    }

    It 'gives the files, the registration and the service back' {
        Save-RmUndo
        Step-Setup
        Undo-RmSetup
        Get-Tree $app | Should -Be $before
        $product = Get-ItemProperty $paths.ProductKey
        $product.Version | Should -Be '1.5.0'
        $product.ShortcutPath | Should -Be 'not of the installer'
        $product.PSObject.Properties.Name | Should -Not -Contain 'InstallPath'
        (Get-ItemProperty $paths.UninstallKey).DisplayVersion | Should -Be '1.5.0'
        (Get-Item $paths.UninstallKey).GetValueKind('NoModify') | Should -Be 'DWord'
        Should -Invoke Register-RmService -ModuleName RebootManager.Setup -Exactly 1
        Should -Invoke Start-RmService -ModuleName RebootManager.Setup -Exactly 1
        Should -Invoke Unregister-RmService -ModuleName RebootManager.Setup -Exactly 0
        Should -Invoke Set-Service -ModuleName RebootManager.Setup -Exactly 0
        Test-Path $paths.SetupUndo | Should -BeFalse
    }

    It 'gives a service its start type back when an administrator had changed it' {
        $service.StartType = 'Disabled'
        Save-RmUndo
        Step-Setup
        Undo-RmSetup
        Should -Invoke Set-Service -ModuleName RebootManager.Setup -Exactly 1 -ParameterFilter { $StartupType -eq 'Disabled' }
    }

    It 'writes a note that only SYSTEM and the administrators can open' {
        Save-RmUndo
        $security = [IO.File]::GetAccessControl($paths.SetupUndo)
        $security.AreAccessRulesProtected | Should -BeTrue
        $security.GetAccessRules($true, $true, [Security.Principal.SecurityIdentifier]).IdentityReference.Value | Sort-Object | Should -Be (@('S-1-5-18', 'S-1-5-32-544', $me) | Sort-Object)
    }

    It 'has the previous version running again even while the note cannot be deleted' {
        Save-RmUndo
        Step-Setup
        $handle = [IO.File]::Open($paths.SetupUndo, 'Open', 'Read', 'Read')
        try {
            $failure = $null
            try { Undo-RmSetup -TimeoutSeconds 1 } catch { $failure = $_ }
            $failure.Exception.Data['ExitCode'] | Should -Be 1618
        }
        finally { $handle.Dispose() }
        Get-Tree $app | Should -Be $before
        Should -Invoke Start-RmService -ModuleName RebootManager.Setup -Exactly 1
        Undo-RmSetup
        Get-Tree $app | Should -Be $before
        Test-Path $paths.SetupUndo | Should -BeFalse
    }

    It 'does not start a service that did not run before' {
        $service.Status = 'Stopped'
        Save-RmUndo
        Step-Setup
        Undo-RmSetup
        Should -Invoke Register-RmService -ModuleName RebootManager.Setup -Exactly 1
        Should -Invoke Start-RmService -ModuleName RebootManager.Setup -Exactly 0
    }

    It 'leaves nothing behind when there was no version before' {
        Remove-Item $app, $key -Recurse -Force
        $service = $null
        Save-RmUndo
        Step-Setup
        Undo-RmSetup
        foreach ($gone in $app, $paths.ProductKey, $paths.UninstallKey, $paths.SetupUndo) { Test-Path $gone | Should -BeFalse -Because $gone }
        Should -Invoke Unregister-RmService -ModuleName RebootManager.Setup -Exactly 1
        Should -Invoke Unregister-RmNotification -ModuleName RebootManager.Setup -Exactly 1
        Should -Invoke Register-RmService -ModuleName RebootManager.Setup -Exactly 0
    }

    It 'can be undone later when a file is in use now' {
        Save-RmUndo
        Step-Setup
        $handle = [IO.File]::Open("$app.old\only-in-old.txt", 'Open', 'Read', 'Read')
        try {
            $failure = $null
            try { Undo-RmSetup -TimeoutSeconds 1 } catch { $failure = $_ }
            $failure.Exception.Data['ExitCode'] | Should -Be 1618
        }
        finally { $handle.Dispose() }
        Should -Invoke Start-RmService -ModuleName RebootManager.Setup -Exactly 0 -Because 'half of the files are missing'
        (Get-ItemProperty $paths.ProductKey).Version | Should -Be '1.5.0' -Because 'nobody may take the new version for installed'
        Undo-RmSetup
        Get-Tree $app | Should -Be $before
        Should -Invoke Start-RmService -ModuleName RebootManager.Setup -Exactly 1
    }

    It 'does not block the next setup when the service of the previous version does not start' {
        Mock Start-RmService -ModuleName RebootManager.Setup { throw 'timeout' }
        Save-RmUndo
        Step-Setup
        Undo-RmSetup
        Get-Tree $app | Should -Be $before
        Test-Path $paths.SetupUndo | Should -BeFalse
    }

    It 'had changed nothing when its note is incomplete' {
        Save-RmUndo
        $text = [IO.File]::ReadAllText($paths.SetupUndo)
        foreach ($length in 0, 200) {
            [IO.File]::WriteAllText($paths.SetupUndo, $text.Substring(0, $length))
            Undo-RmSetup
            Test-Path $paths.SetupUndo | Should -BeFalse
        }
        Get-Tree $app | Should -Be $before
        Should -Invoke Stop-RmProduct -ModuleName RebootManager.Setup -Exactly 0
    }

    It 'cannot be undone after it was completed' {
        Save-RmUndo
        Step-Setup
        Remove-RmUndo
        Undo-RmSetup
        [IO.File]::ReadAllText("$app\a.txt") | Should -Be 'a2'
        Should -Invoke Stop-RmProduct -ModuleName RebootManager.Setup -Exactly 0
    }
}

Describe 'One setup at a time' {
    It 'refuses a second one until the first one ends' {
        InModuleScope RebootManager.Setup -Parameters @{ Dir = (Join-Path $TestDrive 'Vendor\Product') } {
            param($Dir)
            Mock Get-RmPaths { [pscustomobject]@{ InstallDir = $Dir; SetupLock = $Dir + '.setup' } }
            $first = Enter-RmSetup -TimeoutSeconds 0
            $first | Should -Not -BeNullOrEmpty
            Enter-RmSetup -TimeoutSeconds 1 | Should -BeNullOrEmpty
            Test-Path -LiteralPath ($Dir + '.setup') | Should -BeTrue
            $first.Dispose()
            Test-Path -LiteralPath ($Dir + '.setup') | Should -BeFalse
            $second = Enter-RmSetup -TimeoutSeconds 0
            $second | Should -Not -BeNullOrEmpty
            $second.Dispose()
        }
    }
}

Describe 'Registration' {
    BeforeEach { Remove-Item $key -Recurse -Force -ErrorAction SilentlyContinue }

    It 'puts back the values that were there, and only those' {
        New-Item $key -Force | Out-Null
        Set-ItemProperty $key -Name Version -Value '1.0.0'
        Set-ItemProperty $key -Name Other -Value 'not of the installer'
        $saved = Get-RmValues -Key $key -Name Version, InstallPath
        Set-RmValues -Key $key -Values @{ Version = '2.0.0'; InstallPath = 'C:\x' }
        (Get-ItemProperty $key).Version | Should -Be '2.0.0'
        Restore-RmValues -Key $key -Name Version, InstallPath -Values $saved
        $now = Get-ItemProperty $key
        $now.Version | Should -Be '1.0.0'
        $now.Other | Should -Be 'not of the installer'
        $now.PSObject.Properties.Name | Should -Not -Contain 'InstallPath'
    }

    It 'removes a key that did not exist' {
        $saved = Get-RmValues -Key $key -Name Version
        $saved | Should -BeNullOrEmpty
        Set-RmValues -Key $key -Values @{ Version = '2.0.0'; NoModify = 1 }
        (Get-Item $key).GetValueKind('NoModify') | Should -Be 'DWord'
        Restore-RmValues -Key $key -Name Version, NoModify -Values $saved
        Test-Path $key | Should -BeFalse
    }

    It 'describes the application for Apps and features' {
        $e = Get-RmUninstallEntry -Version '2.0.0' -Bytes 2200000
        $e.DisplayName | Should -Be 'Jornada 365 Reboot Manager'
        $e.DisplayVersion | Should -Be '2.0.0'
        $e.EstimatedSize | Should -Be 2148
        $e.QuietUninstallString | Should -Be ('"{0}\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "{1}\Jornada365\RebootManager\Scripts\Uninstall.ps1"' -f $env:SystemRoot, $env:ProgramW6432)
        $e.UninstallString | Should -Be ($e.QuietUninstallString + ' -Elevate')
    }

    It 'writes the date as Windows expects it, also where another calendar is used' {
        $culture = [Threading.Thread]::CurrentThread.CurrentCulture
        try {
            [Threading.Thread]::CurrentThread.CurrentCulture = 'th-TH'
            (Get-RmUninstallEntry -Version '2.0.0' -Bytes 1).InstallDate | Should -BeLike ('{0}????' -f [datetime]::Now.Year)
        }
        finally { [Threading.Thread]::CurrentThread.CurrentCulture = $culture }
    }
}

Describe 'Waiting for the service' {
    BeforeEach {
        Mock Start-Sleep -ModuleName RebootManager.Setup { }
        Mock Get-Service -ModuleName RebootManager.Setup { [pscustomobject]@{ Status = 'Running' } }
    }

    It 'is satisfied when the new version answers after its first evaluation' {
        InModuleScope RebootManager.Setup {
            $script:answers = New-Object Collections.Queue
            '2|{"ServiceReachable":false}', '0|{"ServiceVersion":"2.0.0","State":"Starting"}', '0|{"ServiceVersion":"2.0.0","State":"Monitoring"}' | ForEach-Object { $script:answers.Enqueue($_) }
            Mock Invoke-RmDiagnostics { $code, $text = $script:answers.Dequeue() -split '\|', 2; [pscustomobject]@{ ExitCode = [int]$code; Output = $text } }
            Wait-RmServiceReady -Version '2.0.0' -TimeoutSeconds 30
            $script:answers.Count | Should -Be 0
        }
    }

    It 'fails at once when the service stopped' {
        InModuleScope RebootManager.Setup {
            Mock Get-Service { [pscustomobject]@{ Status = 'Stopped' } }
            Mock Invoke-RmDiagnostics { throw 'not reached' }
            { Wait-RmServiceReady -Version '2.0.0' -TimeoutSeconds 30 } | Should -Throw '*stopped*'
        }
    }

    It 'fails when another version answers' {
        InModuleScope RebootManager.Setup {
            Mock Invoke-RmDiagnostics { [pscustomobject]@{ ExitCode = 0; Output = '{"ServiceVersion":"1.9.0","State":"Monitoring"}' } }
            { Wait-RmServiceReady -Version '2.0.0' -TimeoutSeconds 1 } | Should -Throw '*1.9.0*'
        }
    }
}

Describe 'Stopping the product' {
    It 'does not change a service that Windows is about to delete' {
        Mock Get-RmPaths -ModuleName RebootManager.Setup { [pscustomobject]@{ ServiceName = 'J365RebootManager'; InstallDir = 'C:\nowhere' } }
        Mock Get-CimInstance -ModuleName RebootManager.Setup { [pscustomobject]@{ State = 'Stopped' } }
        Mock Get-Process -ModuleName RebootManager.Setup { }
        Mock Set-Service -ModuleName RebootManager.Setup { }
        foreach ($case in @(@($true, 0), @($false, 1))) {
            $pending, $calls = $case
            Mock Test-RmServiceDeletePending -ModuleName RebootManager.Setup { $pending }
            Stop-RmProduct
            Should -Invoke Set-Service -ModuleName RebootManager.Setup -Exactly $calls
        }
    }
}

Describe 'Starting the service' {
    It 'tries again when Windows gave up waiting, and reports the last error' {
        InModuleScope RebootManager.Setup {
            Mock Start-Sleep { }
            $script:left = 2
            Mock Start-Service { if ($script:left-- -gt 0) { throw 'timeout' } }
            Start-RmService
            Should -Invoke Start-Service -Exactly 3
            Mock Start-Service { throw 'timeout' }
            { Start-RmService -Attempts 2 } | Should -Throw 'timeout'
        }
    }
}

Describe 'Data folder' {
    BeforeEach {
        $vendor = Join-Path $TestDrive ([guid]::NewGuid().ToString('N'))
        $data = Join-Path $vendor 'Product'
        $elsewhere = Join-Path $TestDrive ([guid]::NewGuid().ToString('N'))
        New-Tree $elsewhere @{ 'precious.txt' = 'not ours'; 'deep\precious.txt' = 'not ours' }
        foreach ($file in "$elsewhere\precious.txt", "$elsewhere\deep\precious.txt") { & icacls.exe $file /grant '*S-1-1-0:R' /Q | Out-Null }

        $folders = [pscustomobject]@{ DataDir = $data; AssetsDir = "$data\Assets"; StateDir = "$data\State"; CacheDir = "$data\Cache"; LogsDir = "$data\Logs"; DiagnosticsDir = "$data\Diagnostics" }
        Mock Get-RmPaths -ModuleName RebootManager.Setup { $folders }
        # The account that runs the test may not be elevated: it gets access and counts as trusted.
        Mock Test-RmTrustedFolder -ModuleName RebootManager.Setup {
            $item = Get-Item -LiteralPath $Path -Force
            $item.PSIsContainer -and -not ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)
        }
        InModuleScope RebootManager.Setup -Parameters @{ Entry = "(A;OICI;FA;;;$me)" } {
            param($Entry)
            foreach ($name in 'RmVendorSddl', 'RmDataSddl') { Set-Variable $name -Scope Script -Value ((Get-Variable $name -ValueOnly).Replace($Entry, '') + $Entry) }
        }

        function Get-Sddl([string[]]$Path) { ($Path | ForEach-Object { (Get-Acl -LiteralPath $_).Sddl }) -join ' ' }
        $foreign = "$elsewhere", "$elsewhere\precious.txt", "$elsewhere\deep", "$elsewhere\deep\precious.txt"
        $before = Get-Sddl $foreign
    }

    AfterEach {
        Get-Tree $elsewhere | Should -Be 'deep\precious.txt=not ours; precious.txt=not ours'
        Get-Sddl $foreign | Should -Be $before -Because 'the permissions of other folders are not changed through a link'
    }

    It 'is created closed to users, with everything below it' {
        Protect-RmDataFolder
        $users = New-Object Security.Principal.SecurityIdentifier 'S-1-5-32-545'
        foreach ($name in 'Assets', 'Cache', 'State', 'Logs', 'Diagnostics') {
            $rules = @([IO.Directory]::GetAccessControl("$data\$name").GetAccessRules($true, $true, [Security.Principal.SecurityIdentifier]) | Where-Object { $_.IdentityReference -eq $users })
            $rules.Count | Should -Be $(if ($name -in 'Assets', 'Cache') { 1 } else { 0 }) -Because $name
        }
    }

    It 'gets its permissions back on every level, and keeps its content' {
        Protect-RmDataFolder
        New-Tree $data @{ 'State\state.json' = 'kept'; 'Logs\old\deep\log.txt' = 'kept' }
        foreach ($item in "$data\State", "$data\Logs\old", "$data\Logs\old\deep\log.txt") { & icacls.exe $item /grant '*S-1-1-0:F' /Q | Out-Null }
        Protect-RmDataFolder
        Get-Sddl "$data\State", "$data\Logs\old", "$data\Logs\old\deep\log.txt" | Should -Not -Match ';;;WD\)'
        Get-Tree $data | Should -Be 'Logs\old\deep\log.txt=kept; State\state.json=kept'
    }

    It 'does not use a folder that is a link: it is put aside' {
        New-Item -ItemType Junction -Path $vendor -Target $elsewhere | Out-Null
        Protect-RmDataFolder
        (Get-Item -LiteralPath $vendor).LinkType | Should -BeNullOrEmpty
        $aside = @(Get-ChildItem -LiteralPath $TestDrive -Directory | Where-Object { $_.Name -like ((Split-Path $vendor -Leaf) + '.untrusted-*') })
        $aside.Count | Should -Be 1
        [IO.Directory]::Delete($aside[0].FullName) # the link only
    }

    It 'does not use what is in the place of one of its folders either' {
        New-Item -ItemType Directory $data | Out-Null
        New-Item -ItemType Junction -Path "$data\State" -Target $elsewhere | Out-Null
        [IO.File]::WriteAllText("$data\Cache", 'a file')
        Protect-RmDataFolder
        foreach ($name in 'State', 'Cache') { $item = Get-Item -LiteralPath "$data\$name"; $item.PSIsContainer | Should -BeTrue; $item.LinkType | Should -BeNullOrEmpty }
        [IO.Directory]::Delete((Get-Item "$data\State.untrusted-*").FullName) # the link only
    }

    It 'loses the links below it, on every level' {
        Protect-RmDataFolder
        New-Tree $data @{ 'Logs\old\log.txt' = 'kept' }
        foreach ($link in 'State\link', 'Logs\old\link') { New-Item -ItemType Junction -Path "$data\$link" -Target $elsewhere | Out-Null }
        Protect-RmDataFolder
        foreach ($link in 'State\link', 'Logs\old\link') { Test-Path "$data\$link" | Should -BeFalse -Because $link }
        Get-Tree $data | Should -Be 'Logs\old\log.txt=kept'
    }

    It 'takes no right away in the folders of other products, but nobody can create one next to it' {
        [void](New-Item -ItemType Directory $vendor)
        $acl = Get-Acl -LiteralPath $vendor
        $acl.SetSecurityDescriptorSddlForm("D:PAI(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICIIO;GA;;;CO)(A;OICI;0x1200a9;;;BU)(A;CI;DCLCRPCR;;;BU)(A;OICI;FA;;;$me)", 'Access') # as Windows gives them in ProgramData
        [IO.Directory]::SetAccessControl($vendor, $acl)
        New-Tree $vendor @{ 'Other\log.txt' = 'x' }
        $other = Get-Sddl "$vendor\Other", "$vendor\Other\log.txt"
        Protect-RmDataFolder
        Get-Sddl "$vendor\Other", "$vendor\Other\log.txt" | Should -Be $other
        $users = @((Get-Acl -LiteralPath $vendor).GetAccessRules($true, $true, [Security.Principal.SecurityIdentifier]) |
                Where-Object { $_.IdentityReference.Value -eq 'S-1-5-32-545' -and -not ($_.PropagationFlags -band [Security.AccessControl.PropagationFlags]::InheritOnly) })
        $users.FileSystemRights | Should -Be 'ReadAndExecute, Synchronize'
    }

    It 'asks Intune to try again when a folder that has to be put aside is in use' {
        New-Tree $vendor @{ 'held.txt' = 'x' }
        Mock Test-RmTrustedFolder -ModuleName RebootManager.Setup { $false }
        $handle = [IO.File]::Open("$vendor\held.txt", 'Open', 'Read', 'Read')
        try {
            $failure = $null
            try { Protect-RmDataFolder } catch { $failure = $_ }
            $failure.Exception.Data['ExitCode'] | Should -Be 1618
        }
        finally { $handle.Dispose() }
    }

    It 'trusts only real folders of SYSTEM and the administrators' {
        Test-RmTrustedFolder -Path $env:ProgramData | Should -BeTrue
        Test-RmTrustedFolder -Path (Join-Path $env:SystemRoot 'win.ini') | Should -BeFalse # a file
        Test-RmTrustedFolder -Path $vendor | Should -BeFalse # does not exist
        New-Item -ItemType Junction -Path $vendor -Target $env:ProgramData | Out-Null
        Test-RmTrustedFolder -Path $vendor | Should -BeFalse # a link, even to a trusted folder
        [IO.Directory]::Delete($vendor)
        [void][IO.Directory]::CreateDirectory($vendor)
        $owner = [IO.Directory]::GetAccessControl($vendor).GetOwner([Security.Principal.SecurityIdentifier]).Value
        Test-RmTrustedFolder -Path $vendor | Should -Be ($owner -in 'S-1-5-18', 'S-1-5-32-544') # an elevated test creates it for the administrators
    }
}

Describe 'Diagnostics tool' {
    It 'returns exit code and text, error output included, without raising an error' {
        $ErrorActionPreference = 'Stop'
        $r = Invoke-RmDiagnostics -Path "$env:SystemRoot\System32\cmd.exe" -Arguments '/c', 'echo out& echo problem 1>&2& exit /b 2'
        $r.ExitCode | Should -Be 2
        $r.Output | Should -Match 'out'
        $r.Output | Should -Match 'problem'
    }

    It 'ends a tool that does not answer' {
        $r = Invoke-RmDiagnostics -Path "$env:SystemRoot\System32\PING.EXE" -Arguments '-n', '60', '127.0.0.1' -TimeoutSeconds 1
        $r.ExitCode | Should -Be -1
    }
}
