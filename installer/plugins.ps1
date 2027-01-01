# Builds the plugins and writes their packages and the signed catalog to docs\plugins, where Masthead looks for them.
# Asks for the signing key's passphrase. Nothing is published until you commit and push.
#Requires -Version 7
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = Join-Path $root 'artifacts\plugins'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
# Riot Games asks that every product for its players is registered first: https://developer.riotgames.com/policies/general
$held = 'lol'
foreach ($manifest in Get-ChildItem (Join-Path $root 'src\Plugins\*\plugin.json')) {
    $id = (Get-Content $manifest -Raw | ConvertFrom-Json).id
    if ($id -in $held) { Write-Host "$id isn't published yet."; continue }
    dotnet publish $manifest.DirectoryName -c Release -o (Join-Path $out $id) --nologo -v q
    if ($LASTEXITCODE) { throw "$id could not be built." }
}
dotnet run --project (Join-Path $root 'tools\MastheadSign') -c Release -- plugins $out (Join-Path $root 'docs\plugins')
if ($LASTEXITCODE) { throw 'The catalog was not signed.' }
