# Runs Inno Setup's compiler, for Build-Installer.ps1 and Test-Installer.ps1.

function Find-InnoSetup {
    <#
    .SYNOPSIS
    The path of Inno Setup 6's compiler, ISCC.exe.
    #>
    $folders = ${env:ProgramFiles(x86)}, $env:ProgramFiles, "$env:LOCALAPPDATA\Programs"
    $compiler = $folders | ForEach-Object { "$_\Inno Setup 6\ISCC.exe" } | Where-Object { Test-Path $_ } |
        Select-Object -First 1
    if (-not $compiler) {
        throw "Inno Setup 6 isn't installed. Install it with: winget install --id JRSoftware.InnoSetup --exact"
    }
    $compiler
}

function Invoke-InnoSetup {
    <#
    .SYNOPSIS
    Compiles a script with Inno Setup, prints what it says, and fails on its warnings as on its errors.
    #>
    param(
        [Parameter(Mandatory)][string]$Script,
        # More options for the compiler, such as /DName=Value.
        [string[]]$Options = @()
    )
    $log = & (Find-InnoSetup) @Options $Script 2>&1
    $exitCode = $LASTEXITCODE
    # A line for each script line it reads says nothing.
    $log | Where-Object { "$_" -notmatch '^\s*(Parsing|Reading) ' } | Out-Host
    if ($exitCode -ne 0) { throw "Inno Setup can't compile $Script (exit code $exitCode)." }
    $warnings = @($log | Select-String '^\s*Warning:' | ForEach-Object Line)
    if ($warnings.Count -gt 0) { throw "Compiling $Script gave warnings:`n$($warnings -join "`n")" }
}

Export-ModuleMember -Function Find-InnoSetup, Invoke-InnoSetup
