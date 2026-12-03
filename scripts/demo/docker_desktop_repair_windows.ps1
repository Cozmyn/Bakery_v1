# Safe Docker Desktop / WSL builder-cache repair for Windows.
# Run from PowerShell when a build fails with:
#   write /var/lib/docker/buildkit/containerd-overlayfs/metadata_v2.db: input/output error
#
# This script does NOT delete Docker volumes. It removes build cache and unused
# images/containers only after showing disk usage.

Write-Host "Docker disk usage before cleanup:" -ForegroundColor Cyan
docker system df

Write-Host "`nPruning builder cache older than 24h..." -ForegroundColor Cyan
docker builder prune --filter "until=24h" -f

Write-Host "`nPruning unused Docker objects older than 24h..." -ForegroundColor Cyan
docker system prune --filter "until=24h" -f

Write-Host "`nRestarting WSL/Docker backend. Docker Desktop will reconnect automatically." -ForegroundColor Cyan
wsl --shutdown

Write-Host "`nWait 20-30 seconds, make sure Docker Desktop says Running, then rebuild:" -ForegroundColor Green
Write-Host "docker compose -p bakery_demo --env-file .env.demo -f docker-compose.demo.yml build --no-cache frontend"
Write-Host "docker compose -p bakery_demo --env-file .env.demo -f docker-compose.demo.yml up -d"
