[CmdletBinding()]
param(
    [ValidateSet('Debug','Release')][string]$Configuration = 'Release',
    [switch]$Official
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = $PSScriptRoot
. "$root\tools\Version.ps1"
$expected = Get-SaitriIdentity $root $Official.IsPresent
$kind = if ($Official) { 'Official' } else { 'Development' }
$msbuild = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe"
if (!(Test-Path -LiteralPath $msbuild)) { $msbuild = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\MSBuild.exe" }
# Pass this before project evaluation, even on a first build with no cached reference assemblies.
$references = "$root\artifacts\deps\net48\build\.NETFramework\v4.8"
& $msbuild "$root\SAITRI.sln" /nologo /verbosity:minimal /t:Build "/p:Configuration=$Configuration" "/p:BuildKind=$kind" "/p:FrameworkPathOverride=$references"
if ($LASTEXITCODE -ne 0) { throw "MSBuild failed ($LASTEXITCODE)." }
$exe = Get-Item -LiteralPath "$root\artifacts\bin\$Configuration\SAITRI.exe"
if ($exe.VersionInfo.ProductVersion -cne $expected) { throw "Unexpected build identity $($exe.VersionInfo.ProductVersion)" }
Write-Host "Built $expected at $($exe.FullName)"
