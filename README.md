# Restoran

Tek restoran için adisyon ve sipariş yönetimi. ASP.NET Core 10 + SQLite, arayüz React + Vite + Tailwind + shadcn/ui.
Plan ve yol haritası: [docs/PLAN.md](docs/PLAN.md)

## Geliştirme

İki terminal açılır:

```bash
# 1. terminal — backend (http://localhost:5255)
dotnet run --project src/Restoran.Api
```

```bash
# 2. terminal — arayüz (http://localhost:5173, ilk seferde: npm install)
cd web && npm run dev
```

Tarayıcıda **http://localhost:5173** açılır. Arayüz `/api` isteklerini backend'e yönlendirir;
kod değişince sayfa kendiliğinden yenilenir. Aynı Wi‑Fi'daki tabletten `http://<bilgisayar-ip>:5173`.

- API dokümanı ve deneme ekranı: http://localhost:5255/scalar/v1
- Geliştirme ortamında boş veritabanına örnek menü, 8 masa ve üç kullanıcı eklenir:
  **Yönetici** PIN 1234 · **Kasa** PIN 2222 · **Garson Ali** PIN 1111.
  Üretimde hiç kullanıcı yoksa ilk açılışta yönetici hesabı oluşturma ekranı gelir.
- Ürün görselleri: `src/Restoran.Api/data/images/` (yedek alırken `data` klasörünün tamamı kopyalanır).
- Veritabanı: `src/Restoran.Api/data/restoran.db` (git'e girmez).
- Testler: `dotnet test` · Arayüz kontrolü: `cd web && npm run lint && npx tsc -b`

## Roller

| | Garson | Kasa | Yönetici |
|---|---|---|---|
| Masa / sipariş, ürün ekle-çıkar, not | ✓ | ✓ | ✓ |
| Ödeme al: nakit, kart, IBAN | ✓ | ✓ | ✓ |
| İndirim, ikram, sipariş iptali, borca yazma | | ✓ | ✓ |
| Finans (müşteri / tedarikçi cari), gün sonu | | ✓ | ✓ |
| Menü, masalar, kullanıcılar, yazıcı ayarı | | | ✓ |

Yetkiler backend'de de kontrol edilir (`Common/Auth.cs`), arayüzde sadece gizlenmez.

## Restoranda çalıştırma (tek program)

Arayüz build edilip API'nin `wwwroot` klasörüne konur; böylece sadece API çalışır:

```bash
cd web && npm run build && cd ..
dotnet run --project src/Restoran.Api -c Release --no-launch-profile --urls http://0.0.0.0:5000
```

Tabletler `http://<pc-ip>:5000` adresine bağlanır.

Model değişince migration:

```bash
dotnet ef migrations add <Ad> -p src/Restoran.Api -o Data/Migrations
```

Uygulama açılırken migration'ları kendisi uygular.

## Yapı

```
src/Restoran.Api/
  Domain/      Varlıklar ve iş kuralları (Order: kalem ekleme, iptal, ödeme)
  Data/        DbContext, migration'lar, örnek veri
  Features/    Endpoint'ler: Menu, Tables, Orders, Reports
  Common/      Ortak altyapı (hata yönetimi)
web/src/
  api/         Fetch istemcisi, tipler, React Query kancaları
  pages/       Masalar, Adisyon, Menü ve Masalar, Gün Sonu
  components/  ui/ = shadcn/ui bileşenleri (npx shadcn add ile eklenir, elle düzenlenmez),
               ResponsiveDialog (PC'de pencere, telefonda alttan panel), ConfirmButton
tests/Restoran.Api.Tests/
  OrderTests.cs       İş kuralı birim testleri
  OrderFlowTests.cs   Gerçek API üzerinden uçtan uca akış
```

## Temel akış

```
POST /api/orders                    { "channel": "DineIn", "tableId": 3 }
POST /api/orders/{id}/items         { "productId": 5, "quantity": 2, "note": "acılı" }
POST /api/orders/{id}/payments      { "amount": 500, "method": "Cash" }
GET  /api/tables                    masa planı + açık adisyonlar
GET  /api/reports/daily?date=2026-11-10
```
