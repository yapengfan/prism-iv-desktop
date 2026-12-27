#Requires -Version 7.0
[CmdletBinding()]
param(
    [switch] $Test,
    [switch] $SkipPressure,
    [switch] $Package,
    [string] $SigningThumbprint,
    [uri] $TimestampServer
)
$ErrorActionPreference = 'Stop'
if (-not $IsWindows -or -not [Environment]::Is64BitProcess) {
    throw 'Use x64 PowerShell 7 on Windows 11 x64.'
}
if ($SkipPressure -and -not $Test) { throw '-SkipPressure requires -Test.' }
if ($SkipPressure -and $Package) { throw 'Run the pressure tests when packaging with -Test.' }
$sign = $PSBoundParameters.ContainsKey('SigningThumbprint') -or $PSBoundParameters.ContainsKey('TimestampServer')
if ($sign -and (-not $Package -or -not $Test -or $SigningThumbprint -notmatch '^[A-Fa-f0-9]{40}$' -or -not $TimestampServer)) {
    throw 'Signing requires -Test -Package, a certificate thumbprint and a timestamp server.'
}
$source = Join-Path $PSScriptRoot 'src\native'
Push-Location -LiteralPath $source
try {
    if ($Test) {
        & .\verify.ps1 -SkipPressure:$SkipPressure
    } else {
        & .\compile.ps1 -Icon prism.ico
    }
    if ($LASTEXITCODE) { throw 'Build failed.' }
    $exe = Get-Item -LiteralPath '.\bin\Prism.exe'
    Write-Host "Built $($exe.FullName)"
    if ($Package) {
        if ($sign) {
            & "$PSScriptRoot\scripts\sign.ps1" -Thumbprint $SigningThumbprint -TimestampServer $TimestampServer
        } else {
            Write-Host 'Packaging unsigned executable.'
        }
        if (-not $Test) {
            & .\compile.ps1 -Main Prism.PackageTest -Out 'qa\PackageTest.exe' -Console -Files @('qa\LiveSmoke.cs','qa\PackageTest.cs')
            & .\qa\PackageTest.exe $exe.FullName
            if ($LASTEXITCODE) { throw 'Entry point checks failed.' }
            & .\compile.ps1 -Main Prism.LiveSmoke -Out 'qa\LiveSmoke.exe' -Console -Files @('qa\LiveSmoke.cs')
            & .\qa\LiveSmoke.exe $exe.FullName --smoke
            if ($LASTEXITCODE) { throw 'Isolated Dock check failed.' }
        }
        & "$PSScriptRoot\scripts\package.ps1"
    }
} finally {
    Pop-Location
}
