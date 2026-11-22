#!/usr/bin/env bash
# Geliştirme bilgisayarında çalıştırılır. Restoran PC'ye kurulacak TEK bir paket üretir:
#   dist/restoran-<sürüm>-linux-x64.tar.gz
# Pakette sadece derlenmiş uygulama ve kurulum betikleri vardır; kaynak kod YOKTUR.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

RID="${1:-linux-x64}"                     # linux-x64 (varsayılan) veya linux-arm64
VERSION="$(cat VERSION)-$(date +%Y%m%d-%H%M)"
NAME="restoran-$VERSION-$RID"
OUT="$ROOT/dist/$NAME"

command -v dotnet >/dev/null || { echo "dotnet bulunamadı (.NET 10 SDK gerekli)"; exit 1; }
command -v npm >/dev/null || { echo "npm bulunamadı (Node.js gerekli)"; exit 1; }

echo "==> Testler"
dotnet test --nologo -v q

echo "==> Arayüz derleniyor"
(cd web && npm ci --no-audit --no-fund && npm run lint && npm run build)

echo "==> Uygulama yayınlanıyor ($RID, .NET gömülü)"
rm -rf "$ROOT/dist/$NAME"
dotnet publish src/Restoran.Api -c Release -r "$RID" --self-contained \
  -p:DebugType=none -p:DebugSymbols=false -o "$OUT/app" --nologo -v q

echo "==> Kurulum betikleri ekleniyor"
cp deploy/kur.sh deploy/guncelle.sh deploy/kaldir.sh deploy/yedekle.sh deploy/bulut-kur.sh "$OUT/"
chmod +x "$OUT"/*.sh "$OUT/app/Restoran.Api"
echo "$VERSION" > "$OUT/VERSION"
echo "$RID" > "$OUT/ARCH"
# Geliştirme ayarları ve örnek veri pakete girmesin.
rm -f "$OUT/app/appsettings.Development.json"

tar -C "$ROOT/dist" -czf "$ROOT/dist/$NAME.tar.gz" "$NAME"
echo
echo "Hazır: dist/$NAME.tar.gz ($(du -h "$ROOT/dist/$NAME.tar.gz" | cut -f1))"
echo "Restoran PC'de:  tar xzf $NAME.tar.gz && cd $NAME && sudo ./kur.sh"
