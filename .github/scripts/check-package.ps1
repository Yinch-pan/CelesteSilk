param(
    [Parameter(Mandatory=$true)][string]$Archive,
    [Parameter(Mandatory=$true)][string]$Version,
    [string]$HeartMedia,
    [string]$TheoMedia
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Archive))

function Test-PluginContent([string]$Name, [version]$ExpectedVersion, [hashtable]$Media) {
    $entry = $zip.GetEntry("BepInEx/plugins/$Name/$Name.dll")
    $stream = $entry.Open()
    $buffer = [IO.MemoryStream]::new()
    try {
        $stream.CopyTo($buffer)
        $assembly = [Reflection.Assembly]::Load($buffer.ToArray())
        $id = $assembly.GetName()
        if ($assembly.GetManifestResourceNames() -like 'CelesteSilk.Theo.*.rgba') {
            throw 'Use native delivery art only.'
        }
        if (!$TheoMedia -and ($assembly.GetManifestResourceNames() -like 'CelesteSilk.Theo.*')) {
            throw 'The public archive contains local-only Theo media.'
        }
        if (!$HeartMedia -and ($assembly.GetManifestResourceNames() -like 'CelesteSilk.BlueHeart.*')) {
            throw 'The public archive contains local-only heart media.'
        }
        if ($id.Name -cne $Name -or $id.Version -ne $ExpectedVersion) {
            throw "Expected $Name $ExpectedVersion, found $id. Rebuild with -Package."
        }
        foreach ($key in $Media.Keys) {
            $resource = $assembly.GetManifestResourceStream("$Name.$key")
            if (!$resource) { throw "Missing $Name.$key." }
            try {
                $actual = (Get-FileHash -InputStream $resource -Algorithm SHA256).Hash
                $expectedHash = (Get-FileHash -LiteralPath $Media[$key] -Algorithm SHA256).Hash
                if ($actual -ne $expectedHash) { throw "Wrong embedded resource $Name.$key." }
            } finally { $resource.Dispose() }
        }
    } finally {
        $stream.Dispose()
        $buffer.Dispose()
    }
}

try {
    $withVisitor = Test-Path -LiteralPath 'ReleaseMedia' -PathType Container
    $expected = @('CelesteSilk.dll','INSTALL.txt','LICENSE','NOTICE' | ForEach-Object { "BepInEx/plugins/CelesteSilk/$_" })
    if ($withVisitor) { $expected += 'BepInEx/plugins/PeakVisitor/PeakVisitor.dll' }
    $entries = @($zip.Entries | Where-Object Name | ForEach-Object FullName)
    if (Compare-Object $expected $entries -CaseSensitive) { throw 'Unexpected installation archive contents.' }
    $dllVersion = if ($Version.Split('.').Count -eq 3) { "$Version.0" } else { $Version }
    $sound = if ($withVisitor) { 'ReleaseMedia/Refill.wav' } else { 'src/CelesteSilk/Art/CrystalPulse.wav' }
    $media=@{ 'CrystalPulse.wav' = $sound }
    if ($HeartMedia) {
        foreach ($item in Get-ChildItem -LiteralPath $HeartMedia -File) {
            $media["BlueHeart.$($item.Name)"]=$item.FullName
        }
    }
    if ($TheoMedia) {
        foreach ($item in Get-ChildItem -LiteralPath $TheoMedia -File) {
            $media["Theo.$($item.Name)"]=$item.FullName
        }
    }
    Test-PluginContent 'CelesteSilk' $dllVersion $media
    if ($withVisitor) {
        Test-PluginContent 'PeakVisitor' '1.1.0.0' @{
            'Visitor.rgba' = 'ReleaseMedia/Visitor.rgba'
            'Laugh.wav' = 'ReleaseMedia/Laugh.wav'
        }
    }
} finally { $zip.Dispose() }
