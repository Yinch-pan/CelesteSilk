$ErrorActionPreference = 'Stop'
$version = ([xml](Get-Content src/CelesteSilk/CelesteSilk.csproj -Raw)).Project.PropertyGroup[0].Version
if ($version -notmatch '^\d+\.\d+\.\d+(\.\d+)?$') { throw "Unexpected project version: $version" }

& ./.github/scripts/check-package.ps1 -Archive release/CelesteSilk.zip -Version $version

$escaped = [regex]::Escape($version)
$section = [regex]::Match((Get-Content CHANGELOG.md -Raw), "(?ms)^## $escaped(?: [^\r\n]*)?\r?\n(.*?)(?=^## |\z)")
$notes = $section.Groups[1].Value.Trim()
if (!$notes) { throw "Missing CHANGELOG.md entry for $version." }

$filename = Join-Path $env:RUNNER_TEMP "CelesteSilk-$version.zip"
Copy-Item -LiteralPath release/CelesteSilk.zip -Destination $filename -Force
$delimiter = [guid]::NewGuid().ToString()
@("version=$version", "filename=$filename", "notes<<$delimiter", $notes, $delimiter) |
    Add-Content -LiteralPath $env:GITHUB_OUTPUT -Encoding utf8
