#!/usr/bin/env bash
# Kurulu sistemi yeni paketle günceller. Yeni paketin klasöründe çalıştırın:
#   tar xzf restoran-<sürüm>-linux-x64.tar.gz && cd restoran-<sürüm>-linux-x64 && sudo ./guncelle.sh
#
# Sıra: yedek al → yeni sürümü yan klasöre koy → servisi geçir → sağlık kontrolü.
# Yeni sürüm açılmazsa kendiliğinden ESKİ sürüme döner. Veritabanı ve görsellere dokunulmaz.
set -uo pipefail
export PATH="$PATH:/sbin:/usr/sbin"

[[ $EUID -eq 0 ]] || exec sudo -E "$0" "$@"

PKG_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
APP_DIR=/opt/restoran
PORT=5000
KEEP_RELEASES=3

if [[ -t 1 ]]; then GREEN=$'\e[32m'; RED=$'\e[31m'; RESET=$'\e[0m'; else GREEN=''; RED=''; RESET=''; fi
ok()   { echo "${GREEN}[✔]${RESET} $1"; }
fail() { echo "${RED}[✘]${RESET} $1"; }

NEW_VERSION="$(cat "$PKG_DIR/VERSION")"
[[ -L "$APP_DIR/current" ]] || { fail "Önce ilk kurulum gerekli: sudo ./kur.sh"; exit 1; }
OLD_RELEASE="$(readlink -f "$APP_DIR/current")"
OLD_VERSION="$(cat "$OLD_RELEASE/VERSION" 2>/dev/null || echo bilinmiyor)"

echo "Güncelleme: $OLD_VERSION  →  $NEW_VERSION"
[[ "$OLD_VERSION" == "$NEW_VERSION" ]] && { ok "Bu sürüm zaten kurulu."; exit 0; }

# 1) Yedek
if sudo -u restoran env RESTORAN_DATA=/var/lib/restoran/data RESTORAN_BACKUP=/var/lib/restoran/yedek "$APP_DIR/yedekle.sh" >/dev/null 2>&1; then
  ok "Güncelleme öncesi yedek alındı"
else
  fail "Yedek alınamadı; güncelleme durduruldu (hiçbir şey değişmedi)."; exit 1
fi

# 2) Yedek ve bulut betikleri yeni sürümle birlikte yenilenir
install -m 755 -o root -g root "$PKG_DIR/yedekle.sh" "$APP_DIR/yedekle.sh"
[[ -f "$PKG_DIR/bulut-kur.sh" ]] && install -m 755 -o root -g root "$PKG_DIR/bulut-kur.sh" "$APP_DIR/bulut-kur.sh"

# 3) Yeni sürümü yan klasöre koy
NEW_RELEASE="$APP_DIR/releases/$NEW_VERSION"
rm -rf "$NEW_RELEASE.tmp"
if cp -a "$PKG_DIR/app" "$NEW_RELEASE.tmp" && cp "$PKG_DIR/VERSION" "$NEW_RELEASE.tmp/VERSION" && chmod +x "$NEW_RELEASE.tmp/Restoran.Api"; then
  rm -rf "$NEW_RELEASE"; mv "$NEW_RELEASE.tmp" "$NEW_RELEASE"; chown -R root:root "$NEW_RELEASE"
  ok "Yeni sürüm kopyalandı"
else
  fail "Dosyalar kopyalanamadı; güncelleme durduruldu (hiçbir şey değişmedi)."; exit 1
fi

wait_healthy() {
  local i
  for i in $(seq 1 40); do
    curl -fsS --max-time 3 -o /dev/null "http://127.0.0.1:$PORT/" && return 0
    sleep 1
  done
  return 1
}

# 4) Geçiş
ln -sfn "$NEW_RELEASE" "$APP_DIR/current"
systemctl restart restoran
if wait_healthy; then
  ok "Yeni sürüm çalışıyor"
else
  fail "Yeni sürüm açılmadı. Eski sürüme dönülüyor…"
  journalctl -u restoran -n 12 --no-pager
  ln -sfn "$OLD_RELEASE" "$APP_DIR/current"
  systemctl restart restoran
  if wait_healthy; then ok "Eski sürüme dönüldü ($OLD_VERSION); sistem çalışıyor."; else fail "Eski sürüm de açılmadı: journalctl -u restoran"; fi
  exit 1
fi

# 5) Eski sürümleri temizle (son $KEEP_RELEASES kalır)
ls -1dt "$APP_DIR"/releases/*/ 2>/dev/null | tail -n +"$((KEEP_RELEASES + 1))" | xargs -r rm -rf
ok "Güncelleme tamam: $NEW_VERSION"
