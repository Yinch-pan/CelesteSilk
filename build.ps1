param(
    [Parameter(Mandatory=$true)][string]$GameRoot,
    [string]$DotNet = 'dotnet',
    [string]$RefillWav,
    [switch]$Package
)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $resolvedGame = (Resolve-Path -LiteralPath $GameRoot).Path
    & $DotNet run --project tests/CelesteSilk.Tests.csproj -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Movement tests failed.' }
    $version=([xml](Get-Content src/CelesteSilk/CelesteSilk.csproj -Raw)).Project.PropertyGroup[0].Version
    $artifact="CelesteSilk-$version"
    if ($RefillWav) {
        # A separate DLL for local use. Keep user audio out of the publish workflow.
        $wav=(Resolve-Path -LiteralPath $RefillWav).Path
        $single=New-Item -ItemType Directory -Force "artifacts/$artifact-single"
        & $DotNet build src/CelesteSilk/CelesteSilk.csproj -c Release "-p:GameRoot=$resolvedGame" -p:DeveloperTests=false "-p:RefillWav=$wav" "-p:IntermediateOutputPath=obj/single/" -o .local-analysis/single-bin
        if ($LASTEXITCODE -ne 0) { throw 'Standalone plugin build failed.' }
        Copy-Item -LiteralPath '.local-analysis/single-bin/CelesteSilk.dll' -Destination $single.FullName -Force
        if (!$Package) { return }
    }
    & $DotNet build src/CelesteSilk/CelesteSilk.csproj -c Release "-p:GameRoot=$resolvedGame" -p:DeveloperTests=false "-p:RefillWav=Art/CrystalPulse.wav"
    if ($LASTEXITCODE -ne 0) { throw 'Plugin build failed.' }
    if ($Package) {
        $packageRoot = Join-Path $PSScriptRoot "artifacts/$artifact"
        $pluginRoot = Join-Path $packageRoot 'BepInEx/plugins/CelesteSilk'
        New-Item -ItemType Directory -Force $pluginRoot | Out-Null
        Copy-Item -LiteralPath 'src/CelesteSilk/bin/Release/netstandard2.1/CelesteSilk.dll' -Destination $pluginRoot -Force
        # Everything in the installation archive stays under the plugin's folder.
        # The source package contains the full manual and development records.
        foreach ($file in @('INSTALL.txt','LICENSE','NOTICE')) {
            Copy-Item -LiteralPath $file -Destination $pluginRoot -Force
        }
        $files=Get-ChildItem -LiteralPath $packageRoot -File -Recurse -Force
        if ($files.Count -ne 4 -or ($files | Where-Object { $_.DirectoryName -ne $pluginRoot })) {
            throw 'Unexpected files in the installation staging directory.'
        }
        Compress-Archive -Path "$packageRoot/*" -DestinationPath "artifacts/$artifact.zip" -Force
        $sourceRoot = Join-Path $PSScriptRoot "artifacts/$artifact-source"
        New-Item -ItemType Directory -Force $sourceRoot | Out-Null
        $sourceFiles = @('.gitignore','.gitattributes','NuGet.Config','build.ps1','INSTALL.txt','README.md','LICENSE','CHANGELOG.md','NOTICE')
        $sourceFiles += Get-ChildItem -Path 'src','tests','docs','.github' -Recurse -File |
            Where-Object { $_.FullName -notmatch '[\\/](bin|obj|Audio)[\\/]' } |
            ForEach-Object { $_.FullName.Substring($PSScriptRoot.Length).TrimStart([char[]]'\/') }
        foreach ($file in $sourceFiles) {
            $destination = Join-Path $sourceRoot $file
            New-Item -ItemType Directory -Force (Split-Path $destination -Parent) | Out-Null
            Copy-Item -LiteralPath $file -Destination $destination -Force
        }
        if (Get-ChildItem -LiteralPath $sourceRoot -File -Recurse -Filter 'Needolin*.wav') {
            throw 'Local audio must stay outside the source archive.'
        }
        Compress-Archive -Path "$sourceRoot/*" -DestinationPath "artifacts/$artifact-source.zip" -Force
        $files=Get-FileHash -Algorithm SHA256 -LiteralPath "artifacts/$artifact.zip","artifacts/$artifact-source.zip"
        $files | ForEach-Object { "$($_.Hash)  $(Split-Path $_.Path -Leaf)" } |
            Set-Content -Encoding ascii -LiteralPath "artifacts/$artifact-SHA256.txt"
        # This tracked copy is the input to the Nexus publish workflow.
        New-Item -ItemType Directory -Force release | Out-Null
        Copy-Item -LiteralPath "artifacts/$artifact.zip" -Destination release/CelesteSilk.zip -Force
        $files
    }
} finally { Pop-Location }
