[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$folder = (New-Item -ItemType Directory -Path $OutputDirectory -Force).FullName
if ([IO.Directory]::GetFileSystemEntries($folder).Length -gt 0) { throw "Expected an empty directory: $folder" }
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
if (!(Test-Path -LiteralPath "$fw\csc.exe")) { $fw = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319" }
foreach ($suite in 'Appearance','AnnualActivity','ShortcutCatalog','SaiKeyEditor','SmallScreen','LargeGallery','BenchTrial','Orbit','Updates') {
    $target = if ($suite -eq 'Appearance') { $folder } else {
        (New-Item -ItemType Directory -Path "$folder\$suite").FullName
    }
    $runner = "$target\$suite.exe"
    $flags = @('/nologo','/target:exe','/langversion:5','/codepage:65001',"/out:$runner","/reference:$fw\System.Xaml.dll")
    if ($suite -eq 'Updates') { $flags += '/reference:System.IO.Compression.dll' }
    foreach ($name in 'WindowsBase','PresentationCore','PresentationFramework','UIAutomationTypes') {
        $flags += "/reference:$fw\WPF\$name.dll"
    }
    if ($suite -eq 'Orbit') { $flags += "$PSScriptRoot\StrokeTests.cs" }
    & "$fw\csc.exe" @flags "$PSScriptRoot\$suite.cs"
    if ($LASTEXITCODE -ne 0) { throw "Could not compile $suite tests." }
    Copy-Item -LiteralPath $Exe -Destination "$target\SAITRI.exe"
    Push-Location -LiteralPath $target
    try {
        & $runner | Tee-Object -FilePath "$target\results.txt"
        if ($LASTEXITCODE -ne 0) { throw "$suite tests failed in $target" }
    } finally { Pop-Location }
}
