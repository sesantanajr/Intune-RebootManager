#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.5.0' }
# Static checks for every PowerShell file of the product. Runs on Windows PowerShell 5.1 and PowerShell 7.

BeforeDiscovery {
    $repo = Resolve-Path (Join-Path $PSScriptRoot '..\..')
    $script:Files = @(Get-ChildItem -Path (Join-Path $repo 'scripts'), (Join-Path $repo 'build') -Recurse -Include '*.ps1', '*.psm1' |
        ForEach-Object { @{ Path = $_.FullName; Name = $_.Name } })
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

    It 'has comment-based help with a synopsis' {
        $text | Should -Match '\.SYNOPSIS'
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
