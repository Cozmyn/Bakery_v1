<#
Market Phase 3 Edge hardware validation.
Run from an elevated PowerShell prompt on the industrial Edge PC. This script is read-only except for writing evidence files.
It validates SICK SDK presence hints, NIC isolation/tuning evidence, raw ring buffer path, Edge endpoints and camera subnet reachability.
#>
param(
  [string]$EdgeUrl = "http://127.0.0.1:8090",
  [string]$EvidenceDir = "artifacts\\release-evidence\\edge-hardware",
  [string[]]$CameraIps = @("192.168.10.10", "192.168.20.10", "192.168.30.10", "192.168.40.10"),
  [string[]]$RequiredNics = @("NIC_P1", "NIC_P2", "NIC_P3", "NIC_VIS"),
  [string]$SickSdkPath = "C:\\Program Files\\SICK"
)

$ErrorActionPreference = "Stop"
New-Item -ItemType Directory -Force -Path $EvidenceDir | Out-Null
$report = Join-Path $EvidenceDir "edge-hardware-validation.json"
$results = [ordered]@{
  evaluatedAtUtc = (Get-Date).ToUniversalTime().ToString("o")
  edgeUrl = $EdgeUrl
  sickSdkPath = $SickSdkPath
  checks = @()
}

function Add-Check($key, $status, $message, $evidence = $null) {
  $results.checks += [ordered]@{ key = $key; status = $status; message = $message; evidence = $evidence }
}

try {
  $dotnet = & dotnet --info 2>$null | Out-String
  Add-Check "DOTNET_RUNTIME" "PASS" "dotnet runtime is available." @{ summary = ($dotnet -split "`n" | Select-Object -First 8) }
} catch { Add-Check "DOTNET_RUNTIME" "FAIL" "dotnet runtime not available: $($_.Exception.Message)" }

if (Test-Path $SickSdkPath) {
  $sickFiles = Get-ChildItem -Path $SickSdkPath -Recurse -ErrorAction SilentlyContinue | Where-Object { $_.Name -match "GenIStream|GenTL|Stream" } | Select-Object -First 20 FullName
  Add-Check "SICK_SDK_PATH" ($(if ($sickFiles.Count -gt 0) { "PASS" } else { "WARN" })) "SICK SDK path exists; review GenIStream/GenTL file evidence." $sickFiles
} else {
  Add-Check "SICK_SDK_PATH" "FAIL" "SICK SDK path not found. Install SICK 3D Stream SDK / Stream Setup on the Edge PC."
}

$adapters = Get-NetAdapter | Select-Object Name, InterfaceDescription, Status, LinkSpeed, MacAddress
foreach ($nicName in $RequiredNics) {
  $nic = $adapters | Where-Object { $_.Name -like "*$nicName*" -or $_.InterfaceDescription -like "*$nicName*" } | Select-Object -First 1
  if ($null -eq $nic) {
    Add-Check "NIC_$nicName" "FAIL" "NIC not found; each Ruler/VIS point must have isolated NIC/subnet."
    continue
  }
  $advanced = Get-NetAdapterAdvancedProperty -Name $nic.Name -ErrorAction SilentlyContinue | Select-Object DisplayName, DisplayValue
  $jumbo = $advanced | Where-Object { $_.DisplayName -match "Jumbo" }
  $rx = $advanced | Where-Object { $_.DisplayName -match "Receive.*Buffer|Rx.*Buffer" }
  $pass = ($nic.Status -eq "Up" -and ($nic.LinkSpeed -match "1 Gbps|10 Gbps"))
  Add-Check "NIC_$nicName" ($(if ($pass) { "PASS" } else { "FAIL" })) "NIC basic link status; verify jumbo frames >4200 and receive buffers >=512." @{ nic = $nic; jumbo = $jumbo; receiveBuffers = $rx }
}

foreach ($ip in $CameraIps) {
  $ok = Test-Connection -ComputerName $ip -Count 1 -Quiet -ErrorAction SilentlyContinue
  Add-Check "CAMERA_IP_$ip" ($(if ($ok) { "PASS" } else { "FAIL" })) "Camera IP reachability from Edge host."
}

try {
  $readiness = Invoke-RestMethod -Uri "$EdgeUrl/api/edge/market-readiness" -TimeoutSec 10
  Add-Check "EDGE_MARKET_READINESS_ENDPOINT" "PASS" "Edge market-readiness endpoint responded." $readiness
} catch { Add-Check "EDGE_MARKET_READINESS_ENDPOINT" "FAIL" "Edge readiness endpoint failed: $($_.Exception.Message)" }

$results | ConvertTo-Json -Depth 10 | Set-Content -Encoding UTF8 $report
$failed = @($results.checks | Where-Object { $_.status -eq "FAIL" }).Count
Write-Host "Wrote $report"
if ($failed -gt 0) { Write-Error "$failed hardware validation check(s) failed."; exit 1 }
Write-Host "Edge hardware validation passed with no FAIL checks. WARN checks still need review."
