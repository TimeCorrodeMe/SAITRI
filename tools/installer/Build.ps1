[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$PortableZip,
    [string]$OutputDirectory = "$PSScriptRoot\..\..\artifacts\setup"
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$zip=Get-Item -LiteralPath $PortableZip
if($zip.Name -cnotmatch '^SAITRI-([0-9]+\.[0-9]+\.[0-9]+(?:\+dev\.(?:local|g[0-9a-f]+(?:\.dirty)?))?)-Windows-Portable\.zip$'){throw 'Choose a SAITRI Windows portable package.'}
$version=$Matches[1]
$number=($version -split '\+')[0]+'.0'
$root=(Resolve-Path "$PSScriptRoot\..\..").Path
$output=[IO.Directory]::CreateDirectory($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)).FullName
$file="SAITRI-$version-Windows-Setup.exe"
$development=$version.Contains('+dev.')
if(!$development -and (Test-Path -LiteralPath "$output\$file")){throw 'This release installer already exists. No files were replaced.'}
$work=[IO.Directory]::CreateDirectory("$root\artifacts\setup-build\$([Guid]::NewGuid().ToString('N'))").FullName
$fw="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
if(!(Test-Path -LiteralPath "$fw\csc.exe")){$fw="$env:windir\Microsoft.NET\Framework\v4.0.30319"}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$payload=[IO.Compression.ZipFile]::OpenRead($zip.FullName)
try{
    $expected=@('SAITRI.exe','使用说明.txt','LICENSE-Keyline.txt','LICENSE-PixiJS.txt','LICENSE-WebView2.txt','NOTICE-WebView2.txt','OFL-MaoKen-TangYuan.txt')|ForEach-Object {"SAITRI/$_"}
    if(Compare-Object $expected @($payload.Entries.FullName) -CaseSensitive){throw 'Unexpected portable package contents.'}
    [IO.Compression.ZipFileExtensions]::ExtractToFile($payload.GetEntry('SAITRI/SAITRI.exe'),"$work\SAITRI.exe")
    if((Get-Item -LiteralPath "$work\SAITRI.exe").VersionInfo.ProductVersion -ne $version){throw 'Package name and product version differ.'}
}finally{$payload.Dispose()}
@"
using System.Reflection;
[assembly: AssemblyTitle("SAITRI")]
[assembly: AssemblyCompany("SAITRI")]
[assembly: AssemblyProduct("SAITRI")]
[assembly: AssemblyVersion("$number")]
[assembly: AssemblyInformationalVersion("$version")]
namespace SaitriSetup { internal static class Build { internal const string Version="$version"; } }
"@ |Set-Content -LiteralPath "$work\Build.cs" -Encoding UTF8
$art="$root\design\nocturne\windows"
$flags=@('/nologo','/platform:anycpu','/langversion:5','/codepage:65001','/optimize+','/target:winexe',
    '/reference:Microsoft.CSharp.dll','/reference:System.IO.Compression.dll','/reference:System.Windows.Forms.dll',"/reference:$fw\System.Xaml.dll")
foreach($name in 'WindowsBase','PresentationCore','PresentationFramework'){$flags+="/reference:$fw\WPF\$name.dll"}
& "$fw\csc.exe" @flags '/target:exe' "/out:$work\BuildIcons.exe" "$PSScriptRoot\BuildIcons.cs" "$PSScriptRoot\ActionArt.cs"
if($LASTEXITCODE){throw 'Icon compiler build failed.'}
& "$work\BuildIcons.exe" $art $work
if($LASTEXITCODE){throw 'Windows icon export failed.'}
$design="$root\design\nocturne"
$flags+="/resource:$PSScriptRoot\Setup.xaml,Setup.xaml"
$flags+="/resource:$art\actions\Actions.svg,Actions.svg"
foreach($asset in 'mark','wordmark'){$flags+="/resource:$design\brand\$asset.svg,$asset.svg"}
foreach($asset in 'close','minimize','theme','daylight','folder','next','sync','book','keyboard','replay','pen-contact','ink-case'){
    $flags+="/resource:$design\icons\24\$asset.svg,$asset.svg"
}
$sources=@("$PSScriptRoot\Deployment.cs","$PSScriptRoot\Setup.cs","$PSScriptRoot\Nocturne.cs","$PSScriptRoot\ActionGlyph.cs",
    "$PSScriptRoot\ActionArt.cs","$PSScriptRoot\ActionEmblem.cs","$work\Build.cs")
& "$fw\csc.exe" @flags '/define:REMOVE' "/win32icon:$work\remove.ico" "/resource:$work\remove.png,App.png" "/out:$work\Uninstall.exe" @sources
if($LASTEXITCODE){throw 'Uninstaller build failed.'}
& "$fw\csc.exe" @flags "/win32icon:$work\setup.ico" "/resource:$work\setup.png,App.png" "/resource:$($zip.FullName),Portable.zip" "/resource:$work\Uninstall.exe,Uninstall.exe" "/out:$work\$file" @sources
if($LASTEXITCODE){throw 'Installer build failed.'}
& "$fw\csc.exe" @flags '/target:exe' "/out:$work\Smoke.exe" "$PSScriptRoot\Smoke.cs"
if($LASTEXITCODE){throw 'Installer test build failed.'}
& "$work\Smoke.exe" "$work\$file" "$work\test" $version
if($LASTEXITCODE){throw 'Setup smoke test failed.'}
& "$fw\csc.exe" @flags '/target:exe' "/out:$work\UiChecks.exe" "$PSScriptRoot\UiChecks.cs"
if($LASTEXITCODE){throw 'Setup UI test build failed.'}
& "$work\UiChecks.exe" "$work\$file" "$work\ui"
if($LASTEXITCODE){throw 'Setup UI checks failed.'}
[IO.File]::Copy("$work\$file","$output\$file",$development)
Write-Host "Created $output\$file"
