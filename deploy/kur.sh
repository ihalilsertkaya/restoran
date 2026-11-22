#!/usr/bin/env bash
# Restoran sistemini Debian/Ubuntu bilgisayara kurar (ilk kurulum). Kaldırmak için: ./kaldir.sh
#
#   sudo ./kur.sh                  Tüm adımları sırayla yapar. Zaten hazır olanları atlar, bozmaz.
#   sudo ./kur.sh --sadece paketler  Yalnızca o adımı yeniden kurar (diğerlerine dokunmaz).
#   sudo ./kur.sh --kapak-atla     Kapak kapanınca uyumama ayarını yapma (masaüstü / dizüstü dışı kullanım).
#   ./kur.sh --liste               Adımları ve son durumlarını gösterir.
#
# Her adım ✔ (tamam) veya ✘ (hata + sebebi) olarak gösterilir. Hata alan adım,
# sebebi giderildikten sonra tek başına tekrar denenebilir; tamamlananlar yeniden kurulmaz.

set -uo pipefail
export PATH="$PATH:/sbin:/usr/sbin:/usr/local/sbin"

PKG_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
APP_DIR=/opt/restoran
DATA_DIR=/var/lib/restoran
STATE_DIR=/var/lib/restoran-kur
STATE_FILE="$STATE_DIR/durum"
LOG_FILE="$STATE_DIR/kur.log"
PORT=5000
SERVICE_USER=restoran

STEPS=(sistem paketler kullanici klasorler dosyalar servis kapak yedek baslat saglik)

declare -A TITLE=(
  [sistem]="Sistem uyumu (Debian/Ubuntu, systemd, işlemci)"
  [paketler]="Gerekli sistem paketleri (ICU, saat dilimi, sertifika, sqlite3)"
  [kullanici]="Servis kullanıcısı ($SERVICE_USER)"
  [klasorler]="Klasörler ve izinler"
  [dosyalar]="Uygulama dosyaları ($APP_DIR)"
  [servis]="Otomatik başlayan servis (systemd)"
  [kapak]="Kapak kapanınca / boşta uyumama"
  [yedek]="Gece yedeği (her gün 04:30)"
  [baslat]="Servis çalışıyor"
  [saglik]="Uygulama yanıt veriyor (http://127.0.0.1:$PORT)"
)
# Bir adımın çalışması için önce hazır olması gereken adımlar.
declare -A NEEDS=(
  [paketler]="sistem" [kullanici]="sistem" [klasorler]="kullanici" [dosyalar]="klasorler"
  [servis]="dosyalar" [kapak]="sistem" [yedek]="dosyalar paketler"
  [baslat]="servis paketler" [saglik]="baslat"
)

if [[ -t 1 ]]; then
  GREEN=$'\e[32m'; RED=$'\e[31m'; GRAY=$'\e[90m'; BOLD=$'\e[1m'; RESET=$'\e[0m'; TTY=1
else
  GREEN=''; RED=''; GRAY=''; BOLD=''; RESET=''; TTY=0
fi

ONLY=""; LIST=0; SKIP_LID=0
while [[ $# -gt 0 ]]; do
  case "$1" in
    --sadece) ONLY="${2:-}"; shift 2 ;;
    --liste) LIST=1; shift ;;
    --kapak-atla) SKIP_LID=1; shift ;;
    -h|--help) sed -n '2,12p' "$0"; exit 0 ;;
    *) echo "Bilinmeyen seçenek: $1 (kullanım için --help)"; exit 2 ;;
  esac
done

# ---------------------------------------------------------------- durum dosyası
save_state() { # id durum [sebep]
  mkdir -p "$STATE_DIR"
  touch "$STATE_FILE"
  grep -v "^$1|" "$STATE_FILE" > "$STATE_FILE.tmp" || true
  printf '%s|%s|%s|%s\n' "$1" "$2" "$(date '+%Y-%m-%d %H:%M')" "${3:-}" >> "$STATE_FILE.tmp"
  mv "$STATE_FILE.tmp" "$STATE_FILE"
}

