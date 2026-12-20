[CmdletBinding()]
param(
    [ValidateSet('Debug','Release')][string]$Configuration = 'Debug',
    [ValidateSet('Development','Official')][string]$BuildKind = 'Development'
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
# MSBuild started from pwsh can pass a module path without the Windows PowerShell modules.
$env:PSModulePath = "$PSHOME\Modules;$env:PSModulePath"
$root = Split-Path -Parent $PSScriptRoot
. "$PSScriptRoot\Version.ps1"
$version = Read-SaitriVersion $root
$identity = Get-SaitriIdentity $root ($BuildKind -eq 'Official')
$source = "$root\src\SAITRI"
$out = [IO.Directory]::CreateDirectory("$root\artifacts\obj\$Configuration\generated").FullName
$utf8 = [Text.UTF8Encoding]::new($false)
& "$PSScriptRoot\Restore.ps1"
$dependencies = Get-Content -LiteralPath "$root\dependencies.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$metadata = @"
using System.Reflection;
[assembly: AssemblyVersion("$version.0")]
[assembly: AssemblyFileVersion("$version.0")]
[assembly: AssemblyInformationalVersion("$identity")]
namespace AtriKeys {
    internal static class BuildInfo {
        internal const string WebView2Version = "$($dependencies.webview2.version)";
    }
}
"@
$manifest = [IO.File]::ReadAllText("$source\app.manifest").Replace('@ASSEMBLY_VERSION@', "$version.0")
[IO.File]::WriteAllText("$out\Version.g.cs", $metadata, $utf8)
[IO.File]::WriteAllText("$out\app.manifest", $manifest, $utf8)
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
if (!(Test-Path -LiteralPath "$fw\csc.exe")) { $fw = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319" }
$baker = "$out\SampleReveal.exe"
& "$fw\csc.exe" /nologo /target:exe /langversion:5 /codepage:65001 /optimize+ "/out:$baker" "/reference:$fw\System.Xaml.dll" "/reference:$fw\WPF\WindowsBase.dll" "/reference:$fw\WPF\PresentationCore.dll" "$source\SampleReveal.cs"
if ($LASTEXITCODE -ne 0) { throw 'Could not build SampleReveal.' }
& $baker "$source\assets\brushes" $out
if ($LASTEXITCODE -ne 0) { throw 'Could not generate stroke timing data.' }
Write-Host "SAITRI $identity ($Configuration)"
