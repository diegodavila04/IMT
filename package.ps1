# Builds the package to send to other people: the app with .NET included, plus the user guide (as README.txt),
# the license, the third-party notices and their full license texts, zipped in dist\.
# The other PC needs nothing installed. Run it again after changing the code.
# ASCII-only on purpose (Windows PowerShell 5.1).
$ErrorActionPreference = 'Stop'
$name = 'Instant Multilingual Translator'
$dist = Join-Path $PSScriptRoot 'dist'
$stage = Join-Path $dist $name
$zip = Join-Path $dist 'InstantMultilingualTranslator-win-x64.zip'
$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = Join-Path $env:ProgramFiles 'dotnet\dotnet.exe' }

if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
if (Test-Path $zip) { Remove-Item $zip -Force }

# Self-contained: .NET travels with the app. The app is in English, so the framework needs no translated messages.
& $dotnet publish (Join-Path $PSScriptRoot 'src\Imt\Imt.csproj') -c Release -r win-x64 --self-contained true `
    -p:SatelliteResourceLanguages=en -p:DebugType=none -o $stage --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Build failed; no package was created.' }
Copy-Item (Join-Path $PSScriptRoot 'docs\USER_GUIDE.txt') (Join-Path $stage 'README.txt')
Copy-Item (Join-Path $PSScriptRoot 'LICENSE'), (Join-Path $PSScriptRoot 'THIRD_PARTY_NOTICES.md') $stage

# Full license texts of what ships in the zip: Apache 2.0 (PaddleOCR models, RapidOcrNet), plus the license and
# notice files of every NuGet package and of the .NET runtime packs, taken from the packages used for this build.
$licenses = Join-Path $stage 'licenses'
Copy-Item (Join-Path $PSScriptRoot 'licenses') $licenses -Recurse
$assets = Get-Content (Join-Path $PSScriptRoot 'src\Imt\obj\project.assets.json') -Raw | ConvertFrom-Json
$packages = @($assets.packageFolders.PSObject.Properties.Name)[0]
$sources = @($assets.libraries.PSObject.Properties | Where-Object { $_.Value.type -eq 'package' -and $_.Name -notmatch 'NativeAssets\.(Linux|macOS)' } |
    ForEach-Object { @{ Name = $_.Name.Split('/')[0]; Dir = Join-Path $packages $_.Value.path } })
foreach ($fx in (Get-Content (Join-Path $stage 'IMT.runtimeconfig.json') -Raw | ConvertFrom-Json).runtimeOptions.includedFrameworks) {
    $sources += @{ Name = $fx.name; Dir = Join-Path $packages ('{0}.runtime.win-x64\{1}' -f $fx.name.ToLower(), $fx.version) }
}
$seen = @{}
foreach ($source in $sources) {
    Get-ChildItem $source.Dir -File -ErrorAction SilentlyContinue | Where-Object { $_.Name -match '^(license|third.?party.?notices)' } | ForEach-Object {
        $hash = (Get-FileHash $_.FullName).Hash
        if (-not $seen.ContainsKey($hash)) { $seen[$hash] = $true; Copy-Item $_.FullName (Join-Path $licenses ('{0}-{1}' -f $source.Name, $_.Name)) }
    }
}
if (-not (Get-ChildItem $licenses -Filter 'Microsoft.NETCore.App-*')) { throw 'The .NET runtime license was not found; no package was created.' }

Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $true)
'Package ready: {0} ({1:N0} MB)' -f $zip, ((Get-Item $zip).Length / 1MB)
# Publish it with the download: the app is not code-signed, so this is how people check they got the real file.
'SHA-256: {0}' -f (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower()
