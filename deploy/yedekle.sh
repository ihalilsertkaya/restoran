#!/usr/bin/env bash
# Veritabanı ve ürün görsellerini tek bir tar.gz olarak yedekler; son 14 yedeği tutar.
# Bulut yedeği açıksa (bulut-kur.sh; RESTORAN_CLOUD tanımlıysa) yedekleri rclone ile buluta da kopyalar.
# systemd zamanlayıcısı her gece çalıştırır. Buluta kopyalama dahil elle çalıştırmak için:  sudo systemctl start restoran-yedek
set -euo pipefail

DATA="${RESTORAN_DATA:-/var/lib/restoran/data}"
DEST="${RESTORAN_BACKUP:-/var/lib/restoran/yedek}"
KEEP="${RESTORAN_KEEP:-14}"
CLOUD="${RESTORAN_CLOUD:-}"                       # örn. restoran-yedek:restoran-yedekleri
CLOUD_KEEP_DAYS="${RESTORAN_CLOUD_KEEP_DAYS:-60}" # bulutta bu kadar gün saklanır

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

# Bulut kopyası: yerel yedek ZATEN alınmıştır, bulut hatası onu etkilemez. "copy" bulutta eksik olan tüm
# yedekleri gönderdiği için, internet yok diye kaçan geceler bir sonraki başarılı çalışmada kendiliğinden tamamlanır.
# Sonuç $DEST/.bulut-durum dosyasına yazılır; uygulamadaki Ayarlar → Sistem sayfası bunu okur.
if [[ -n "$CLOUD" ]]; then
  now="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  if out="$(rclone copy "$DEST" "$CLOUD" --include 'yedek-*.tar.gz' --retries 3 --low-level-retries 5 2>&1)"; then
    rclone delete "$CLOUD" --include 'yedek-*.tar.gz' --min-age "${CLOUD_KEEP_DAYS}d" >/dev/null 2>&1 || true
    echo "ok|$now" > "$DEST/.bulut-durum"
    echo "Buluta kopyalandı: $CLOUD"
  else
    reason="$(printf '%s' "$out" | tail -n 1 | tr -d '|' | cut -c1-200)"
    echo "hata|$now|$reason" > "$DEST/.bulut-durum"
    echo "Buluta kopyalanamadı: $reason" >&2
    exit 1
  fi
fi
