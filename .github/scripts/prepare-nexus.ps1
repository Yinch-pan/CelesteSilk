$ErrorActionPreference = 'Stop'
$version = ([xml](Get-Content src/CelesteSilk/CelesteSilk.csproj -Raw)).Project.PropertyGroup[0].Version
if ($version -notmatch '^\d+\.\d+\.\d+(\.\d+)?$') { throw "Unexpected project version: $version" }

$zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path release/CelesteSilk.zip))
$tempDll = [IO.Path]::GetTempFileName()
try {
    $prefix = 'BepInEx/plugins/CelesteSilk/'
    $expected = 'CelesteSilk.dll','INSTALL.txt','LICENSE','NOTICE' | ForEach-Object { "$prefix$_" }
    $entries = $zip.Entries | Where-Object Name
    if (Compare-Object $expected @($entries.FullName) -CaseSensitive) { throw 'Unexpected installation archive contents.' }
    [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry("${prefix}CelesteSilk.dll"), $tempDll, $true)
    $assembly = [Reflection.AssemblyName]::GetAssemblyName($tempDll)
    $dllVersion = $assembly.Version
    $expectedVersion = if ($version.Split('.').Count -eq 3) { "$version.0" } else { $version }
    if ($assembly.Name -ne 'CelesteSilk' -or $dllVersion -ne [version]$expectedVersion) {
        throw "Expected CelesteSilk $expectedVersion, found $assembly. Rebuild with -Package."
    }
} finally {
    $zip.Dispose()
    Remove-Item -LiteralPath $tempDll
}

$escaped = [regex]::Escape($version)
$section = [regex]::Match((Get-Content CHANGELOG.md -Raw), "(?ms)^## $escaped(?: [^\r\n]*)?\r?\n(.*?)(?=^## |\z)")
$notes = $section.Groups[1].Value.Trim()
if (!$notes) { throw "Missing CHANGELOG.md entry for $version." }

$filename = Join-Path $env:RUNNER_TEMP "CelesteSilk-$version.zip"
Copy-Item -LiteralPath release/CelesteSilk.zip -Destination $filename -Force
$delimiter = [guid]::NewGuid().ToString()
@("version=$version", "filename=$filename", "notes<<$delimiter", $notes, $delimiter) |
    Add-Content -LiteralPath $env:GITHUB_OUTPUT -Encoding utf8
