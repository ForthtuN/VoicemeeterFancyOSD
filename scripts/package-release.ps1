# Package the clean Windows Actions build; never use an installed app directory.
$ErrorActionPreference = 'Stop'
$project = [xml](Get-Content 'VoicemeeterOsdProgram/VoicemeeterOsdProgram.csproj' -Raw)
$version = $project.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if ($version -notmatch '^\d+\.\d+\.\d+\.\d+$') { throw "Invalid release version: $version" }

function Get-PEMachine($path) {
    $reader = [IO.BinaryReader]::new([IO.File]::OpenRead($path))
    try {
        if ($reader.ReadUInt16() -ne 0x5a4d) { throw "Invalid DOS header: $path" }
        $reader.BaseStream.Position = 0x3c
        $peOffset = $reader.ReadInt32()
        $reader.BaseStream.Position = $peOffset
        if ($reader.ReadUInt32() -ne 0x4550) { throw "Invalid PE header: $path" }
        return $reader.ReadUInt16()
    }
    finally { $reader.Dispose() }
}

$out = New-Item -ItemType Directory -Path 'release-packages'
$checksums = @()
$required = @('VoicemeeterFancyOsd.exe','VoicemeeterFancyOsd.dll',
    'VoicemeeterFancyOsdHost.exe','DXGI.dll','hostfxr.dll',
    'VoicemeeterFancyOsd.runtimeconfig.json','VoicemeeterFancyOsd.deps.json')

foreach ($architecture in @('x64','x86')) {
    $source = Join-Path $PWD "$architecture\Release"
    $stage = New-Item -ItemType Directory -Path "release-stage-$architecture"
    $package = New-Item -ItemType Directory -Path (Join-Path $stage.FullName 'VoicemeeterFancyOSD')
    $requiredForArch = @($required)
    if ($architecture -eq 'x64') { $requiredForArch += 'Presenter/FancyOsdPresenter.exe' }
    foreach ($name in $requiredForArch) {
        if (!(Test-Path -LiteralPath (Join-Path $source $name) -PathType Leaf)) {
            throw "Missing $architecture release file: $name"
        }
    }
    $assembly = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $source 'VoicemeeterFancyOsd.dll'))
    if ($assembly.Version.ToString() -ne $version) { throw "Assembly version mismatch: $($assembly.Version)" }
    $machine = if ($architecture -eq 'x64') { 0x8664 } else { 0x14c }
    foreach ($name in @('VoicemeeterFancyOsd.exe','VoicemeeterFancyOsdHost.exe','DXGI.dll','hostfxr.dll')) {
        if ((Get-PEMachine (Join-Path $source $name)) -ne $machine) {
            throw "Wrong machine architecture for $architecture release: $name"
        }
    }

    Get-ChildItem -LiteralPath $source -Force |
      Where-Object { $_.Name -notin @('HDRProbe','Presenter','config','logs','diagnostics') } |
      ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $package.FullName -Recurse -Force }
    if ($architecture -eq 'x64') {
        $helper = Join-Path $source 'Presenter/FancyOsdPresenter.exe'
        if ((Get-PEMachine $helper) -ne 0x8664) { throw 'Wrong machine architecture for HDR helper' }
        $presenter = New-Item -ItemType Directory -Path (Join-Path $package.FullName 'Presenter')
        Copy-Item -LiteralPath $helper -Destination $presenter.FullName
    }
    foreach ($name in @('LICENSE','README.md','CHANGELOG.md')) {
        Copy-Item -LiteralPath $name -Destination $package.FullName
    }

    # README embeds these public documentation images. Do not copy test output or diagnostics.
    $docImages = New-Item -ItemType Directory -Force -Path (Join-Path $package.FullName 'docs/images')
    foreach ($name in @('fancyosd-enhanced-hero.png','popup-theme-matrix.png','dark-color-picker.png')) {
        Copy-Item -LiteralPath "docs/images/$name" -Destination $docImages.FullName
    }

    # The self-updater expects exactly this top-level directory.
    $zipName = "VoicemeeterFancyOSD-$version-win-$architecture.zip"
    $zip = Join-Path $out.FullName $zipName
    [IO.Compression.ZipFile]::CreateFromDirectory($stage.FullName, $zip,
        [IO.Compression.CompressionLevel]::Optimal, $false)
    $archive = [IO.Compression.ZipFile]::OpenRead($zip)
    try {
        $entries = @($archive.Entries | ForEach-Object { $_.FullName.Replace('\','/') })
        foreach ($name in $requiredForArch + @('LICENSE','README.md','CHANGELOG.md','docs/images/fancyosd-enhanced-hero.png','docs/images/popup-theme-matrix.png','docs/images/dark-color-picker.png')) {
            if ($entries -notcontains "VoicemeeterFancyOSD/$name") { throw "ZIP layout missing: $name" }
        }
        if ($entries | Where-Object { $_ -like 'VoicemeeterFancyOSD/Presenter/*' -and ($architecture -ne 'x64' -or $_ -notin @('VoicemeeterFancyOSD/Presenter/','VoicemeeterFancyOSD/Presenter/FancyOsdPresenter.exe')) }) { throw 'Unexpected presenter ZIP entry' }
        if ($entries | Where-Object { $_ -notlike 'VoicemeeterFancyOSD/*' -or
            $_ -match '(?i)(^|/)(config|logs|diagnostics|HDRProbe)(/|$)' }) {
            throw "Unexpected ZIP entry in $zipName"
        }
    }
    finally { $archive.Dispose() }
    $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    $checksums += "$hash  $zipName"
    Write-Host "Verified $zipName ($architecture, assembly $version, SHA256 $hash)"
}
$checksums | Set-Content -LiteralPath (Join-Path $out.FullName 'SHA256SUMS.txt') -Encoding utf8NoBOM
