# Bump the single product version declared in Directory.Build.props.
#
# Usage:
#   powershell -ExecutionPolicy Bypass -File build\bump-version.ps1 -Version 0.3.0
#
# The script refuses to run on a dirty working tree, validates the SemVer shape,
# and rewrites Version / FileVersion / InformationalVersion in place. It does not
# touch CHANGELOG.md or git tags; see RELEASING.md for the full procedure.

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$Version
)

$ErrorActionPreference = "Stop"

if ($Version -notmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(-[0-9A-Za-z.-]+)?$') {
    throw "Version must be MAJOR.MINOR.PATCH with an optional pre-release suffix, e.g. 0.3.0 or 0.3.0-rc.1."
}

$repo = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$props = Join-Path $repo "Directory.Build.props"

Push-Location $repo
try {
    $dirty = git status --porcelain
    if ($dirty) {
        throw "Working tree is not clean. Commit or stash your changes before bumping the version."
    }
} finally {
    Pop-Location
}

$numeric = ($Version -split '-')[0]
$content = [System.IO.File]::ReadAllText($props)

$content = [regex]::Replace($content, '<Version>[^<]*</Version>', "<Version>$Version</Version>")
$content = [regex]::Replace($content, '<FileVersion>[^<]*</FileVersion>', "<FileVersion>$numeric.0</FileVersion>")
$content = [regex]::Replace($content, '<InformationalVersion>[^<]*</InformationalVersion>', "<InformationalVersion>$Version</InformationalVersion>")

[System.IO.File]::WriteAllText($props, $content, (New-Object System.Text.UTF8Encoding($false)))

Write-Host "Directory.Build.props now declares $Version."
Write-Host "Next: update CHANGELOG.md, build the artifacts, then tag v$Version."
