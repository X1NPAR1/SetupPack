# Builds, tests, publishes (self-contained win-x64) and packages SetupPack-Setup-<version>.exe
param([string]$Version = "2.73.2", [switch]$SkipTests)
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

if (-not $SkipTests) {
    dotnet test -c Release
    if ($LASTEXITCODE -ne 0) { throw "tests failed" }
}

Remove-Item artifacts\publish -Recurse -Force -ErrorAction SilentlyContinue
dotnet publish src\SetupPack.App -c Release -r win-x64 --self-contained true -p:Version=$Version -p:PublishReadyToRun=true -o artifacts\publish
if ($LASTEXITCODE -ne 0) { throw "publish failed" }

$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 not found (winget install JRSoftware.InnoSetup)" }
& $iscc "/DAppVersion=$Version" installer\SetupPack.iss
if ($LASTEXITCODE -ne 0) { throw "iscc failed" }
Get-Item "artifacts\SetupPack-Setup-$Version.exe"
