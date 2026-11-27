#!/usr/bin/env bash
# Geliştirme bilgisayarında çalıştırılır. Restoran PC'ye kurulacak TEK bir paket üretir:
#   ./deploy/paketle.sh             → dist/restoran-<sürüm>-linux-x64.tar.gz  (Debian/Ubuntu, systemd)
#   ./deploy/paketle.sh win-x64     → dist/restoran-<sürüm>-win-x64.zip      (Windows 10/11, Windows servisi)
# Pakette sadece derlenmiş uygulama ve kurulum betikleri vardır; kaynak kod YOKTUR.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

RID="${1:-linux-x64}"                     # linux-x64 (varsayılan), linux-arm64 veya win-x64
case "$RID" in
  linux-x64|linux-arm64) WINDOWS=0 ;;
  win-x64) WINDOWS=1 ;;
  *) echo "Desteklenmeyen hedef: $RID (linux-x64, linux-arm64, win-x64)"; exit 2 ;;
esac
VERSION="$(cat VERSION)-$(date +%Y%m%d-%H%M)"
NAME="restoran-$VERSION-$RID"
OUT="$ROOT/dist/$NAME"

command -v dotnet >/dev/null || { echo "dotnet bulunamadı (.NET 10 SDK gerekli)"; exit 1; }
command -v npm >/dev/null || { echo "npm bulunamadı (Node.js gerekli)"; exit 1; }
[[ $WINDOWS -eq 0 ]] || command -v python3 >/dev/null || { echo "python3 bulunamadı (zip için gerekli)"; exit 1; }

echo "==> Testler"
dotnet test --nologo -v q

echo "==> Arayüz derleniyor"
(cd web && npm ci --no-audit --no-fund && npm run lint && npm run build)

echo "==> Uygulama yayınlanıyor ($RID, .NET gömülü)"
rm -rf "$ROOT/dist/$NAME"
dotnet publish src/Restoran.Api -c Release -r "$RID" --self-contained \
  -p:DebugType=none -p:DebugSymbols=false -o "$OUT/app" --nologo -v q

echo "==> Kurulum betikleri ekleniyor"
if [[ $WINDOWS -eq 1 ]]; then
  cp deploy/windows/*.ps1 "$OUT/"
  # Her .ps1 için çift tıklanabilir, yönetici izni isteyen bir .cmd (yedekle.ps1 ve ortak.ps1 hariç).
  for name in kur guncelle kaldir bulut-kur; do cp deploy/windows/calistir.cmd "$OUT/$name.cmd"; done
  # Windows araçları (cmd, Not Defteri) için CRLF satır sonu.
  sed -i 's/\r*$/\r/' "$OUT"/*.ps1 "$OUT"/*.cmd
else
  cp deploy/kur.sh deploy/guncelle.sh deploy/kaldir.sh deploy/yedekle.sh deploy/bulut-kur.sh "$OUT/"
  chmod +x "$OUT"/*.sh "$OUT/app/Restoran.Api"
fi
echo "$VERSION" > "$OUT/VERSION"
echo "$RID" > "$OUT/ARCH"
# Geliştirme ayarları ve örnek veri pakete girmesin.
rm -f "$OUT/app/appsettings.Development.json"

if [[ $WINDOWS -eq 1 ]]; then
  rm -f "$ROOT/dist/$NAME.zip"
  (cd "$ROOT/dist" && python3 -m zipfile -c "$NAME.zip" "$NAME")
  echo
  echo "Hazır: dist/$NAME.zip ($(du -h "$ROOT/dist/$NAME.zip" | cut -f1))"
  echo "Kasa bilgisayarında: zip'e sağ tık → Tümünü ayıkla, klasördeki kur.cmd dosyasına çift tıklayın."
else
  tar -C "$ROOT/dist" -czf "$ROOT/dist/$NAME.tar.gz" "$NAME"
  echo
  echo "Hazır: dist/$NAME.tar.gz ($(du -h "$ROOT/dist/$NAME.tar.gz" | cut -f1))"
  echo "Restoran PC'de:  tar xzf $NAME.tar.gz && cd $NAME && sudo ./kur.sh"
fi
