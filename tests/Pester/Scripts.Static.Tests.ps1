#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.5.0' }
# Static checks for every PowerShell file of the product. Runs on Windows PowerShell 5.1 and PowerShell 7.

BeforeDiscovery {
    $repo = Resolve-Path (Join-Path $PSScriptRoot '..\..')
    $script:Files = @(Get-ChildItem -Path (Join-Path $repo 'scripts'), (Join-Path $repo 'build') -Recurse -Include '*.ps1', '*.psm1' |
        ForEach-Object { @{ Path = $_.FullName; Name = $_.Name } })
}

Describe 'Values that exist in more than one place' {
    BeforeAll { $repo = Resolve-Path (Join-Path $PSScriptRoot '..\..') }

    It 'installer and service protect the data folder in the same way' {
        $module = [IO.File]::ReadAllText((Join-Path $repo 'scripts\Common\RebootManager.Setup.psm1'))
        $code = [IO.File]::ReadAllText((Join-Path $repo 'src\RebootManager.Service\Platform\DataFolders.cs'))
        foreach ($pair in @(@('Vendor', 'Vendor'), @('Data', 'Root'), @('Readable', 'Readable'), @('Private', 'Private'))) {
            $inScript = [regex]::Match($module, ("\`$script:Rm{0}Sddl = '([^']+)'" -f $pair[0])).Groups[1].Value
            $inScript | Should -Not -BeNullOrEmpty
            [regex]::Match($code, ('{0}Sddl = "([^"]+)"' -f $pair[1])).Groups[1].Value | Should -Be $inScript
        }
    }

    It 'the detection script in the repository asks for the version of the repository' {
        $version = [regex]::Match([IO.File]::ReadAllText((Join-Path $repo 'Directory.Build.props')), '<RmVersion>([^<]+)<').Groups[1].Value
        [IO.File]::ReadAllText((Join-Path $repo 'scripts\Install\Detect.ps1')) | Should -Match ([regex]::Escape("`$ExpectedVersion = '$version'"))
    }

    It 'an error in a building block is never ignored: <_>' -ForEach 'RebootManager.Common.psm1', 'RebootManager.Setup.psm1' {
        # The preference of the script that calls does not reach the functions of a module.
        [IO.File]::ReadAllText((Join-Path $repo "scripts\Common\$_")) | Should -Match "(?m)^\`$ErrorActionPreference = 'Stop'"
    }
}

Describe 'PowerShell file <Name>' -ForEach $Files {
    BeforeAll {
        $bytes = [IO.File]::ReadAllBytes($Path)
        $text = [IO.File]::ReadAllText($Path)
        $tokens = $null
        $errors = $null
        $ast = [System.Management.Automation.Language.Parser]::ParseFile($Path, [ref]$tokens, [ref]$errors)
    }

    It 'parses without errors' {
        $errors | Should -BeNullOrEmpty
    }

    It 'contains only ASCII characters (no accents in code)' {
        $start = 0
        if ($bytes.Count -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) { $start = 3 }
        $nonAscii = 0
        for ($i = $start; $i -lt $bytes.Count; $i++) { if ($bytes[$i] -gt 127) { $nonAscii++ } }
        $nonAscii | Should -Be 0
    }

    It 'has help that Get-Help shows: a synopsis and every parameter' {
        $help = $ast.GetHelpContent() # nothing when PowerShell does not take the comment for help, for example right below a #Requires line
        $help.Synopsis | Should -Not -BeNullOrEmpty
        $parameters = if ($ast.ParamBlock) { $ast.ParamBlock.Parameters.Name.VariablePath.UserPath }
        @($parameters | Where-Object { $_ -and -not $help.Parameters[$_.ToUpperInvariant()] }) | Should -BeNullOrEmpty
    }

    It 'does not use PowerShell 7 only operators' {
        $bad = $tokens | Where-Object { $_.Kind -in @('QuestionQuestion', 'QuestionQuestionEquals', 'QuestionDot', 'QuestionLBracket', 'AndAnd', 'OrOr') }
        @($bad).Count | Should -Be 0
    }

    It 'never restarts the computer or weakens security settings' {
        $forbidden = 'Restart-Computer|Stop-Computer|shutdown(\.exe)?\s+/[rsfg]|Set-ExecutionPolicy|Add-MpPreference|Set-MpPreference|EnableLUA|ConsentPromptBehavior|Invoke-Expression|\biex\b|DownloadString|DownloadFile|Invoke-WebRequest|Start-BitsTransfer|AbortSystemShutdown|wuauserv'
        $commands = $ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.CommandAst] }, $true) | ForEach-Object { $_.Extent.Text }
        @($commands | Where-Object { $_ -match $forbidden }).Count | Should -Be 0
    }
}
