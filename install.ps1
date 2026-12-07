# Installs (or updates) the translator for this Windows user and creates its shortcuts:
#   %LOCALAPPDATA%\Programs\Instant Multilingual Translator\IMT.exe, plus Desktop and Start menu shortcuts.
# Run it again after changing the code. ASCII-only on purpose (Windows PowerShell 5.1).
$ErrorActionPreference = 'Stop'
$dest = Join-Path $env:LOCALAPPDATA 'Programs\Instant Multilingual Translator'
$exe = Join-Path $dest 'IMT.exe'
$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = Join-Path $env:ProgramFiles 'dotnet\dotnet.exe' }

# An open copy locks its files: close the installed one before replacing it.
Get-Process IMT -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Stop-Process -Force
Start-Sleep -Milliseconds 500

& $dotnet publish (Join-Path $PSScriptRoot 'src\Imt\Imt.csproj') -c Release -o $dest --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Build failed; nothing new was installed.' }

$shell = New-Object -ComObject WScript.Shell
foreach ($folder in [Environment]::GetFolderPath('Desktop'), [Environment]::GetFolderPath('Programs')) {
    $link = $shell.CreateShortcut((Join-Path $folder 'Instant Multilingual Translator.lnk'))
    $link.TargetPath = $exe
    $link.WorkingDirectory = $dest
    $link.IconLocation = "$exe,0"
    $link.Description = 'Translates part of the screen (Win+Shift+Q)'
    $link.Save()
    "Shortcut: $($link.FullName)"
}
"Installed in: $dest"
