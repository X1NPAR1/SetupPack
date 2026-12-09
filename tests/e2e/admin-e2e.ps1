# Elevated end-to-end verification (runs on a clean Windows CI runner, or locally as admin).
#  1) every real-system test incl. HKLM / services / power / DNS / NIC tweaks (apply -> verify -> revert, diff = 0),
#     winget install/uninstall, app profiles, startup toggle, restore point (client OS only)
#  2) Setup: install previous release -> silent update to the new build (auto-update path) -> uninstall -> residue check
#  3) independent before/after snapshot of the machine state SetupPack touches
# Exit code 0 only when everything passed.
param(
    [string]$Repo = (Resolve-Path "$PSScriptRoot\..\..").Path,
    [string]$Work = "$env:TEMP\sp-e2e",
    [Parameter(Mandatory)][string]$OldSetup,
    [Parameter(Mandatory)][string]$NewSetup,
    [Parameter(Mandatory)][string]$NewVersion
)
$ErrorActionPreference = "Continue"
$PSNativeCommandUseErrorActionPreference = $false
$failures = [System.Collections.Generic.List[string]]::new()
New-Item -ItemType Directory -Force $Work | Out-Null
$Log = "$Work\admin-e2e.log"
Remove-Item $Log -EA SilentlyContinue
function L($m) { "$(Get-Date -f HH:mm:ss) $m" | Tee-Object -FilePath $Log -Append | Write-Host }
function Fail($m) { $failures.Add($m); L "FAIL: $m" }

function Snapshot {
    $o = [ordered]@{}
    $o.PowerPlan = (powercfg /getactivescheme) -join ''
    foreach ($s in 'DiagTrack', 'Fax', 'MapsBroker', 'RetailDemo', 'WerSvc') { $o["svc:$s"] = "$((Get-Service $s -EA SilentlyContinue).StartType)" }
    $o.Dns = (Get-NetAdapter -Physical -EA SilentlyContinue | ? Status -eq 'Up' | % { "$($_.ifIndex)=" + ((Get-DnsClientServerAddress -InterfaceIndex $_.ifIndex -AddressFamily IPv4 -EA SilentlyContinue).ServerAddresses -join ',') }) -join '|'
    $o.Hibernate = "$((Get-ItemProperty HKLM:\SYSTEM\CurrentControlSet\Control\Power -EA SilentlyContinue).HibernateEnabled)"
    foreach ($k in 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DataCollection', 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization',
                   'HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers', 'HKLM:\SYSTEM\CurrentControlSet\Control\PriorityControl',
                   'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile', 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU',
                   'HKLM:\SOFTWARE\Policies\Microsoft\Dsh', 'HKCU:\Control Panel\Mouse', 'HKCU:\System\GameConfigStore') {
        $o["reg:$k"] = ((Get-ItemProperty $k -EA SilentlyContinue).PSObject.Properties | ? Name -notlike 'PS*' | Sort-Object Name | % { "$($_.Name)=$($_.Value)" }) -join ';'
    }
    $o.Programs = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*' -EA SilentlyContinue | % DisplayName | ? { $_ } | Sort-Object) -join '|'
    $o.SetupPackKey = "$(Test-Path 'HKLM:\SOFTWARE\SetupPack')"
    $o.ProgramFiles = "$(@(Get-ChildItem "$env:ProgramFiles\SetupPack" -Recurse -File -Force -EA SilentlyContinue).Count)"
    return $o
}

$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole('Administrators')
L "=== SetupPack admin E2E (admin=$admin, os=$((Get-CimInstance Win32_OperatingSystem).Caption)) ==="
if (-not $admin) { Fail 'not elevated'; exit 1 }
$before = Snapshot

# 1) real-system tests
L '--- 1) dotnet test Category=RealSystem (admin) ---'
$env:SP_REAL = '1'; $env:SP_REAL_ADMIN = '1'
Push-Location $Repo
$out = dotnet test tests\SetupPack.Tests -c Release --no-build --filter 'Category=RealSystem' --logger 'console;verbosity=detailed' 2>&1
$code = $LASTEXITCODE
Pop-Location
$out | Select-String 'APPLY|REVERT|Tweaks:|->|status=|test app|restore point|app:|Passed!|Failed!|Başarılı!|Başarısız!|Expected|FAIL' | % { L $_.Line.Trim() }
if ($code -ne 0) { Fail "RealSystem tests exit code $code" }

