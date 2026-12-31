param([string]$Out='bin\Prism.exe',[string]$Main='Prism.Program',[string[]]$Files=@(),[switch]$Console,[string]$Icon='')
$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try{
  $sdk=(Get-ChildItem -LiteralPath "$env:ProgramFiles\dotnet\sdk" -Directory | Sort-Object {[version]($_.Name.Split('-')[0])} -Descending | Select-Object -First 1).FullName
  if(!$sdk -or [version]((Split-Path $sdk -Leaf).Split('-')[0]) -lt [version]'8.0'){throw 'Install the .NET 8 SDK (x64) or newer.'}
  $compiler=Join-Path $sdk 'Roslyn\bincore\csc.dll'
  $fw=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
  $refs=@('mscorlib','System','System.Core','System.Drawing','System.Windows.Forms','System.Xaml','System.Xml','System.Configuration','System.Web.Extensions','System.Runtime.Serialization','System.Security','System.IO.Compression','WPF\PresentationFramework','WPF\PresentationCore','WPF\WindowsBase','WPF\System.Xaml','WPF\UIAutomationClient','WPF\UIAutomationTypes','WPF\UIAutomationProvider','WPF\System.Windows.Controls.Ribbon')
  $compilerArgs=@('/noconfig','/nologo','/utf8output','/nostdlib+','/platform:x64','/optimize+','/deterministic+','/langversion:latest','/codepage:65001',"/out:$Out")
  $themes = Join-Path $PSScriptRoot '..\shell-theme\profiles.json'
  if(!(Test-Path -LiteralPath $themes)){throw 'Missing src/shell-theme/profiles.json. Restore this file from Git or see docs/BUILD.md.'}
  $packed=Join-Path $PSScriptRoot 'bin\Prism.Themes'
  $pack=Join-Path $PSScriptRoot '..\shell-theme\pack_profiles.py'
  if($Main -eq 'Prism.Program' -or !(Test-Path -LiteralPath $packed) -or (Get-Item $themes).LastWriteTimeUtc -gt (Get-Item $packed).LastWriteTimeUtc -or (Get-Item $pack).LastWriteTimeUtc -gt (Get-Item $packed).LastWriteTimeUtc) {
    & python -B $pack $themes $packed
    if($LASTEXITCODE){throw "Profile packing failed"}
  }
  $compilerArgs+="/resource:$packed,Prism.Themes"
  if($Console){$compilerArgs+='/target:exe'}else{$compilerArgs+='/target:winexe'}
  if($Main){$compilerArgs+="/main:$Main"}
  if($Main -eq 'Prism.QuickRailTest'){$compilerArgs+='/win32manifest:qa\QuickRailTest.manifest'}
  elseif(Test-Path -LiteralPath '.\prism.manifest'){$compilerArgs+='/win32manifest:prism.manifest'}
  if($Icon){$compilerArgs+="/win32icon:$Icon"}
  foreach($ref in $refs){$p=Join-Path $fw "$ref.dll"; if(Test-Path -LiteralPath $p){$compilerArgs+="/r:$p"}}
  $metadata=Get-ChildItem -Path "${env:ProgramFiles(x86)}\Windows Kits\10\UnionMetadata\10.*\Windows.winmd" |
    Sort-Object {[version]$_.Directory.Name} -Descending | Select-Object -First 1
  if(!$metadata){throw 'Windows SDK 10 UnionMetadata (Windows.winmd) is required to compile PDF preview.'}
  $compilerArgs+="/r:$($metadata.FullName)"
  if($Main -eq "Prism.QuickRailTest"){$compilerArgs+="/r:$fw\System.Runtime.WindowsRuntime.UI.Xaml.dll"}
  foreach($name in 'System.Runtime.WindowsRuntime','System.Runtime.InteropServices.WindowsRuntime'){
    $compilerArgs+="/r:$fw\$name.dll"
  }
  $facade=Get-Item -Path "$env:windir\Microsoft.NET\assembly\GAC_MSIL\System.Runtime\*\System.Runtime.dll" | Select-Object -First 1
  $compilerArgs+="/r:$($facade.FullName)"
  if(!$Files){$Files=@(Get-ChildItem -LiteralPath . -Filter '*.cs' -File|ForEach-Object {$_.FullName})}
  $base=Split-Path $Out -Parent
  if($base){New-Item -ItemType Directory -Path $base -Force | Out-Null}
  & "$env:ProgramFiles\dotnet\dotnet.exe" exec $compiler @compilerArgs @Files
  if($LASTEXITCODE){throw "Build failed ($LASTEXITCODE)"}
  # A locked laptop can expose no active display. Limit offscreen rendering
  # to QA executables, never Prism.exe, the packaged app or a global setting.
  if($Main -match '^Prism\.\w+Test$' -and $base -in @('qa','.\qa')){
    $switch='Switch.System.Windows.Media.ShouldRenderEvenWhenNoDisplayDevicesAreAvailable=true'
    $config='<configuration><runtime><AppContextSwitchOverrides value="'+$switch+'"/></runtime></configuration>'
    [IO.File]::WriteAllText((Join-Path $PSScriptRoot "$Out.config"),$config,[Text.Encoding]::ASCII)
  }
}finally{Pop-Location}
