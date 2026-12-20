[CmdletBinding()]
param([switch]$Official)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
& "$PSScriptRoot\build.ps1" -Official:$Official
$exe = "$PSScriptRoot\artifacts\bin\Release\SAITRI.exe"
$id = [guid]::NewGuid().ToString('N').Substring(0,10)
$reports = "$PSScriptRoot\artifacts\tests\$id"
foreach ($suite in 'version','instance','sai2','photoshop','graphics','appearance') {
    $options = @{ Exe = $exe; OutputDirectory = "$reports\$suite" }
    if ($suite -eq 'version') { $options.Official = $Official }
    & "$PSScriptRoot\tests\$suite\run.ps1" @options
}
Write-Host "All suites passed. Reports: $reports"
