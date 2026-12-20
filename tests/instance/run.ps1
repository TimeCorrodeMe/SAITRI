[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$folder = [IO.Directory]::CreateDirectory($OutputDirectory).FullName
$second = [IO.Directory]::CreateDirectory("$folder\second").FullName
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
if (!(Test-Path -LiteralPath "$fw\csc.exe")) { $fw = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319" }
$runner = "$folder\InstanceChecks.exe"
$flags = @('/nologo','/langversion:5','/codepage:65001',"/out:$runner",
    "/reference:$fw\WPF\WindowsBase.dll","/reference:$fw\WPF\PresentationCore.dll")
& "$fw\csc.exe" @flags "$PSScriptRoot\InstanceChecks.cs" "$PSScriptRoot\..\..\src\SAITRI\SessionInstance.cs"
if ($LASTEXITCODE -ne 0) { throw 'Could not compile the single-instance checks.' }
Copy-Item -LiteralPath $runner -Destination $second
Push-Location -LiteralPath $folder
try {
    & $runner | Tee-Object -FilePath "$folder\results.txt"
    if ($LASTEXITCODE -ne 0) { throw "Single-instance checks failed in $folder" }
} finally { Pop-Location }
