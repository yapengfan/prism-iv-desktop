#Requires -Version 7.0
# Keep the portable archive independent of logs, launch settings, secrets,
# screenshots, backups and any optional tools in a developer's working tree.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$version = '2.3.2'
$folder = "Prism-IV-Desktop-v$version"
$out = Join-Path $root 'artifacts'
[void][IO.Directory]::CreateDirectory($out)
$files = [ordered]@{
    'Prism.exe' = 'src\native\bin\Prism.exe'
    '使用说明.txt' = 'docs\QUICKSTART.txt'
    'RECOVERY.md' = 'docs\RECOVERY.md'
    'PRIVACY.md' = 'PRIVACY.md'
    'THIRD_PARTY_NOTICES.md' = 'THIRD_PARTY_NOTICES.md'
    'LICENSE' = 'LICENSE'
}
$exe = Get-Item -LiteralPath (Join-Path $root $files['Prism.exe'])
if ($exe.VersionInfo.ProductVersion -ne $version -or $exe.VersionInfo.FileVersion -ne '2.3.2.0') {
    throw "Unexpected executable version $($exe.VersionInfo.ProductVersion)"
}
$zip = Join-Path $out "$folder-win-x64.zip"
$temp = "$zip.$([guid]::NewGuid().ToString('N')).tmp"
try {
    $archive = [IO.Compression.ZipFile]::Open($temp, 'Create')
    try {
        foreach ($item in $files.GetEnumerator()) {
            $path = Join-Path $root $item.Value
            $file = Get-Item -LiteralPath $path
            if ($file.LinkType -or $file.Length -le 0) { throw "Unexpected input $path" }
            $entry = $archive.CreateEntry("$folder/$($item.Key)", 'Optimal')
            $entry.LastWriteTime = [DateTimeOffset]::new(2026,12,27,0,0,0,[TimeSpan]::Zero)
            $target = $entry.Open()
            try {
                $stream = [IO.File]::OpenRead($path)
                try { $stream.CopyTo($target) } finally { $stream.Dispose() }
            } finally { $target.Dispose() }
        }
    } finally { $archive.Dispose() }
    $check = [IO.Compression.ZipFile]::OpenRead($temp)
    try {
        if ($check.Entries.Count -ne $files.Count) { throw 'Unexpected archive entry count.' }
        foreach ($item in $files.GetEnumerator()) {
            $inputHash = (Get-FileHash -LiteralPath (Join-Path $root $item.Value) -Algorithm SHA256).Hash
            $stream = $check.GetEntry("$folder/$($item.Key)").Open()
            try { $zipHash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
            finally { $stream.Dispose() }
            if ($inputHash -ne $zipHash) { throw "Archive verification failed for $($item.Key)" }
        }
    } finally { $check.Dispose() }
    & (Join-Path $root 'src\native\qa\PackageTest.exe') --archive $temp
    if ($LASTEXITCODE) { throw 'Extracted package check failed.' }
    [IO.File]::Move($temp, $zip, $true)
} finally {
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp }
}
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
$line = "$hash  $([IO.Path]::GetFileName($zip))"
[IO.File]::WriteAllLines("$zip.sha256", [string[]]@($line), [Text.Encoding]::ASCII)
Write-Host $line
