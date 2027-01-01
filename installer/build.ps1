# Builds artifacts\Masthead-Setup.exe. Needs the .NET 10 SDK and Inno Setup 6.7 or later.
#Requires -Version 7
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
# The app reads what's new in a version from an invisible comment in its GitHub release.
$notes = Join-Path $root 'artifacts\release-notes.md'
if (Test-Path $notes) {
    # The app doesn't read a longer comment than 20,000 characters, so the oldest versions are left out first.
    $all = Get-Content (Join-Path $root 'src\Masthead.Core\Updates\news.json') -Raw | ConvertFrom-Json -AsHashtable
    do {
        $news = ($all | ConvertTo-Json -Depth 12 -Compress -EscapeHandling EscapeNonAscii).Replace('>', '\u003e')
        $fits = $news.Length -le 19500
        if (-not $fits) {
            if (@($all.older).Count -eq 0) { throw 'news.json is too long.' }
            $all.older = @($all.older | Select-Object -SkipLast 1)
        }
    } until ($fits)
    $text = (Get-Content $notes -Raw) -replace '(?s)\s*<!--\s*news.*?-->', ''
    Set-Content $notes ($text.TrimEnd() + "`n`n<!-- news " + $news + " -->")
}
Get-Item (Join-Path $root 'artifacts\Masthead-Setup.exe') | Select-Object FullName, Length
