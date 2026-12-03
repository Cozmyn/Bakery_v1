param(
    [Parameter(Mandatory=$true)][string]$PublishDirectory,
    [string]$ServiceName = "Bakery.Acquisition.Edge",
    [string]$ServiceDisplayName = "Bakery Acquisition Edge",
    [string]$ServiceDescription = "Industrial acquisition Edge service for SICK Ruler and Inspector devices.",
    [string]$RunAs = "LocalSystem"
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path $PublishDirectory)) {
    throw "PublishDirectory not found: $PublishDirectory"
}

$dll = Join-Path $PublishDirectory "Bakery.Acquisition.Edge.dll"
if (-not (Test-Path $dll)) {
    throw "Bakery.Acquisition.Edge.dll not found in $PublishDirectory. Run dotnet publish first."
}

$dotnet = (Get-Command dotnet -ErrorAction Stop).Source
$binPath = "`"$dotnet`" `"$dll`""
$existing = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if ($existing) {
    Write-Host "Stopping existing service $ServiceName"
    Stop-Service -Name $ServiceName -Force -ErrorAction SilentlyContinue
    sc.exe delete $ServiceName | Out-Null
    Start-Sleep -Seconds 2
}

Write-Host "Creating service $ServiceName"
New-Service -Name $ServiceName -DisplayName $ServiceDisplayName -Description $ServiceDescription -BinaryPathName $binPath -StartupType Automatic

Write-Host "Configuring recovery actions"
sc.exe failure $ServiceName reset= 86400 actions= restart/5000/restart/10000/restart/30000 | Out-Null

Write-Host "Starting service $ServiceName"
Start-Service -Name $ServiceName
Get-Service -Name $ServiceName
