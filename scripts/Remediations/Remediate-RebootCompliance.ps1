<#
.SYNOPSIS
    Intune Remediations, remediation for overdue devices: asks Reboot Manager to evaluate, and so remind the user, now.
.DESCRIPTION
    Intune Remediations must not restart devices, and this script does not. The service reads the policy again and evaluates the device
    immediately, so the user gets the current reminder. Whether and when the computer restarts stays with the policy.
.NOTES
    Windows PowerShell 5.1, SYSTEM. Works in 32-bit and 64-bit PowerShell. Standalone file. Exit codes: 0 requested, 1 not possible.
#>
$ErrorActionPreference = 'Stop'
try {
    $tool = Join-Path $env:ProgramW6432 'Jornada365\RebootManager\RebootManager.Diagnostics.exe'
    if (-not (Test-Path -LiteralPath $tool)) { Write-Output 'Reboot Manager is not installed: deploy the Win32 app.'; exit 1 }
    $ErrorActionPreference = 'Continue' # what a program writes to its error output is not an error of this script
    $answer = (& $tool reevaluate) -join ' '
    if ($LASTEXITCODE -ne 0) { Write-Output ('The service did not accept the request ({0}): see the health remediation.' -f $answer); exit 1 }
    Write-Output 'Evaluation requested. The user is reminded as the policy says; this script does not restart the computer.'
    exit 0
}
catch {
    Write-Output ('Reboot compliance remediation failed: {0}' -f $_.Exception.Message)
    exit 1
}
