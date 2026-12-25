# Installs the real installer for the whole PC, then uninstalls it. For a disposable, elevated
# Windows (GitHub Actions). On your own PC use test-installer.ps1, which keeps to a test copy.
param([Parameter(Mandatory)][string]$Setup)

$ErrorActionPreference = "Stop"
if (-not $env:GITHUB_ACTIONS) { throw "This installs for the whole PC. Run it in GitHub Actions only." }
$app = Join-Path $env:ProgramFiles "PWE PC MONITOR"
$exe = Join-Path $app "PwePcMonitor.exe"
$link = Join-Path $env:ProgramData "Microsoft\Windows\Start Menu\Programs\PWE PC MONITOR.lnk"
$runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"

function Assert([bool]$Condition, [string]$Name) {
    if (-not $Condition) { throw "FAIL $Name" }
    Write-Host "PASS $Name"
}
function Invoke-Program([string]$File) {
    $process = Start-Process -FilePath $File -ArgumentList "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART" -PassThru
    if (-not $process.WaitForExit(150000)) { throw "$File did not finish" }
    $process.ExitCode
}
function Wait-Until([scriptblock]$Condition) {
    $end = (Get-Date).AddSeconds(20)
    while (-not (& $Condition)) { if ((Get-Date) -gt $end) { return $false }; Start-Sleep -Milliseconds 300 }
    $true
}

Assert ((Invoke-Program $Setup) -eq 0) "Installs for the PC"
Assert (Test-Path -LiteralPath $exe) "Program is in Program Files"
Assert (Test-Path -LiteralPath $link) "Start menu entry"
$version = (Get-Item -LiteralPath $exe).VersionInfo
Assert ($version.ProductName -eq "PWE PC MONITOR" -and $version.ProductVersion -match '^\d+\.\d+\.\d+$') "Product name and version $($version.ProductVersion)"

# Launch at Login still points at a copy that was extracted from a zip.
if (-not (Test-Path $runKey)) { New-Item $runKey | Out-Null }
Set-ItemProperty $runKey "PWE PC MONITOR" "`"$env:SystemRoot\System32\notepad.exe`" --background"
Start-Process -FilePath $exe -ArgumentList "--background", "--safe-mode"
Assert (Wait-Until { (Get-ItemProperty $runKey)."PWE PC MONITOR" -eq "`"$exe`" --background" }) "Launch at Login moves to the installed copy"

Assert ((Invoke-Program (Join-Path $app "unins000.exe")) -eq 0) "Uninstalls while running"
Assert (Wait-Until { -not (Test-Path -LiteralPath $app) }) "Program folder is gone"
Assert (-not (Test-Path -LiteralPath $link)) "Start menu entry is gone"
Assert ($null -eq (Get-ItemProperty $runKey)."PWE PC MONITOR") "Launch at Login is gone"
Write-Host "Release installer checks passed."
