<#
Interactive configuration helper for a production Edge host. It writes an appsettings.Production.json fragment
for Bakery.Acquisition.Edge. It does not fake hardware validation; run validate_edge_hardware.ps1 after this wizard.
#>
param(
  [string]$OutputPath = "edge\\Bakery.Acquisition.Edge\\appsettings.Production.generated.json"
)
$ErrorActionPreference = "Stop"
function Prompt($label, $default) {
  $value = Read-Host "$label [$default]"
  if ([string]::IsNullOrWhiteSpace($value)) { return $default }
  return $value
}
$p1Ip = Prompt "P1_RULER IP" "192.168.10.10"
$p2Ip = Prompt "P2_RULER IP" "192.168.20.10"
$p3Ip = Prompt "P3_RULER IP" "192.168.30.10"
$visIp = Prompt "VIS_INSPECTOR IP" "192.168.40.10"
$p1Nic = Prompt "P1 NIC name" "NIC_P1"
$p2Nic = Prompt "P2 NIC name" "NIC_P2"
$p3Nic = Prompt "P3 NIC name" "NIC_P3"
$visNic = Prompt "VIS NIC name" "NIC_VIS"
$backend = Prompt "Backend ingest URL" "https://backend.example.com/acquisition/ingest/batch"
$raw = Prompt "Raw ring NVMe path" "D:\\BakeryAcquisition\\RawRingBuffer"
$apiKey = Read-Host "Edge ingest API key (will be written to file; use secrets manager for production)"
$config = [ordered]@{
  EdgeAcquisition = [ordered]@{
    ProductionMode = $true
    HardwareRequired = $true
    RejectSimulatorMeasurements = $true
    Backend = [ordered]@{ Enabled = $true; Endpoint = $backend; ApiKey = $apiKey; ApiKeyHeaderName = "X-Edge-Ingest-Key" }
    RawRingBuffer = [ordered]@{ RootPath = $raw; TtlHours = 24; MaxBytes = 536870912000 }
    Devices = @(
      [ordered]@{ DeviceKey="P1_RULER"; Kind="Ruler3D"; IpAddress=$p1Ip; HostNic=$p1Nic; EncoderKey="ENC_P1"; ProfilesPerImage=600; TargetYStepMm=0.5; RectifiedWidthPx=2400; ReflectanceEnabled=$false; ExpectedProfileRateHz=6000 },
      [ordered]@{ DeviceKey="P2_RULER"; Kind="Ruler3D"; IpAddress=$p2Ip; HostNic=$p2Nic; EncoderKey="ENC_P2"; ProfilesPerImage=600; TargetYStepMm=0.5; RectifiedWidthPx=2400; ReflectanceEnabled=$false; ExpectedProfileRateHz=6000 },
      [ordered]@{ DeviceKey="P3_RULER"; Kind="Ruler3D"; IpAddress=$p3Ip; HostNic=$p3Nic; EncoderKey="ENC_P3"; ProfilesPerImage=600; TargetYStepMm=0.5; RectifiedWidthPx=2400; ReflectanceEnabled=$false; ExpectedProfileRateHz=6000 },
      [ordered]@{ DeviceKey="VIS_INSPECTOR"; Kind="Inspector2D"; IpAddress=$visIp; HostNic=$visNic; EncoderKey="ENC_VIS" }
    )
  }
}
New-Item -ItemType Directory -Force -Path (Split-Path $OutputPath) | Out-Null
$config | ConvertTo-Json -Depth 10 | Set-Content -Encoding UTF8 $OutputPath
Write-Host "Wrote $OutputPath"
Write-Host "Next: install SICK SDK, install Edge service, then run scripts/windows/validate_edge_hardware.ps1."
