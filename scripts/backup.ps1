# Manual database backup (development): writes backups/selcuk_sds_<timestamp>.dump using pg_dump inside the
# postgres container. Restore steps: docs/yedekleme-ve-geri-yukleme.md
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dir = Join-Path $root 'backups'
New-Item -ItemType Directory -Force $dir | Out-Null
$name = "selcuk_sds_$(Get-Date -Format 'yyyyMMdd_HHmmss').dump"
docker exec selcuk-sds-postgres pg_dump -U sds -d selcuk_sds -Fc -f "/tmp/$name"
docker cp "selcuk-sds-postgres:/tmp/$name" (Join-Path $dir $name)
Write-Host "Yedek alindi: backups/$name"