if [[ $LIST -eq 1 ]]; then
  for id in "${STEPS[@]}"; do
    line="$(grep "^$id|" "$STATE_FILE" 2>/dev/null || true)"
    IFS='|' read -r _ state when reason <<< "$line"
    case "${state:-}" in
      ok) mark="${GREEN}[✔]${RESET}" ;;
      hata) mark="${RED}[✘]${RESET}" ;;
      *) mark="${GRAY}[ ]${RESET}" ;;
    esac
    printf '%s %-12s %s %s\n' "$mark" "$id" "${TITLE[$id]}" "${GRAY}${when:-henüz çalışmadı}${RESET}"
    [[ -n "${reason:-}" ]] && printf '      ↳ %s\n' "$reason"
  done
  exit 0
fi

if [[ $EUID -ne 0 ]]; then
  exec sudo -E "$0" "$@"
fi
mkdir -p "$STATE_DIR"

VERSION="$(cat "$PKG_DIR/VERSION" 2>/dev/null || echo bilinmiyor)"

# ---------------------------------------------------------------- systemd birimleri
unit_service() {
  cat <<UNIT
[Unit]
Description=Restoran adisyon sistemi
After=network-online.target
Wants=network-online.target

[Service]
Type=simple
User=$SERVICE_USER
Group=$SERVICE_USER
WorkingDirectory=$DATA_DIR
ExecStart=$APP_DIR/current/Restoran.Api
Environment=ASPNETCORE_ENVIRONMENT=Production
Environment=ASPNETCORE_URLS=http://0.0.0.0:$PORT
Environment=ASPNETCORE_CONTENTROOT=$APP_DIR/current
Environment=DOTNET_CLI_TELEMETRY_OPTOUT=1
Environment=Backup__Dir=$DATA_DIR/yedek
Restart=always
RestartSec=3
NoNewPrivileges=true
ProtectSystem=strict
ReadWritePaths=$DATA_DIR
ProtectHome=true
PrivateTmp=true

[Install]
WantedBy=multi-user.target
UNIT
}

unit_backup_service() {
  cat <<UNIT
[Unit]
Description=Restoran gece yedeği

[Service]
Type=oneshot
User=$SERVICE_USER
Group=$SERVICE_USER
Environment=RESTORAN_DATA=$DATA_DIR/data
Environment=RESTORAN_BACKUP=$DATA_DIR/yedek
# Bulut yedeği açıldıysa (bulut-kur.sh) RESTORAN_CLOUD ve RCLONE_CONFIG buradan gelir.
EnvironmentFile=-$DATA_DIR/bulut.env
ExecStart=$APP_DIR/yedekle.sh
UNIT
}

unit_backup_timer() {
  cat <<UNIT
[Unit]
Description=Restoran gece yedeği zamanlayıcısı

[Timer]
OnCalendar=*-*-* 04:30:00
Persistent=true

[Install]
WantedBy=timers.target
UNIT
}

logind_conf() {
  cat <<CONF
# Restoran sunucusu: kapak kapansa da bilgisayar uyumasın, servis çalışmaya devam etsin.
[Login]
HandleLidSwitch=ignore
HandleLidSwitchExternalPower=ignore
HandleLidSwitchDocked=ignore
IdleAction=ignore
CONF
}

# ---------------------------------------------------------------- adımlar
# check_<id>: hazırsa 0 döner, değilse sebebi yazıp 1 döner.
# do_<id>   : adımı yapar (yoksa adım otomatik düzeltilemez, sadece kontrol edilir).

check_sistem() {
  [[ -r /etc/os-release ]] || { echo "/etc/os-release okunamıyor"; return 1; }
  # shellcheck disable=SC1091
  . /etc/os-release
  case "${ID:-}" in
    debian|ubuntu|raspbian) ;;
    *) echo "Desteklenen sistem Debian/Ubuntu; bu bilgisayar: ${PRETTY_NAME:-bilinmiyor}"; return 1 ;;
  esac
  [[ -d /run/systemd/system ]] || { echo "systemd çalışmıyor"; return 1; }
  local want have
  want="$(cat "$PKG_DIR/ARCH" 2>/dev/null || echo linux-x64)"
  case "$(uname -m)" in x86_64) have=linux-x64 ;; aarch64) have=linux-arm64 ;; *) have="$(uname -m)" ;; esac
  [[ "$want" == "$have" ]] || { echo "Bu paket $want için hazırlanmış, bu bilgisayar $have"; return 1; }
  [[ -x "$PKG_DIR/app/Restoran.Api" ]] || { echo "Paket eksik: app/Restoran.Api bulunamadı (arşivi tamamen açtınız mı?)"; return 1; }
}

