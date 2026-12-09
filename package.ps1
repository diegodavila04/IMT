# Builds the package to send to other people: the app with .NET included, plus the user guide (as README.txt),
# the license and the third-party notices, zipped in dist\.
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

Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $true)
'Package ready: {0} ({1:N0} MB)' -f $zip, ((Get-Item $zip).Length / 1MB)
# Publish it with the download: the app is not code-signed, so this is how people check they got the real file.
'SHA-256: {0}' -f (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower()
