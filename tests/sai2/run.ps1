[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$product = (Resolve-Path -LiteralPath $Exe).ProviderPath
if (-not (Test-Path -LiteralPath $product -PathType Leaf)) { throw "Invalid SAITRI executable: $product" }

# Keep the test runner's AppDomain and every generated file out of the product folder.
$path = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$out = [IO.Directory]::CreateDirectory($path).FullName
if ([IO.Directory]::GetFileSystemEntries($out).Length -ne 0) { throw "Expected an empty test directory: $out" }

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
$runner = Join-Path $out 'SaiProfileTests.exe'
$source = Join-Path $PSScriptRoot 'SaiProfileTests.cs'
& $compiler /nologo /target:exe /langversion:5 /codepage:65001 /optimize+ "/out:$runner" $source
if ($LASTEXITCODE -ne 0) { throw 'Could not compile the SAI2 regression tests.' }
Copy-Item -LiteralPath $product -Destination (Join-Path $out 'SAITRI.exe')
Push-Location -LiteralPath $out
try {
    & $runner | Tee-Object -FilePath (Join-Path $out 'results.txt')
    if ($LASTEXITCODE -ne 0) { throw "SAI2 regression failed. Fixtures retained at $out" }
}
finally {
    Pop-Location
}
