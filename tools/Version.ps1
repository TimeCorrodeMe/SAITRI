# Shared by MSBuild, checks and the portable packager.
function Read-SaitriVersion([string]$Root) {
    $value = [IO.File]::ReadAllText((Join-Path $Root 'VERSION')).Trim()
    if ($value -cnotmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$') {
        throw 'VERSION must contain exactly MAJOR.MINOR.PATCH.'
    }
    foreach ($part in $value.Split('.')) {
        if ([int]$part -gt 65534) { throw 'VERSION exceeds the Windows assembly version range.' }
    }
    return $value
}

function Assert-SaitriProgression([string]$Root, [string]$Version, [bool]$Release) {
    $versions = @(Get-ChildItem -LiteralPath "$Root\releases" -Filter '*.json' -File | ForEach-Object { [version]$_.BaseName })
    if (!$versions.Count) { throw 'Missing release history.' }
    if ($Release -and (Test-Path -LiteralPath "$Root\releases\$Version.json")) {
        throw "Version $Version was already distributed. Keep the historical package intact."
    }
    if ($Release) {
        if (!(Test-Path -LiteralPath "$Root\.git")) { throw 'A release requires the Git checkout.' }
        $tags = @(git -C $Root tag --list 'v*')
        if ($LASTEXITCODE -ne 0) { throw 'Cannot read release tags.' }
        $versions += @($tags | Where-Object { $_ -cmatch '^v\d+\.\d+\.\d+$' -and $_ -cne "v$Version" } | ForEach-Object { [version]$_.Substring(1) })
    }
    $previous = $versions | Sort-Object -Descending | Select-Object -First 1
    if (!$Release -and $Version -ceq $previous.ToString()) { return }
    $allowed = @("$($previous.Major).$($previous.Minor).$($previous.Build+1)", "$($previous.Major).$($previous.Minor+1).0", "$($previous.Major+1).0.0")
    if ($Version -notin $allowed) { throw "Invalid version progression from $previous to $Version." }
    $pattern = '(?m)^## \[' + [regex]::Escape($Version) + '\] - ([0-9]{4}-[0-9]{2}-[0-9]{2})\s*$'
    if ([IO.File]::ReadAllText("$Root\CHANGELOG.md") -notmatch $pattern) { throw "Missing CHANGELOG entry for $Version." }
    [void][datetime]::ParseExact($Matches[1], 'yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture)
}

function Get-SaitriIdentity([string]$Root, [bool]$Release) {
    $version = Read-SaitriVersion $Root
    Assert-SaitriProgression $Root $version $Release
    if (!$Release) {
        $suffix = 'local'
        if ((Get-Command git -ErrorAction SilentlyContinue) -and (Test-Path -LiteralPath "$Root\.git")) {
            $id = git -C $Root rev-parse --short=12 --verify --quiet HEAD
            if ($LASTEXITCODE -eq 0) {
                $suffix = "g$id"
                if (git -C $Root status --porcelain --untracked-files=normal) { $suffix += '.dirty' }
            }
        }
        return "$version+dev.$suffix"
    }
    $status = git -C $Root status --porcelain --untracked-files=all
    if ($LASTEXITCODE -ne 0 -or $status) { throw 'Release requires a clean working tree and index.' }
    # The project compiles *.cs. Include ignored files in this check as well.
    $untracked = git -C $Root ls-files --others -- ':(glob)src/SAITRI/*.cs'
    if ($LASTEXITCODE -ne 0 -or $untracked) { throw 'Release sources must all be tracked in Git.' }
    $tags = @(git -C $Root tag --points-at HEAD)
    if ($LASTEXITCODE -ne 0 -or $tags -cnotcontains "v$version") { throw "HEAD must carry tag v$version." }
    return $version
}
