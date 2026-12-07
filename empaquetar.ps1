# Builds the package to send to other people: the app with .NET included, plus LEEME.txt, zipped in dist\.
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

# Self-contained: .NET travels with the app. Only Spanish framework messages and no debug symbols keep it smaller.
& $dotnet publish (Join-Path $PSScriptRoot 'src\Imt\Imt.csproj') -c Release -r win-x64 --self-contained true `
    -p:SatelliteResourceLanguages=es -p:DebugType=none -o $stage --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'La compilacion fallo; no se genero el paquete.' }
Copy-Item (Join-Path $PSScriptRoot 'LEEME.txt') $stage

Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $true)
'Paquete listo: {0} ({1:N0} MB)' -f $zip, ((Get-Item $zip).Length / 1MB)