# 2) setup install / silent update / uninstall
L '--- 2) setup install -> silent update -> uninstall ---'
$p = Start-Process $OldSetup -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -PassThru
$p.WaitForExit()
$k = Get-ItemProperty HKLM:\SOFTWARE\SetupPack -EA SilentlyContinue
L "install old: exit=$($p.ExitCode) InstallPath=$($k.InstallPath) Version=$($k.Version)"
if ($p.ExitCode -ne 0 -or -not (Test-Path "$env:ProgramFiles\SetupPack\SetupPack.exe")) { Fail 'old setup did not install' }

$p = Start-Process $NewSetup -ArgumentList '/SILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/CLOSEAPPLICATIONS' -PassThru
$p.WaitForExit()
Start-Sleep 8
$k = Get-ItemProperty HKLM:\SOFTWARE\SetupPack -EA SilentlyContinue
$fv = (Get-Item "$env:ProgramFiles\SetupPack\SetupPack.exe" -EA SilentlyContinue).VersionInfo.ProductVersion
L "silent update: exit=$($p.ExitCode) RegVersion=$($k.Version) FileVersion=$fv"
if ($p.ExitCode -ne 0 -or $k.Version -ne $NewVersion -or -not "$fv".StartsWith($NewVersion)) { Fail "update did not produce $NewVersion" }
$relaunched = Get-Process SetupPack -EA SilentlyContinue
L "app started again after silent update: $([bool]$relaunched)"
if (-not $relaunched) { Fail 'app was not relaunched after silent update' }
$relaunched | Stop-Process -Force -EA SilentlyContinue
for ($i = 0; $i -lt 20 -and (Get-Process SetupPack -EA SilentlyContinue); $i++) { Get-Process SetupPack -EA SilentlyContinue | Stop-Process -Force -EA SilentlyContinue; Start-Sleep 1 }
Start-Sleep 2

$p = Start-Process "$env:ProgramFiles\SetupPack\unins000.exe" -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -PassThru
$p.WaitForExit()
# the Inno uninstaller re-launches itself from %TEMP%: wait until the files are gone
for ($i = 0; $i -lt 90 -and (Test-Path "$env:ProgramFiles\SetupPack"); $i++) { Start-Sleep 1 }
Start-Sleep 2
$res = [ordered]@{
    # files, not the folder: an empty folder can briefly stay locked by Search/Defender on servers
    ProgramFiles = @(Get-ChildItem "$env:ProgramFiles\SetupPack" -Recurse -File -Force -EA SilentlyContinue).Count -gt 0
    HklmKey      = Test-Path HKLM:\SOFTWARE\SetupPack
    StartMenu    = Test-Path "$env:ProgramData\Microsoft\Windows\Start Menu\Programs\SetupPack"
    Desktop      = Test-Path "$env:PUBLIC\Desktop\SetupPack.lnk"
    RunValue     = [bool](Get-ItemProperty HKCU:\Software\Microsoft\Windows\CurrentVersion\Run -EA SilentlyContinue).SetupPack
}
L "uninstall: exit=$($p.ExitCode) residue=$(($res.GetEnumerator() | % { "$($_.Key)=$($_.Value)" }) -join ' ')"
if ($p.ExitCode -ne 0 -or ($res.Values -contains $true)) {
    if ($res.ProgramFiles) { Get-ChildItem "$env:ProgramFiles\SetupPack" -Recurse -Force -EA SilentlyContinue | Select-Object -First 30 | % { L "  left: $($_.FullName)" } }
    Get-Process | ? { $_.Path -like "$env:ProgramFiles\SetupPack*" } | % { L "  running: $($_.ProcessName) $($_.Id)" }
    Fail 'uninstall left residue'
}

# 3) before/after snapshot
L '--- 3) system state diff ---'
$after = Snapshot
$diff = 0
foreach ($key in $before.Keys) {
    if ("$($before[$key])" -ne "$($after[$key])") { $diff++; L "DIFF $key :: $($before[$key]) => $($after[$key])" }
}
L "state diff count = $diff"
if ($diff -ne 0) { Fail "machine state changed in $diff place(s)" }

L "=== result: $(if ($failures.Count -eq 0) { 'PASS' } else { 'FAIL: ' + ($failures -join '; ') }) ==="
exit $failures.Count
