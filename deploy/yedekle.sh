#!/usr/bin/env bash
# Veritabanı ve ürün görsellerini tek bir tar.gz olarak yedekler; son 14 yedeği tutar.
# systemd zamanlayıcısı her gece çalıştırır, elle de çalıştırılabilir:  sudo -u restoran /opt/restoran/yedekle.sh
set -euo pipefail

DATA="${RESTORAN_DATA:-/var/lib/restoran/data}"
DEST="${RESTORAN_BACKUP:-/var/lib/restoran/yedek}"
KEEP="${RESTORAN_KEEP:-14}"

mkdir -p "$DEST"
STAMP="$(date +%Y-%m-%d_%H%M%S)"
WORK="$(mktemp -d "$DEST/.hazirlaniyor.XXXXXX")"
trap 'rm -rf "$WORK"' EXIT

# SQLite dosyası açıkken düz kopyalanmaz (WAL); sqlite3 .backup tutarlı bir kopya verir.
if [[ -f "$DATA/restoran.db" ]]; then
  sqlite3 "$DATA/restoran.db" ".backup '$WORK/restoran.db'"
fi
[[ -d "$DATA/images" ]] && cp -a "$DATA/images" "$WORK/images"

tar -C "$WORK" -czf "$DEST/yedek-$STAMP.tar.gz" .
ls -1t "$DEST"/yedek-*.tar.gz | tail -n +"$((KEEP + 1))" | xargs -r rm -f
echo "Yedek alındı: $DEST/yedek-$STAMP.tar.gz"
