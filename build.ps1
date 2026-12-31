param(
    [Parameter(Mandatory=$true)][string]$GameRoot,
    [string]$DotNet = 'dotnet',
    [string]$RefillWav,
    [string]$HeartMedia,
    [string]$TheoMedia,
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
    $mediaPath=''
    if ($HeartMedia) {
        $mediaPath=(Resolve-Path -LiteralPath $HeartMedia).Path
        $expected=@('pulse.wav','bounce.wav','blue_get.wav','orb.rgba','snow.rgba','summit-title.rgba','poemside.rgba')
        foreach($i in 0..13) { $expected+=@('{0:D2}.rgba' -f $i); $expected+=@('white{0:D2}.rgba' -f $i) }
        foreach($i in 0..10) { $expected+=@('spin{0:D2}.rgba' -f $i) }
        if(Compare-Object $expected @(Get-ChildItem -LiteralPath $mediaPath -File -Force -Name) -CaseSensitive) {
            throw 'Unexpected or missing local heart media.'
        }
        $artifact+='-BlueHeart'
    }
    $theoPath=''
    if ($TheoMedia) {
        $theoPath=(Resolve-Path -LiteralPath $TheoMedia).Path
        $expected=@('lift.wav','throw.wav','hit_side.wav','hit_ground.wav')
        if(Test-Path -LiteralPath "$theoPath/hit_soft.wav") { $expected+='hit_soft.wav' }
        if(Compare-Object $expected @(Get-ChildItem -LiteralPath $theoPath -File -Force -Name) -CaseSensitive) {
            throw 'Unexpected or missing local Theo media.'
        }
        $artifact+='-Theo'
    }
    $withVisitor=Test-Path -LiteralPath 'ReleaseMedia' -PathType Container
    if ($withVisitor) {
        foreach ($asset in 'Refill.wav','Visitor.rgba','Laugh.wav') {
            if (!(Test-Path -LiteralPath "ReleaseMedia/$asset" -PathType Leaf)) {
                throw "Missing ReleaseMedia/$asset. Cannot build a partial release."
            }
        }
        if ((Get-Item ReleaseMedia/Visitor.rgba).Length -ne 16384) { throw 'Expected four 32 x 32 RGBA frames.' }
    }
    if ($RefillWav) {
        # A separate DLL for local use. Keep user audio out of the publish workflow.
        $wav=(Resolve-Path -LiteralPath $RefillWav).Path
        $single=New-Item -ItemType Directory -Force "artifacts/$artifact-single"
        & $DotNet build src/CelesteSilk/CelesteSilk.csproj -c Release "-p:GameRoot=$resolvedGame" -p:DeveloperTests=false "-p:RefillWav=$wav" "-p:HeartMedia=$mediaPath" "-p:TheoMedia=$theoPath" "-p:IntermediateOutputPath=obj/single/$artifact/" -o .local-analysis/single-bin
        if ($LASTEXITCODE -ne 0) { throw 'Standalone plugin build failed.' }
        Copy-Item -LiteralPath '.local-analysis/single-bin/CelesteSilk.dll' -Destination $single.FullName -Force
        if (!$Package) { return }
    }
    $sound=if ($withVisitor) { '../../ReleaseMedia/Refill.wav' } else { 'Art/CrystalPulse.wav' }
    $localArgs=@()
    $dll='src/CelesteSilk/bin/Release/netstandard2.1/CelesteSilk.dll'
    if($HeartMedia -or $TheoMedia){
        $localArgs=@("-p:HeartMedia=$mediaPath","-p:TheoMedia=$theoPath","-p:IntermediateOutputPath=obj/$artifact/",'-o',".local-analysis/$artifact")
        $dll=".local-analysis/$artifact/CelesteSilk.dll"
    }
    & $DotNet build src/CelesteSilk/CelesteSilk.csproj -c Release "-p:GameRoot=$resolvedGame" -p:DeveloperTests=false "-p:RefillWav=$sound" @localArgs
    if ($LASTEXITCODE -ne 0) { throw 'Plugin build failed.' }
    if ($withVisitor) {
        & $DotNet build extras/PeakVisitor/PeakVisitor.csproj -c Release "-p:GameRoot=$resolvedGame"
        if ($LASTEXITCODE -ne 0) { throw 'Peak Visitor build failed.' }
    }
    if ($Package) {
        $packageRoot = Join-Path $PSScriptRoot "artifacts/$artifact"
        $pluginRoot = Join-Path $packageRoot 'BepInEx/plugins/CelesteSilk'
        New-Item -ItemType Directory -Force $pluginRoot | Out-Null
        Copy-Item -LiteralPath $dll -Destination $pluginRoot -Force
        if ($withVisitor) {
            $visitorRoot=Join-Path $packageRoot 'BepInEx/plugins/PeakVisitor'
            New-Item -ItemType Directory -Force $visitorRoot | Out-Null
            Copy-Item -LiteralPath 'extras/PeakVisitor/bin/Release/netstandard2.1/PeakVisitor.dll' -Destination $visitorRoot -Force
        }
        # The source package contains the full manual and development records.
        foreach ($file in @('INSTALL.txt','LICENSE','NOTICE')) {
            Copy-Item -LiteralPath $file -Destination $pluginRoot -Force
        }
        $staged=@(Get-ChildItem -LiteralPath $packageRoot -File -Recurse -Force)
        if ($staged.Count -ne (4 + [int]$withVisitor)) {
            throw 'Unexpected files in the installation staging directory.'
        }
        Compress-Archive -Path "$packageRoot/*" -DestinationPath "artifacts/$artifact.zip" -Force
        & ./.github/scripts/check-package.ps1 -Archive "artifacts/$artifact.zip" -Version $version -HeartMedia $mediaPath -TheoMedia $theoPath
        if ($HeartMedia -or $TheoMedia) {
            Get-FileHash -Algorithm SHA256 -LiteralPath "artifacts/$artifact.zip"
            return
        }
        $sourceRoot = Join-Path $PSScriptRoot "artifacts/$artifact-source"
        New-Item -ItemType Directory -Force $sourceRoot | Out-Null
        $sourceFiles = @('.gitignore','.gitattributes','NuGet.Config','build.ps1','INSTALL.txt','README.md','LICENSE','CHANGELOG.md','NOTICE')
        $sourceFiles += 'extras/PeakVisitor/PeakVisitor.cs','extras/PeakVisitor/PeakVisitor.csproj','extras/PeakVisitor/README.md'
        if ($withVisitor) { $sourceFiles += 'ReleaseMedia/Refill.wav','ReleaseMedia/Visitor.rgba','ReleaseMedia/Laugh.wav' }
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
