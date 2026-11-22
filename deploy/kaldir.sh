#!/usr/bin/env bash
# Restoran sistemini bilgisayardan temiz bir şekilde kaldırır (kur.sh'ın tersi).
#
#   ./kaldir.sh --deneme           Hiçbir şey yapmaz; neleri kaldıracağını gösterir. Önce bunu çalıştırın.
#   sudo ./kaldir.sh               Uygulamayı, servisleri ve ayarları kaldırır. VERİYİ KORUR:
#                                  veritabanı, ürün görselleri ve yedekler /var/lib/restoran'da kalır.
#   sudo ./kaldir.sh --veriyi-de-sil   Veritabanı, görseller ve yedekler dahil HER ŞEYİ siler (onay ister).
#
# Kaldırılmayanlar: kur.sh'ın apt ile kurduğu genel paketler (ICU, sqlite3, curl…). Başka programlar da
# kullanıyor olabilir; istenirse elle kaldırılır. Eski sürümde yapılan değişikliklerin hiçbiri bu betik dışında silinmez.

set -uo pipefail
export PATH="$PATH:/sbin:/usr/sbin:/usr/local/sbin"

APP_DIR=/opt/restoran
DATA_DIR=/var/lib/restoran
STATE_DIR=/var/lib/restoran-kur
MASK_FILE="$STATE_DIR/maskelenen"
SERVICE_USER=restoran

DRY=0; WIPE=0
for arg in "$@"; do
  case "$arg" in
    --deneme) DRY=1 ;;
    --veriyi-de-sil) WIPE=1 ;;
    -h|--help) sed -n '2,12p' "$0"; exit 0 ;;
    *) echo "Bilinmeyen seçenek: $arg (kullanım için --help)"; exit 2 ;;
  esac
done

if [[ $DRY -eq 0 && $EUID -ne 0 ]]; then
  exec sudo -E "$0" "$@"
fi

if [[ -t 1 ]]; then GREEN=$'\e[32m'; RED=$'\e[31m'; GRAY=$'\e[90m'; BOLD=$'\e[1m'; RESET=$'\e[0m'; else GREEN=''; RED=''; GRAY=''; BOLD=''; RESET=''; fi

FAILED=()

# adım <başlık> <var mı?: komut> <ne yapılacak (deneme için)> <yapan: fonksiyon>
step() {
  local title="$1" present="$2" describe="$3" action="$4" out
  if ! eval "$present"; then
    printf '%s[–]%s %s  %s(zaten yok)%s\n' "$GRAY" "$RESET" "$title" "$GRAY" "$RESET"; return 0
  fi
  if [[ $DRY -eq 1 ]]; then
    printf '%s[•]%s %s\n      ↳ %s\n' "$GRAY" "$RESET" "$title" "$describe"; return 0
  fi
  if out="$($action 2>&1)"; then
    printf '%s[✔]%s %s\n' "$GREEN" "$RESET" "$title"
  else
    printf '%s[✘]%s %s\n' "$RED" "$RESET" "$title"
    printf '%s\n' "$out" | tail -n 5 | sed 's/^/      ↳ /'
    FAILED+=("$title")
  fi
}

# ---------------------------------------------------------------- eylemler
do_servis() {
  systemctl disable --now restoran 2>/dev/null || systemctl stop restoran 2>/dev/null
  rm -f /etc/systemd/system/restoran.service
  systemctl daemon-reload
}
do_zamanlayici() {
  systemctl disable --now restoran-yedek.timer 2>/dev/null || true
  rm -f /etc/systemd/system/restoran-yedek.timer /etc/systemd/system/restoran-yedek.service
  systemctl daemon-reload
}
do_uygulama() { [[ "$APP_DIR" == /opt/restoran ]] && rm -rf -- "$APP_DIR"; }
do_kapak() {
  rm -f /etc/systemd/logind.conf.d/restoran.conf
  rmdir /etc/systemd/logind.conf.d 2>/dev/null || true
  # Sadece kur.sh'ın kendisinin engellediği uyku hedeflerini açar; önceden elle engellenmişlere dokunmaz.
  local t
  while read -r t; do [[ -n "$t" ]] && systemctl unmask "$t"; done < "$MASK_FILE" 2>/dev/null || true
  systemctl kill -s HUP systemd-logind 2>/dev/null || true
}
do_bulut() { rm -f "$DATA_DIR/rclone.conf" "$DATA_DIR/bulut.env" "$DATA_DIR/yedek/.bulut-durum"; }
do_veri() { [[ "$DATA_DIR" == /var/lib/restoran ]] && rm -rf -- "$DATA_DIR"; }
do_kullanici() { userdel "$SERVICE_USER"; getent group "$SERVICE_USER" >/dev/null && groupdel "$SERVICE_USER" 2>/dev/null; return 0; }
do_durum() { [[ "$STATE_DIR" == /var/lib/restoran-kur ]] && rm -rf -- "$STATE_DIR"; }

