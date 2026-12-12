@{
    # Used by CI: Invoke-ScriptAnalyzer -Path scripts,build -Recurse -Settings PSScriptAnalyzerSettings.psd1
    Severity     = @('Error', 'Warning')
    ExcludeRules = @(
        # Console output is intended in the build and support scripts run interactively by administrators.
        'PSAvoidUsingWriteHost',
        # Intune detection and remediation scripts must print to STDOUT; Write-Output is used there.
        'PSUseShouldProcessForStateChangingFunctions'
    )
    Rules        = @{
        PSUseCompatibleSyntax = @{
            Enable         = $true
            TargetVersions = @('5.1', '7.4')
        }
    }
}
