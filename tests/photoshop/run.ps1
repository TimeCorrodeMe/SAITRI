[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$product = (Get-Item -LiteralPath $Exe -ErrorAction Stop).FullName
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (!(Test-Path -LiteralPath "$framework\csc.exe")) {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
}
$outputPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$folder = [IO.Directory]::CreateDirectory($outputPath).FullName
if (@(Get-ChildItem -LiteralPath $folder -Force).Count -gt 0) {
    throw "Photoshop checks require an empty output directory: $folder"
}

# Application data is rooted beside the test executable. Always load a copy.
Copy-Item -LiteralPath $product -Destination (Join-Path $folder 'SAITRI.exe')
$runner = Join-Path $folder 'PhotoshopTests.exe'
$options = @('/nologo', '/target:exe', '/langversion:5', '/codepage:65001', "/out:$runner")
$options += Join-Path $PSScriptRoot 'PhotoshopTests.cs'
$options += Join-Path $PSScriptRoot 'BrushFixtures.cs'
& "$framework\csc.exe" @options
if ($LASTEXITCODE -ne 0) { throw 'Photoshop test compilation failed.' }
Push-Location -LiteralPath $folder
try {
    & $runner | Tee-Object -FilePath (Join-Path $folder 'results.txt')
    if ($LASTEXITCODE -ne 0) { throw "Photoshop tests failed. See $folder\results.txt" }
}
finally {
    Pop-Location
}

# Optional ES3 bridge fixtures. Building and running SATRI never requires Node.
$node = Get-Command node.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
if ($node) {
    & $node.Source "$PSScriptRoot\StrokeBridge.js" | Tee-Object -FilePath "$folder\stroke.txt"
    if ($LASTEXITCODE -ne 0) { throw "Photoshop stroke fixture failed. See $folder\stroke.txt" }
} else {
    Write-Host 'Skipped optional Photoshop script fixture (Node.js unavailable).'
}

$gallery = [IO.Directory]::CreateDirectory((Join-Path $folder 'gallery')).FullName
Copy-Item -LiteralPath $product -Destination (Join-Path $gallery 'SAITRI.exe')
$runner = Join-Path $gallery 'PsGalleryTests.exe'
$options = @('/nologo', '/target:exe', '/langversion:5', '/codepage:65001', "/out:$runner", "/reference:$framework\System.Xaml.dll")
foreach ($name in 'WindowsBase','PresentationCore','PresentationFramework') {
    $options += "/reference:$framework\WPF\$name.dll"
}
& "$framework\csc.exe" @options "$PSScriptRoot\PsGalleryTests.cs" "$PSScriptRoot\BrushFixtures.cs" "$PSScriptRoot\SampleRoutes.cs"
if ($LASTEXITCODE -ne 0) { throw 'Photoshop gallery test compilation failed.' }
Push-Location -LiteralPath $gallery
try {
    & $runner | Tee-Object -FilePath (Join-Path $gallery 'results.txt')
    if ($LASTEXITCODE -ne 0) { throw "Photoshop gallery tests failed in $gallery" }
}
finally {
    Pop-Location
}