# ---------------------------------------------------------------- akış
echo "${BOLD}Restoran kaldırma${RESET}$([[ $DRY -eq 1 ]] && echo '  (DENEME: hiçbir şey silinmeyecek)')"
echo

if [[ $WIPE -eq 1 && $DRY -eq 0 ]]; then
  size="$(du -sh "$DATA_DIR" 2>/dev/null | cut -f1)"
  echo "${RED}${BOLD}DİKKAT:${RESET} $DATA_DIR (${size:-boş}) silinecek: veritabanı (tüm adisyonlar, cariler), ürün görselleri ve tüm yedekler."
  echo "Bu işlem GERİ ALINAMAZ."
  [[ -t 0 ]] || { echo "Onay için etkileşimli terminal gerekir; iptal edildi."; exit 1; }
  read -r -p "Devam etmek için büyük harflerle SIL yazın: " answer
  [[ "$answer" == SIL ]] || { echo "İptal edildi, hiçbir şey silinmedi."; exit 1; }
  echo
fi

step "Servis durduruldu ve kaldırıldı (restoran.service)" \
  '[[ -f /etc/systemd/system/restoran.service ]]' \
  "restoran servisi durdurulur, açılışta başlamaz, /etc/systemd/system/restoran.service silinir" do_servis
step "Gece yedeği zamanlayıcısı kaldırıldı" \
  '[[ -f /etc/systemd/system/restoran-yedek.timer || -f /etc/systemd/system/restoran-yedek.service ]]' \
  "restoran-yedek.timer ve .service dosyaları silinir" do_zamanlayici
step "Uygulama dosyaları silindi ($APP_DIR)" \
  '[[ -d "$APP_DIR" ]]' \
  "$APP_DIR klasörü silinir (uygulama ve eski sürümler; veri DEĞİL)" do_uygulama
step "Bulut erişim bilgisi silindi (rclone.conf)" \
  '[[ -f "$DATA_DIR/rclone.conf" || -f "$DATA_DIR/bulut.env" ]]' \
  "Bulut hesabı erişim anahtarı bu bilgisayardan silinir (bulutta duran yedeklere dokunulmaz)" do_bulut
step "Uyumama ayarları geri alındı" \
  '[[ -f /etc/systemd/logind.conf.d/restoran.conf || -s "$MASK_FILE" ]]' \
  "logind ayarı silinir, kur.sh'ın engellediği uyku hedefleri tekrar açılır" do_kapak

if [[ $WIPE -eq 1 ]]; then
  step "Veri silindi ($DATA_DIR)" \
    '[[ -d "$DATA_DIR" ]]' \
    "$DATA_DIR SİLİNİR: veritabanı, görseller, yedekler (geri alınamaz)" do_veri
  step "Servis kullanıcısı silindi ($SERVICE_USER)" \
    'id "$SERVICE_USER" &>/dev/null' \
    "'$SERVICE_USER' kullanıcısı ve grubu silinir" do_kullanici
else
  if [[ -d "$DATA_DIR" ]]; then
    printf '%s[–]%s Veri korundu: %s  %s(silmek için: sudo ./kaldir.sh --veriyi-de-sil)%s\n' "$GRAY" "$RESET" "$DATA_DIR" "$GRAY" "$RESET"
  fi
  printf '%s[–]%s Servis kullanıcısı korundu (veri dosyaları ona ait)\n' "$GRAY" "$RESET"
fi
step "Kurulum kayıtları silindi ($STATE_DIR)" \
  '[[ -d "$STATE_DIR" ]]' \
  "$STATE_DIR (kurulum durumu ve günlüğü) silinir" do_durum

echo
if [[ $DRY -eq 1 ]]; then
  echo "Bu bir denemeydi; hiçbir şey değişmedi. Gerçekten kaldırmak için: sudo ./kaldir.sh"
elif ((${#FAILED[@]})); then
  echo "${RED}${BOLD}Tamamlanamayan adımlar var:${RESET} ${FAILED[*]}"
  echo "Betiği tekrar çalıştırabilirsiniz; tamamlanan adımlar 'zaten yok' olarak geçilir."
  exit 1
else
  echo "${GREEN}${BOLD}Kaldırma tamam.${RESET}"
  [[ $WIPE -eq 0 && -d "$DATA_DIR" ]] && echo "Veri $DATA_DIR içinde duruyor; yeniden kurulumda kullanılır."
  echo "apt ile kurulan genel paketler (libicu, sqlite3, curl…) bırakıldı."
fi
