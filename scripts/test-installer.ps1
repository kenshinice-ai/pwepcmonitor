# Installs, starts, upgrades and uninstalls the test copy (see PwePcMonitor.iss) without a UAC prompt.
# It never touches an installed PWE PC MONITOR or a copy that runs from another folder.
param(
    [string]$Payload,
    [string]$Compiler,
    [string]$WorkDir = (Join-Path ([IO.Path]::GetTempPath()) "pwe-installer-test-$PID")
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if (-not $Payload) { $Payload = Join-Path $root "artifacts/win-x64" }
$app = Join-Path $WorkDir "app"
$exe = Join-Path $app "PwePcMonitor.exe"
$runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
$uninstallKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{0D4B7C52-9A0E-4C0B-8B7E-6E1F5C2A9D10}_is1"
New-Item -ItemType Directory -Force $WorkDir | Out-Null

function Assert([bool]$Condition, [string]$Name) {
    if (-not $Condition) { throw "FAIL $Name" }
    Write-Host "PASS $Name"
}
function Invoke-Program([string]$File, [string[]]$Arguments, [int]$Seconds = 150) {
    $process = Start-Process -FilePath $File -ArgumentList $Arguments -PassThru
    if (-not $process.WaitForExit($Seconds * 1000)) { throw "$File did not finish in $Seconds s" }
    $process.ExitCode
}
function Install([string]$Version) {
    Invoke-Program (Join-Path $WorkDir "setup-$Version.exe") @(
        "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/DIR=`"$app`"", "/LOG=`"$(Join-Path $WorkDir "install-$Version.log")`"")
}
function Get-Copy { Get-CimInstance Win32_Process -Filter "Name='PwePcMonitor.exe'" | Where-Object ExecutablePath -eq $exe }
function Wait-Until([scriptblock]$Condition, [int]$Seconds = 20) {
    $end = (Get-Date).AddSeconds($Seconds)
    while (-not (& $Condition)) { if ((Get-Date) -gt $end) { return $false }; Start-Sleep -Milliseconds 300 }
    $true
}

# Two versions of the same payload, compiled side by side.
$options = @{ Payload = $Payload; OutputDir = $WorkDir; TestCopy = $true }
if ($Compiler) { $options.Compiler = $Compiler }
$script = Join-Path $PSScriptRoot "build-installer.ps1"
"0.0.1", "0.0.2" | ForEach-Object -Parallel {
    $o = $using:options
    & $using:script @o -OutputName "setup-$_" -TestVersion $_ | Out-Null
} -ThrottleLimit 2

$previousEntry = (Get-ItemProperty $runKey -ErrorAction SilentlyContinue)."PWE PC MONITOR"
$ownInstance = -not (Get-CimInstance Win32_Process -Filter "Name='PwePcMonitor.exe'")
try {
    Assert ((Install "0.0.1") -eq 0) "Installs"
    Assert (Test-Path -LiteralPath $exe) "Program is in place"
    Assert ((Get-ItemProperty $uninstallKey).DisplayVersion -eq "0.0.1") "Windows lists version 0.0.1"
    foreach ($file in "LICENSE", "THIRD-PARTY-NOTICES.md", "licenses\MPL-2.0.txt") {
        Assert (Test-Path -LiteralPath (Join-Path $app $file)) "Ships $file"
    }

    Start-Process -FilePath $exe -ArgumentList "--background", "--safe-mode"
    Assert (Wait-Until { @(Get-Copy).Count -eq 1 }) "Installed copy starts"
    Start-Sleep -Seconds 2
    if ($ownInstance) {
        Assert ((Invoke-Program $exe @("--background") 15) -eq 0) "Second launch leaves by itself"
    }
    Assert (@(Get-Copy).Count -eq 1) "One copy runs"

    # A fresh account has no Run key yet.
    if (-not (Test-Path $runKey)) { New-Item $runKey | Out-Null }
    Set-ItemProperty $runKey "PWE PC MONITOR" "`"$exe`" --background"
    Assert ((Install "0.0.2") -eq 0) "Upgrades over the running copy"
    Assert (@(Get-Copy).Count -eq 0) "The running copy quit first"
    Assert ((Get-Content (Join-Path $WorkDir "install-0.0.2.log") -Raw).Contains("asked the running copy to quit")) "It was asked, not killed"
    Assert ((Get-ItemProperty $uninstallKey).DisplayVersion -eq "0.0.2") "Windows lists version 0.0.2 once"
    Assert ((Get-ItemProperty $runKey)."PWE PC MONITOR" -eq "`"$exe`" --background") "Upgrade keeps Launch at Login"

    Start-Process -FilePath $exe -ArgumentList "--background", "--safe-mode"
    Assert (Wait-Until { @(Get-Copy).Count -eq 1 }) "Upgraded copy starts"
    Start-Sleep -Seconds 2
    Assert ((Invoke-Program (Join-Path $app "unins000.exe") @("/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART")) -eq 0) "Uninstalls while running"
    Assert (Wait-Until { -not (Test-Path -LiteralPath $app) }) "Install folder is gone"
    Assert (-not (Test-Path $uninstallKey)) "Windows no longer lists it"
    Assert ($null -eq (Get-ItemProperty $runKey)."PWE PC MONITOR") "Launch at Login is gone"
    Write-Host "Installer checks passed."
}
finally {
    Get-Copy | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
    if ($previousEntry) { Set-ItemProperty $runKey "PWE PC MONITOR" $previousEntry }
}
