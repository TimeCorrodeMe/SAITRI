[CmdletBinding()]
param([switch]$Official)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. "$PSScriptRoot\tools\Version.ps1"
$release = $Official.IsPresent
$identity = Get-SaitriIdentity $PSScriptRoot $release
if ($release) {
    $commit = git -C $PSScriptRoot rev-parse --verify HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Cannot identify release commit.' }
}
$destination = if ($release) { "$PSScriptRoot\dist" } else { "$PSScriptRoot\artifacts\preview" }
$portable = "SAITRI-$identity-Windows-Portable.zip"
$setup = "SAITRI-$identity-Windows-Setup.exe"
if ($release -and ((Test-Path -LiteralPath "$destination\$portable") -or (Test-Path -LiteralPath "$destination\$setup"))) {
    throw 'This version already exists in dist. It will not be overwritten.'
}
& "$PSScriptRoot\test.ps1" -Official:$Official
$exe = Get-Item -LiteralPath "$PSScriptRoot\artifacts\bin\Release\SAITRI.exe"
if ($exe.VersionInfo.ProductVersion -cne $identity) { throw 'Build identity changed during testing.' }
$id = [guid]::NewGuid().ToString('N')
$work = [IO.Directory]::CreateDirectory("$PSScriptRoot\artifacts\staging\$id").FullName
$stage = [IO.Directory]::CreateDirectory("$work\SAITRI").FullName
$assets = "$PSScriptRoot\src\SAITRI\assets"
$notices = @('icons\LICENSE-Keyline.txt','pixi\LICENSE-PixiJS.txt','webview2\LICENSE-WebView2.txt',
    'webview2\NOTICE-WebView2.txt','fonts\OFL-MaoKen-TangYuan.txt')
# Never package a working installation: its sibling files can contain personal data.
Copy-Item -LiteralPath $exe.FullName -Destination $stage
foreach ($name in $notices) { Copy-Item -LiteralPath "$assets\$name" -Destination $stage }
$guide = [IO.File]::ReadAllText("$PSScriptRoot\docs\使用说明.txt")
if (!$guide.Contains('@VERSION@')) { throw 'Missing version token in guide.' }
[IO.File]::WriteAllText("$stage\使用说明.txt", $guide.Replace('@VERSION@',$identity), [Text.UTF8Encoding]::new($true))
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
# Windows PowerShell 5.1 can default to backslashes. Both readers expect SAITRI/<file>.
$archive = [IO.Compression.ZipFile]::Open("$work\$portable", [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($source in [IO.Directory]::EnumerateFiles($stage)) {
        $entryName = 'SAITRI/' + [IO.Path]::GetFileName($source)
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $source, $entryName, [IO.Compression.CompressionLevel]::Optimal)
    }
} finally {
    $archive.Dispose()
}
# The installer embeds the same portable archive that will ship beside it.
& "$PSScriptRoot\tools\installer\Build.ps1" -PortableZip "$work\$portable" -OutputDirectory $work
if ((Get-Item -LiteralPath "$work\$setup").VersionInfo.ProductVersion -cne $identity) {
    throw 'Installer and application versions differ.'
}
if ($release) {
    $finalIdentity = Get-SaitriIdentity $PSScriptRoot $true
    $finalCommit = git -C $PSScriptRoot rev-parse --verify HEAD
    if ($LASTEXITCODE -ne 0 -or $commit -cne $finalCommit -or $identity -cne $finalIdentity) {
        throw 'Release version or commit changed during packaging.'
    }
}
[void][IO.Directory]::CreateDirectory($destination)
foreach ($file in $portable,$setup) {
    [IO.File]::Copy("$work\$file", "$destination\$file", !$release)
    Write-Host "Created $destination\$file"
}
