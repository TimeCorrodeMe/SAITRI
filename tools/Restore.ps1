[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot
$lock = Get-Content -LiteralPath "$root\dependencies.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$cache = [IO.Directory]::CreateDirectory("$root\artifacts\packages").FullName
$deps = [IO.Directory]::CreateDirectory("$root\artifacts\deps").FullName
$ProgressPreference = 'SilentlyContinue'
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Restore-SaitriPackage([string]$Name, $Package, [string]$Pattern) {
    $id = $Package.id.ToLowerInvariant()
    $file = "$id.$($Package.version).nupkg"
    $path = Join-Path $cache $file
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) {
        $url = "https://api.nuget.org/v3-flatcontainer/$id/$($Package.version)/$file"
        Write-Host "Restoring $file"
        $part = "$path.$([guid]::NewGuid().ToString('N')).part"
        try {
            [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
            Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $part -TimeoutSec 300
            [IO.File]::Move($part, $path)
        } finally {
            if (Test-Path -LiteralPath $part) { Remove-Item -LiteralPath $part -Force }
        }
    }
    $folder = [IO.Directory]::CreateDirectory("$deps\$Name").FullName
    $archive = [IO.Compression.ZipFile]::OpenRead($path)
    try {
        foreach ($entry in $archive.Entries) {
            if ($entry.FullName -notmatch $Pattern) { continue }
            $dest = [IO.Path]::GetFullPath((Join-Path $folder $entry.FullName))
            if (!$dest.StartsWith($folder + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "Invalid path in $file" }
            [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest))
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $dest, $true)
        }
    } finally { $archive.Dispose() }
}

Restore-SaitriPackage webview2 $lock.webview2 '^(lib/net462/Microsoft\.Web\.WebView2\.(Core|Wpf)\.dll|runtimes/win-(x86|x64|arm64)/native/WebView2Loader\.dll)$'
Restore-SaitriPackage net48 $lock.net48 '^build/\.NETFramework/v4\.8/([^/]+\.dll|RedistList/FrameworkList\.xml|Facades/[^/]+\.dll)$'
