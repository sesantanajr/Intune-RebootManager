@{
    # Used by CI: Invoke-ScriptAnalyzer -Path scripts,build -Recurse -Settings PSScriptAnalyzerSettings.psd1
    Severity     = @('Error', 'Warning')
    ExcludeRules = @(
        # Console output is intended in the build and support scripts run interactively by administrators.
        'PSAvoidUsingWriteHost',
        # Internal functions: the scripts that call them support -WhatIf.
        'PSUseShouldProcessForStateChangingFunctions',
        # Internal functions of the modules, named after what they work on (Get-RmPaths, Get-RmUserNames, Test-RmInstalledFiles).
        'PSUseSingularNouns'
    )
    Rules        = @{
        PSUseCompatibleSyntax = @{
            Enable         = $true
            TargetVersions = @('5.1', '7.4')
        }
    }
}
