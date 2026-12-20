[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$folder = [IO.Directory]::CreateDirectory($OutputDirectory).FullName
if ([IO.Directory]::GetFileSystemEntries($folder).Length -gt 0) { throw "Expected an empty directory: $folder" }
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
if (!(Test-Path -LiteralPath "$fw\csc.exe")) { $fw = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319" }
$runner = "$folder\SampleMatch.exe"
$flags = @('/nologo','/target:exe','/langversion:5','/codepage:65001','/optimize+',"/out:$runner","/reference:$fw\System.Xaml.dll")
foreach ($name in 'WindowsBase','PresentationCore','PresentationFramework','UIAutomationTypes') {
    $flags += "/reference:$fw\WPF\$name.dll"
}
& "$fw\csc.exe" @flags "$PSScriptRoot\SampleMatch.cs" "$PSScriptRoot\SwatchReplay.cs"
if ($LASTEXITCODE -ne 0) { throw 'Could not compile the sample comparisons.' }
Copy-Item -LiteralPath $Exe -Destination "$folder\SAITRI.exe"
Push-Location -LiteralPath $folder
try {
    & $runner | Tee-Object -FilePath "$folder\results.txt"
    if ($LASTEXITCODE -ne 0) { throw "Sample matching failed in $folder" }
} finally { Pop-Location }