check_paketler() {
  local missing=() libs
  # grep -q ile boru kullanılmaz: pipefail altında SIGPIPE yüzünden yanlış "eksik" sonucu çıkabilir.
  libs="$(ldconfig -p 2>/dev/null)"
  grep -q 'libicuuc\.so' <<< "$libs" || missing+=("ICU (libicu)")
  grep -q 'libssl\.so\.3' <<< "$libs" || missing+=("OpenSSL (libssl3)")
  [[ -e /usr/share/zoneinfo/Europe/Istanbul ]] || missing+=("tzdata")
  command -v sqlite3 >/dev/null || missing+=("sqlite3")
  command -v curl >/dev/null || missing+=("curl")
  [[ -e /etc/ssl/certs/ca-certificates.crt ]] || missing+=("ca-certificates")
  if ((${#missing[@]})); then echo "Eksik: ${missing[*]}"; return 1; fi
}
do_paketler() {
  export DEBIAN_FRONTEND=noninteractive
  apt-get update -qq || { echo "apt-get update başarısız. İnternet bağlantısını kontrol edin."; return 1; }
  local icu
  icu="$(apt-cache search --names-only '^libicu[0-9]+$' | awk '{print $1}' | sort -V | tail -n1)"
  # shellcheck disable=SC2086
  apt-get install -y ca-certificates tzdata openssl curl sqlite3 $icu || { echo "Paket kurulumu başarısız."; return 1; }
}

check_kullanici() { id "$SERVICE_USER" &>/dev/null || { echo "'$SERVICE_USER' kullanıcısı yok"; return 1; }; }
do_kullanici() {
  useradd --system --user-group --no-create-home --home-dir "$DATA_DIR" --shell /usr/sbin/nologin "$SERVICE_USER"
}

check_klasorler() {
  [[ -d "$DATA_DIR/data" && -d "$DATA_DIR/yedek" && -d "$APP_DIR" ]] || { echo "Klasörler eksik"; return 1; }
  [[ "$(stat -c %U:%a "$DATA_DIR")" == "$SERVICE_USER:700" ]] || { echo "$DATA_DIR izni $SERVICE_USER:700 olmalı"; return 1; }
}
do_klasorler() {
  mkdir -p "$DATA_DIR/data" "$DATA_DIR/yedek" "$APP_DIR/releases"
  chown -R "$SERVICE_USER:$SERVICE_USER" "$DATA_DIR"
  chmod 700 "$DATA_DIR" "$DATA_DIR/data" "$DATA_DIR/yedek"
}

check_dosyalar() {
  [[ -x "$APP_DIR/current/Restoran.Api" ]] || { echo "Uygulama kurulu değil"; return 1; }
  [[ "$(cat "$APP_DIR/current/VERSION" 2>/dev/null)" == "$VERSION" ]] || { echo "Kurulu sürüm paketten farklı (güncelleme için ./guncelle.sh kullanın)"; return 1; }
}
do_dosyalar() {
  local release="$APP_DIR/releases/$VERSION"
  mkdir -p "$APP_DIR/releases"
  rm -rf "$release.tmp"
  cp -a "$PKG_DIR/app" "$release.tmp" || return 1
  cp "$PKG_DIR/VERSION" "$release.tmp/VERSION"
  chmod +x "$release.tmp/Restoran.Api"
  rm -rf "$release"
  mv "$release.tmp" "$release"
  ln -sfn "$release" "$APP_DIR/current"
  chown -R root:root "$APP_DIR"
  systemctl is-active --quiet restoran && systemctl restart restoran
  return 0
}

check_servis() {
  cmp -s <(unit_service) /etc/systemd/system/restoran.service || { echo "Servis dosyası yok veya eski"; return 1; }
  systemctl is-enabled --quiet restoran || { echo "Servis açılışta başlayacak şekilde ayarlı değil"; return 1; }
}
do_servis() {
  unit_service > /etc/systemd/system/restoran.service
  systemctl daemon-reload
  systemctl enable restoran
}

check_kapak() {
  [[ $SKIP_LID -eq 1 ]] && return 0
  [[ -f /etc/systemd/logind.conf.d/restoran.conf ]] || { echo "logind ayarı yok"; return 1; }
  local t
  for t in sleep suspend hibernate hybrid-sleep; do
    [[ "$(systemctl is-enabled "$t.target" 2>/dev/null)" == masked ]] || { echo "$t.target engellenmemiş"; return 1; }
  done
}
do_kapak() {
  mkdir -p /etc/systemd/logind.conf.d
  logind_conf > /etc/systemd/logind.conf.d/restoran.conf
  # Masaüstü ortamları uykuyu kendileri başlatabilir; uyku hedeflerini engelleyerek garantiye alınır.
  # Önceden elle engellenmiş olanlar kaydedilmez: kaldir.sh yalnızca bizim engellediklerimizi geri açar.
  local t
  if [[ ! -f "$STATE_DIR/maskelenen" ]]; then
    : > "$STATE_DIR/maskelenen"
    for t in sleep suspend hibernate hybrid-sleep; do
      [[ "$(systemctl is-enabled "$t.target" 2>/dev/null)" == masked ]] || echo "$t.target" >> "$STATE_DIR/maskelenen"
    done
  fi
  systemctl mask sleep.target suspend.target hibernate.target hybrid-sleep.target
  # logind'i yeniden başlatmak oturumu düşürebilir; ayar HUP ile yeniden okutulur.
  systemctl kill -s HUP systemd-logind || true
}

check_yedek() {
  [[ -x "$APP_DIR/yedekle.sh" ]] || { echo "yedekle.sh kurulu değil"; return 1; }
  cmp -s "$PKG_DIR/yedekle.sh" "$APP_DIR/yedekle.sh" || { echo "yedekle.sh paketten farklı (eski sürüm)"; return 1; }
  cmp -s <(unit_backup_service) /etc/systemd/system/restoran-yedek.service || { echo "Yedek servisi eksik"; return 1; }
  cmp -s <(unit_backup_timer) /etc/systemd/system/restoran-yedek.timer || { echo "Yedek zamanlayıcısı eksik"; return 1; }
  systemctl is-enabled --quiet restoran-yedek.timer || { echo "Yedek zamanlayıcısı açık değil"; return 1; }
}
do_yedek() {
  install -m 755 -o root -g root "$PKG_DIR/yedekle.sh" "$APP_DIR/yedekle.sh"
  [[ -f "$PKG_DIR/bulut-kur.sh" ]] && install -m 755 -o root -g root "$PKG_DIR/bulut-kur.sh" "$APP_DIR/bulut-kur.sh"
  unit_backup_service > /etc/systemd/system/restoran-yedek.service
  unit_backup_timer > /etc/systemd/system/restoran-yedek.timer
  systemctl daemon-reload
  systemctl enable --now restoran-yedek.timer
}

check_baslat() { systemctl is-active --quiet restoran || { echo "Servis çalışmıyor"; return 1; }; }
do_baslat() {
  systemctl start restoran || { journalctl -u restoran -n 15 --no-pager; return 1; }
}

check_saglik() {
  curl -fsS --max-time 3 -o /dev/null "http://127.0.0.1:$PORT/" || { echo "http://127.0.0.1:$PORT yanıt vermiyor"; return 1; }
}
do_saglik() {
  # Uygulama açılırken veritabanı güncellemelerini uygular; birkaç saniye sürebilir.
  local i
  for i in $(seq 1 30); do
    check_saglik >/dev/null 2>&1 && return 0
    sleep 1
  done
  journalctl -u restoran -n 15 --no-pager
  return 1
}

# ---------------------------------------------------------------- çalıştırıcı
declare -A RESULT=()

mark_line() { # simge renk başlık
  printf '%s[%s]%s %s\n' "$2" "$1" "$RESET" "$3"
}

run_step() { # id [force]
  local id="$1" force="${2:-0}" title="${TITLE[$1]}" reason out dep
  [[ $TTY -eq 1 ]] && printf '%s[…]%s %s' "$GRAY" "$RESET" "$title"
  clear_line() { [[ $TTY -eq 1 ]] && printf '\r\e[K'; return 0; }

  if [[ $force -eq 0 && "$(type -t "check_$id")" == function ]]; then
    if reason="$(check_"$id" 2>&1)"; then
      clear_line; mark_line "✔" "$GREEN" "$title"; save_state "$id" ok; RESULT[$id]=ok; return 0
    fi
  fi

  for dep in ${NEEDS[$id]:-}; do
    if ! check_"$dep" >/dev/null 2>&1; then
      clear_line; mark_line "–" "$GRAY" "$title  ${GRAY}(önce düzelmeli: ${TITLE[$dep]})${RESET}"
      save_state "$id" hata "önce '$dep' adımı düzelmeli"; RESULT[$id]=skip; return 1
    fi
  done

  out=""
  if [[ "$(type -t "do_$id")" == function ]]; then
    out="$(do_"$id" 2>&1)"; local rc=$?
    { echo "=== $(date '+%F %T') $id (rc=$rc)"; echo "$out"; } >> "$LOG_FILE"
  fi
  if reason="$(check_"$id" 2>&1)"; then
    clear_line; mark_line "✔" "$GREEN" "$title"; save_state "$id" ok; RESULT[$id]=ok; return 0
  fi

  clear_line; mark_line "✘" "$RED" "$title"
  local detail="$reason"
  [[ -n "$out" ]] && detail="$reason"$'\n'"$(printf '%s\n' "$out" | tail -n 6)"
  printf '%s\n' "$detail" | sed "s/^/      ↳ /"
  save_state "$id" hata "$(printf '%s' "$reason" | head -n1)"
  RESULT[$id]=fail
  return 1
}

echo "${BOLD}Restoran kurulumu${RESET}  (sürüm $VERSION)"
echo

if [[ -n "$ONLY" ]]; then
  [[ -n "${TITLE[$ONLY]:-}" ]] || { echo "Bilinmeyen adım: $ONLY. Adımlar: ${STEPS[*]}"; exit 2; }
  run_step "$ONLY" 1 || true
else
  for id in "${STEPS[@]}"; do
    [[ "$id" == kapak && $SKIP_LID -eq 1 ]] && { mark_line "–" "$GRAY" "${TITLE[$id]}  ${GRAY}(atlandı: --kapak-atla)${RESET}"; continue; }
    run_step "$id" || true
  done
fi

failed=()
for id in "${STEPS[@]}"; do [[ "${RESULT[$id]:-}" == fail || "${RESULT[$id]:-}" == skip ]] && failed+=("$id"); done

echo
if ((${#failed[@]} == 0)) && [[ -n "$ONLY" ]]; then
  echo "${GREEN}${BOLD}'$ONLY' adımı tamam.${RESET}  Tüm adımların durumu için: sudo ./kur.sh"
elif ((${#failed[@]} == 0)); then
  echo "${GREEN}${BOLD}Kurulum tamam.${RESET}"
  for ip in $(hostname -I 2>/dev/null); do echo "  Tabletlerden / telefondan:  http://$ip:$PORT"; done
  echo "  İlk açılışta tarayıcıda yönetici hesabı oluşturma ekranı gelir."
  echo "  Sonra: Ayarlar → Yazıcı, E-posta, Sistem. Yedeği buluta da almak için: sudo ./bulut-kur.sh"
else
  echo "${RED}${BOLD}Tamamlanamayan adımlar: ${failed[*]}${RESET}"
  echo "Sebebi giderip yalnızca o adımı tekrar deneyin (diğerleri bozulmaz):"
  for id in "${failed[@]}"; do echo "  sudo ./kur.sh --sadece $id"; done
  echo "Ayrıntılı kayıt: $LOG_FILE"
  exit 1
fi
