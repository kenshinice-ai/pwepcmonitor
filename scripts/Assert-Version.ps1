# The version stands in the project file and in README.md. On a tag, it must also be the tag, and
# docs/release-notes must hold the text for the release page.
param([string]$Tag)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$version = ([xml](Get-Content -LiteralPath (Join-Path $root "src/Pwe.PcMonitor/Pwe.PcMonitor.csproj") -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$readme = [regex]::Match((Get-Content -LiteralPath (Join-Path $root "README.md") -Raw), 'Current release version: \*\*([^*]+)\*\*').Groups[1].Value
if ($version -ne $readme) { throw "The project says $version and README.md says $readme." }
if ($Tag) {
    if ($Tag -ne "v$version") { throw "The tag is $Tag and the project says $version." }
    if (-not (Test-Path -LiteralPath (Join-Path $root "docs/release-notes/$Tag.md"))) { throw "docs/release-notes/$Tag.md is missing." }
}
Write-Host "Version $version is the same everywhere"
