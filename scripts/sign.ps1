#Requires -Version 7.0
# Runs only for an explicitly requested signing build. No PFX or password
# handling, trust-store changes, automatic certificate selection or fallback.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^[A-Fa-f0-9]{40}$')][string] $Thumbprint,
    [Parameter(Mandatory)][uri] $TimestampServer
)
$ErrorActionPreference = 'Stop'
if (-not $TimestampServer.IsAbsoluteUri -or $TimestampServer.Scheme -ne 'https' -or $TimestampServer.UserInfo) {
    throw 'Specify a trusted HTTPS RFC 3161 timestamp service, without credentials.'
}
$certificate = Get-Item -LiteralPath "Cert:\CurrentUser\My\$Thumbprint" -ErrorAction Stop
if (-not $certificate.HasPrivateKey -or $certificate.NotAfter -le (Get-Date) -or $certificate.NotBefore -gt (Get-Date) -or
    $certificate.Extensions.EnhancedKeyUsages.Value -notcontains '1.3.6.1.5.5.7.3.3' -or -not $certificate.Verify()) {
    throw 'A valid trusted code-signing certificate with an accessible private key is required.'
}
$tool = Get-ChildItem -Path (Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Windows Kits\10\bin\10.*\x64\signtool.exe') -File |
    Sort-Object { [version]$_.Directory.Parent.Name } -Descending | Select-Object -First 1
if (-not $tool) { throw 'Windows SDK SignTool is required for signing.' }
$file = Join-Path (Split-Path $PSScriptRoot -Parent) 'src\native\bin\Prism.exe'
& $tool.FullName sign /s My /sha1 $certificate.Thumbprint /fd SHA256 /tr $TimestampServer.AbsoluteUri /td SHA256 $file
if ($LASTEXITCODE) { throw 'Signing or timestamping failed.' }
& $tool.FullName verify /pa /all /tw $file
if ($LASTEXITCODE) { throw 'Signature or timestamp verification failed.' }
$check = Get-AuthenticodeSignature -LiteralPath $file
if ($check.Status -ne 'Valid' -or $check.SignerCertificate.Thumbprint -ne $certificate.Thumbprint -or
     -not $check.TimeStamperCertificate) { throw 'Unexpected signature or missing timestamp.' }
