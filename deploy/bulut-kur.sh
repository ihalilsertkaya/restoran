#!/usr/bin/env bash
# Gece yedeğini buluta da kopyalar (rclone ile: Google Drive, Dropbox, OneDrive, S3, SFTP…).
#
#   sudo ./bulut-kur.sh            Sihirbaz: rclone'u kurar, bulut hesabını bağlatır, dener, açar.
#   sudo ./bulut-kur.sh --durum    Bulut yedeğinin şu anki durumunu gösterir.
#   sudo ./bulut-kur.sh --kapat    Bulut yedeğini kapatır ve bulut erişim bilgisini bu bilgisayardan siler.
#                                  (Bulutta zaten duran yedeklere dokunmaz.)
#
# Önce kur.sh çalışmış olmalı. Kurulumdan sonra her gece 04:30'da yedek önce yerelde alınır, sonra buluta
# kopyalanır. İnternet yoksa yerel yedek yine alınır; kaçan geceler bir sonraki başarılı çalışmada tamamlanır.
# Yedek içinde tüm adisyon ve cari verisi vardır: bu iş için ayrı, sadece sizin erişebildiğiniz bir hesap kullanın.

set -uo pipefail
export PATH="$PATH:/sbin:/usr/sbin"

DATA_DIR=/var/lib/restoran
BACKUP_DIR="$DATA_DIR/yedek"
CONF="$DATA_DIR/rclone.conf"
ENV_FILE="$DATA_DIR/bulut.env"
STATUS_FILE="$BACKUP_DIR/.bulut-durum"
REMOTE=restoran-yedek
REMOTE_PATH=restoran-yedekleri
SERVICE_USER=restoran

MODE=wizard
case "${1:-}" in
  --durum) MODE=status ;;
  --kapat) MODE=off ;;
  "") ;;
  -h|--help) sed -n '2,12p' "$0"; exit 0 ;;
  *) echo "Bilinmeyen seçenek: $1 (kullanım için --help)"; exit 2 ;;
esac

[[ $EUID -eq 0 ]] || exec sudo -E "$0" "$@"

if [[ -t 1 ]]; then GREEN=$'\e[32m'; RED=$'\e[31m'; GRAY=$'\e[90m'; BOLD=$'\e[1m'; RESET=$'\e[0m'; else GREEN=''; RED=''; GRAY=''; BOLD=''; RESET=''; fi
ok()   { printf '%s[✔]%s %s\n' "$GREEN" "$RESET" "$1"; }
fail() { printf '%s[✘]%s %s\n' "$RED" "$RESET" "$1"; [[ -n "${2:-}" ]] && printf '%s\n' "$2" | sed 's/^/      ↳ /'; }
skip() { printf '%s[–]%s %s\n' "$GRAY" "$RESET" "$1"; }

as_service() { runuser -u "$SERVICE_USER" -- env RCLONE_CONFIG="$CONF" "$@"; }
remote_exists() { as_service rclone listremotes 2>/dev/null | grep -qx "$REMOTE:"; }

# ------------------------------------------------------------------ durum
if [[ $MODE == status ]]; then
  echo "${BOLD}Bulut yedeği durumu${RESET}"; echo
  if [[ -f "$ENV_FILE" ]]; then ok "Açık (hedef: $(grep '^RESTORAN_CLOUD=' "$ENV_FILE" | cut -d= -f2-))"; else skip "Kapalı (açmak için: sudo ./bulut-kur.sh)"; fi
  if [[ -f "$STATUS_FILE" ]]; then
    IFS='|' read -r state when reason < "$STATUS_FILE"
    if [[ "$state" == ok ]]; then ok "Son başarılı kopyalama: $when"; else fail "Son deneme başarısız ($when)" "$reason"; fi
  else
    skip "Henüz bulut kopyalaması yapılmadı"
  fi
  if command -v rclone >/dev/null && remote_exists; then
    n="$(as_service rclone lsf "$REMOTE:$REMOTE_PATH" --include 'yedek-*.tar.gz' 2>/dev/null | wc -l)"
    echo "      Bulutta $n yedek dosyası var."
  fi
  exit 0
fi

# ------------------------------------------------------------------ kapat
if [[ $MODE == off ]]; then
  echo "${BOLD}Bulut yedeği kapatılıyor${RESET}"; echo
  rm -f "$ENV_FILE" "$STATUS_FILE"; ok "Bulut yedeği kapatıldı (yerel gece yedeği devam eder)"
  if [[ -f "$CONF" ]]; then rm -f "$CONF"; ok "Bulut erişim bilgisi bu bilgisayardan silindi ($CONF)"; fi
  echo "Bulutta duran yedek dosyalarına dokunulmadı. rclone paketi bırakıldı."
  exit 0
fi

