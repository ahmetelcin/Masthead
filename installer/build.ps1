# Builds artifacts\Masthead-Setup.exe. Needs the .NET 10 SDK and Inno Setup 6.7 or later.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$app = Join-Path $root 'artifacts\app'
$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 was not found. Get it from https://jrsoftware.org/isinfo.php' }

# Files of an earlier build must not get into the installer.
if (Test-Path $app) { Remove-Item $app -Recurse -Force }
dotnet publish (Join-Path $root 'src\Masthead.App') -c Release -r win-x64 -o $app --nologo -v q
if ($LASTEXITCODE) { throw 'The build failed.' }
& $iscc /Qp (Join-Path $PSScriptRoot 'Masthead.iss')
if ($LASTEXITCODE) { throw 'The installer could not be built.' }
Get-Item (Join-Path $root 'artifacts\Masthead-Setup.exe') | Select-Object FullName, Length
