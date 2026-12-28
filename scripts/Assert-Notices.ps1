# Stops the packaging when a bundled library has no entry in THIRD-PARTY-NOTICES.md, and adds the
# licence files of the .NET runtime that travels with the app.
param(
    [Parameter(Mandatory)][string]$Output,
    [Parameter(Mandatory)][string]$Runtime
)

$ErrorActionPreference = "Stop"
$libraries = (Get-Content -LiteralPath (Join-Path $Output "PwePcMonitor.deps.json") -Raw | ConvertFrom-Json).libraries.PSObject.Properties.Name
$notices = Get-Content -LiteralPath (Join-Path $Output "THIRD-PARTY-NOTICES.md") -Raw

# System.* packages are part of .NET; the runtime's own files below cover them.
$missing = @($libraries | ForEach-Object { ($_ -split "/")[0] } |
    Where-Object { $_ -notmatch '^(PwePcMonitor$|runtimepack\.|System\.)' -and -not $notices.Contains("``$_``") })
if ($missing) { throw "THIRD-PARTY-NOTICES.md has no entry for: $($missing -join ', ')" }

foreach ($link in [regex]::Matches($notices, "\]\((licenses/[^)]+)\)")) {
    $file = $link.Groups[1].Value
    if (-not (Test-Path -LiteralPath (Join-Path $Output $file))) { throw "THIRD-PARTY-NOTICES.md names $file, which is not in the package." }
}

$pack = $libraries | Where-Object { $_ -match "^runtimepack\.Microsoft\.NETCore\.App\.Runtime\.$([regex]::Escape($Runtime))/" } | Select-Object -First 1
if (-not $pack) { throw "The package does not say which .NET runtime it carries." }
$packages = ((dotnet nuget locals global-packages --list) -replace "^.*?global-packages:\s*", "" | Select-Object -Last 1).Trim()
$source = Join-Path $packages "microsoft.netcore.app.runtime.$Runtime/$(($pack -split '/')[1])"
Copy-Item -LiteralPath (Join-Path $source "LICENSE.TXT") -Destination (Join-Path $Output "licenses/dotnet-LICENSE.txt")
Copy-Item -LiteralPath (Join-Path $source "THIRD-PARTY-NOTICES.TXT") -Destination (Join-Path $Output "licenses/dotnet-THIRD-PARTY-NOTICES.txt")
Write-Host "Licence notices cover every bundled library"
