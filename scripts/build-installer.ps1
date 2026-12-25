# Compiles installer/PwePcMonitor.iss from a published folder and writes a .sha256 beside it.
param(
    [string]$Payload,
    [string]$OutputDir,
    [string]$OutputName = "pwe-pc-monitor-win-x64-dev-setup",
    [string]$Compiler,
    # Installer tests only: see the head of PwePcMonitor.iss.
    [switch]$TestCopy,
    [string]$TestVersion
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if (-not $Payload) { $Payload = Join-Path $root "artifacts/win-x64" }
if (-not $OutputDir) { $OutputDir = Join-Path $root "artifacts" }
$Payload = (Resolve-Path -LiteralPath $Payload).Path
New-Item -ItemType Directory -Force $OutputDir | Out-Null
$OutputDir = (Resolve-Path -LiteralPath $OutputDir).Path
if (-not (Test-Path -LiteralPath (Join-Path $Payload "PwePcMonitor.exe"))) { throw "No PwePcMonitor.exe in $Payload" }

if (-not $Compiler) {
    $Compiler = @(
        (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
        "$env:ProgramFiles\Inno Setup 7\ISCC.exe"
        "${env:ProgramFiles(x86)}\Inno Setup 7\ISCC.exe"
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
    ) | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
}
if (-not $Compiler) { throw "Inno Setup was not found. Install it, or pass -Compiler <path to ISCC.exe>." }

$arguments = @("/Qp", "/DPayload=$Payload", "/DOutputDir=$OutputDir", "/DOutputName=$OutputName")
if ($TestCopy) { $arguments += "/DTestCopy" }
if ($TestVersion) { $arguments += "/DTestVersion=$TestVersion" }
& $Compiler @arguments (Join-Path $root "installer/PwePcMonitor.iss")
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed with code $LASTEXITCODE" }

$setup = Join-Path $OutputDir "$OutputName.exe"
$hash = (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  $OutputName.exe" | Set-Content -LiteralPath (Join-Path $OutputDir "$OutputName.sha256") -Encoding ascii -NoNewline
Write-Host "Packaged $setup"
Write-Host "SHA-256 $hash"