# ------------------------------------------------------------------ sihirbaz
echo "${BOLD}Bulut yedeği kurulumu${RESET}"; echo

if [[ ! -d "$DATA_DIR" ]] || ! id "$SERVICE_USER" &>/dev/null || [[ ! -f /etc/systemd/system/restoran-yedek.service ]]; then
  fail "Önce ilk kurulum gerekli" "sudo ./kur.sh"; exit 1
fi
grep -q '^EnvironmentFile=' /etc/systemd/system/restoran-yedek.service || {
  fail "Yedek servisi eski sürüm" "Önce yeni paketle: sudo ./kur.sh --sadece yedek"; exit 1; }

# 1) rclone
if command -v rclone >/dev/null; then
  skip "rclone zaten kurulu ($(rclone version 2>/dev/null | head -n1))"
else
  if out="$(DEBIAN_FRONTEND=noninteractive apt-get install -y rclone 2>&1)"; then ok "rclone kuruldu"; else fail "rclone kurulamadı" "$(printf '%s' "$out" | tail -n 4)"; exit 1; fi
fi

# 2) Bulut hesabı
if remote_exists; then
  skip "Bulut hesabı zaten tanımlı ('$REMOTE'). Yeniden tanımlamak için önce: sudo ./bulut-kur.sh --kapat"
else
  cat <<EOF

${BOLD}Bulut hesabını tanımlayın${RESET} (rclone sorularını yanıtlayarak):
  • n  (New remote)  →  name:  ${BOLD}$REMOTE${RESET}   (adı tam olarak böyle yazın)
  • Storage: listeden bulutunuzu seçin (drive = Google Drive, dropbox, onedrive, s3, sftp …)
  • client_id / client_secret / diğer sorular: boş bırakıp Enter
  • "Use auto config?"  sorusuna  ${BOLD}n${RESET}  deyin (bu bilgisayarda tarayıcı yok).
    rclone size bir komut gösterecek:  rclone authorize "drive" "..."
    Bu komutu, tarayıcısı olan başka bir bilgisayarda (rclone kuruluysa) çalıştırın, açılan sayfada
    hesabınıza izin verin, ekrana gelen kodu buraya yapıştırın.
  • Sonunda  y  ile onaylayıp  q  ile çıkın.

EOF
  read -r -p "Hazır olunca Enter'a basın: " _
  install -d -m 700 -o "$SERVICE_USER" -g "$SERVICE_USER" "$(dirname "$CONF")"
  as_service rclone config
  if ! remote_exists; then fail "'$REMOTE' adlı bulut hesabı tanımlanmadı" "Adı tam olarak '$REMOTE' yazdığınızdan emin olup betiği tekrar çalıştırın."; exit 1; fi
  chmod 600 "$CONF"; chown "$SERVICE_USER:$SERVICE_USER" "$CONF"
  ok "Bulut hesabı tanımlandı"
fi

# 3) Bağlantı testi
probe="$(mktemp)"; echo "bağlantı testi $(date -u +%FT%TZ)" > "$probe"; chmod 644 "$probe"
if out="$(as_service rclone copyto "$probe" "$REMOTE:$REMOTE_PATH/.baglanti-testi" 2>&1 && as_service rclone deletefile "$REMOTE:$REMOTE_PATH/.baglanti-testi" 2>&1)"; then
  ok "Buluta dosya yüklenebiliyor ($REMOTE:$REMOTE_PATH)"
else
  fail "Buluta dosya yüklenemedi" "$(printf '%s' "$out" | tail -n 4)"; rm -f "$probe"; exit 1
fi
rm -f "$probe"

# 4) Aç
printf 'RESTORAN_CLOUD=%s:%s\nRCLONE_CONFIG=%s\n' "$REMOTE" "$REMOTE_PATH" "$CONF" > "$ENV_FILE"
chmod 644 "$ENV_FILE"; ok "Bulut yedeği açıldı"

# 5) Şimdi bir yedek alıp buluta gönder
echo "      Şimdi bir yedek alınıp buluta gönderiliyor (veri büyükse biraz sürebilir)…"
if systemctl start restoran-yedek && [[ "$(cut -d'|' -f1 "$STATUS_FILE" 2>/dev/null)" == ok ]]; then
  ok "İlk yedek buluta gönderildi"
else
  fail "İlk yedek buluta gönderilemedi" "$(journalctl -u restoran-yedek -n 6 --no-pager 2>/dev/null | tail -n 4)"; exit 1
fi

echo
echo "${GREEN}${BOLD}Bulut yedeği hazır.${RESET} Her gece 04:30'da yedek yerelde alınıp buluta da kopyalanır."
echo "Durum: uygulamada Ayarlar → Sistem   veya   sudo ./bulut-kur.sh --durum"
