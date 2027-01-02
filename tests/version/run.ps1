[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [switch]$Official
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = (Resolve-Path "$PSScriptRoot\..\..").Path
. "$root\tools\Version.ps1"
$version = Read-SaitriVersion $root
$expected = Get-SaitriIdentity $root $Official.IsPresent
$product = Get-Item -LiteralPath $Exe
if ($product.VersionInfo.FileVersion -ne "$version.0" -or $product.VersionInfo.ProductVersion -cne $expected) {
    throw 'Windows version information does not match the requested build.'
}
$bytes = [IO.File]::ReadAllBytes($product.FullName)
$assembly = [Reflection.Assembly]::Load($bytes)
if ($assembly.GetName().Version.ToString() -ne "$version.0") { throw 'Assembly version mismatch.' }
$manifest = [regex]::Match([Text.Encoding]::UTF8.GetString($bytes), '<assemblyIdentity[^>]+>').Value
if (!$manifest.Contains('version="' + $version + '.0"')) { throw 'Windows manifest version mismatch.' }
$names = $assembly.GetManifestResourceNames()
$required = @('shortcuts.tsv','Photoshop.jsx','pixi.index.html','pixi.scene.js',
    'pixi.pixi-legacy.min.js','sdk.Microsoft.Web.WebView2.Core.dll','sdk.Microsoft.Web.WebView2.Wpf.dll',
    'brushes.glint.bmp','brushes.halftone.bmp',
    'brushes.trials.png','brushes.empty-chart.png','nocturne.tray.ico','nocturne.mark.svg',
    'nocturne.wordmark.svg','nocturne.lockup-dark.svg','nocturne.lockup-light.svg','nocturne.PackMotifs.svg',
    'nocturne.StudyMarks.svg','nocturne.Blossom.svg','nocturne.Moonbell.svg')
foreach ($trial in 'sketch','lash','marker','block','plane','spray','blend','hair','dry','arc','water','glint','halftone') {
    $required += "brushes.sai-$trial.ink","brushes.sai-$trial.png"
}
foreach ($trial in 'plane','blend','water','glint') {
    $required += "brushes.sai-$trial.paper.png"
}
foreach ($scene in 'fold','skin') {
    foreach ($index in 0..24) {
        $trial = 'brushes.sai-bench-{0}-{1:D2}' -f $scene,$index
        $required += "$trial.ink","$trial.png","$trial.paper.png"
    }
}
if ($names -like 'AtriKeys.brushes.sai-streak.*') {
    throw 'Retired star-stamp trial is still embedded.'
}
$library = Get-Content -LiteralPath "$root\design\nocturne\icons\index.json" -Encoding UTF8 -Raw | ConvertFrom-Json
$iconIds = @($library.icons.id) + @($library.states.PSObject.Properties.Name)
$embeddedIcons = foreach ($sheet in 'Navigation','Tools','Actions','Orbit','Pen','Stroke') {
    $name = "nocturne.motion.$sheet.svg"
    $required += $name
    $stream = $assembly.GetManifestResourceStream("AtriKeys.$name")
    if (!$stream) { throw "Missing icon sheet: $sheet" }
    $svg = New-Object System.Xml.XmlDocument
    try { $svg.Load($stream) } finally { $stream.Dispose() }
    foreach ($symbol in $svg.GetElementsByTagName('symbol')) { $symbol.GetAttribute('id') }
}
if (Compare-Object -ReferenceObject $iconIds -DifferenceObject $embeddedIcons -CaseSensitive) {
    throw "The motion icon sheets do not match the Nocturne icon catalogue."
}
$required += @(0..10 | ForEach-Object { "travel.$_" })
$required += @('x86','x64','arm64' | ForEach-Object { "sdk.$_.WebView2Loader.dll" })
foreach ($item in $required) {
    if ($names -cnotcontains "AtriKeys.$item") { throw "Missing embedded resource: $item" }
}
$folder = [IO.Directory]::CreateDirectory($OutputDirectory).FullName
if ([IO.Directory]::GetFileSystemEntries($folder).Length -gt 0) { throw "Expected empty directory: $folder" }
foreach ($bad in '3.0','v3.0.0','3.01.0','3.0.0.0','3.0.0-beta','65535.0.0') {
    [IO.File]::WriteAllText("$folder\VERSION", $bad)
    $rejected = $false
    try { [void](Read-SaitriVersion $folder) } catch { $rejected = $true }
    if (!$rejected) { throw "Accepted invalid version $bad" }
}
[IO.File]::WriteAllText("$folder\VERSION", '1.2.3')
[void][IO.Directory]::CreateDirectory("$folder\releases")
[IO.File]::WriteAllText("$folder\releases\1.2.3.json", '{}')
$blocked = $false
try { [void](Get-SaitriIdentity $folder $true) } catch { $blocked = $_.Exception.Message -match 'already distributed' }
if (!$blocked) { throw 'Reuse of a previously issued version was allowed.' }
if ((Get-SaitriIdentity $folder $false) -cne '1.2.3+dev.local') { throw 'Development version not marked.' }
[IO.File]::WriteAllText("$folder\CHANGELOG.md", "## Unreleased")
foreach ($invalid in '1.2.2','1.2.5','1.3.1','2.1.0','1.2.4') {
    [IO.File]::WriteAllText("$folder\VERSION", $invalid)
    $blocked = $false
    try { [void](Get-SaitriIdentity $folder $false) }
    catch {
        $reason = if ($invalid -eq '1.2.4') { 'Missing CHANGELOG' } else { 'Invalid version progression' }
        $blocked = $_.Exception.Message -match $reason
    }
    if (!$blocked) { throw "Unexpected validation for $invalid." }
}
foreach ($valid in '1.2.4','1.3.0','2.0.0') {
    [IO.File]::WriteAllText("$folder\VERSION", $valid)
    [IO.File]::WriteAllText("$folder\CHANGELOG.md", "## [$valid] - 2026-01-01")
    if ((Get-SaitriIdentity $folder $false) -cne "$valid+dev.local") { throw "Expected candidate $valid." }
}
"PASS version $expected, manifest, embedded assets and version guards" | Tee-Object -FilePath "$folder\results.txt"
