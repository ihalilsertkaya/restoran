# Restoran Yazılımı — Plan

Tek restoranda kullanılacak. Satış / çoklu şube hedefi yok; bu yüzden
**sade tutuyoruz**: tek API projesi, tek SQLite dosyası, gereksiz katman yok.

## Teknik kararlar

| Konu | Karar | Neden |
|---|---|---|
| Backend | ASP.NET Core 10 (LTS) Minimal API | Kasım 2028'e kadar destekli, az kod |
| Veritabanı | SQLite (WAL modu) + EF Core | Kurulum yok, yedek = dosya kopyalamak. Birkaç tablet için fazlasıyla yeterli |
| Yapı | Özellik klasörleri (`Features/Menu`, `Features/Orders`…) | Bir özelliğin tüm kodu tek yerde |
| İş kuralları | `Domain/Order.cs` içinde | Endpoint'ler ince kalır, kurallar test edilebilir |
| Para | `decimal`, sipariş anında fiyat kopyalanır | Menü fiyatı değişince eski adisyon bozulmaz |
| Zaman | UTC saklanır, raporda İstanbul saatine çevrilir | |
| Hatalar | İş kuralı → 400 + ProblemDetails (Türkçe mesaj) | Arayüz mesajı direkt gösterebilir |
| Arayüz | React + Vite + TanStack Query, düz CSS | Tablette akıcı; build çıktısını API servis eder, tek program çalışır |
| Tabletler arası güncelleme | 3 sn'de bir yenileme (sekme arka plandayken durur) | Basit ve sağlam; tek restoran için SignalR'a gerek yok |

PostgreSQL'e geçmek gerekirse (pek olası değil): EF Core sayesinde paket + bağlantı cümlesi değişir, migration yeniden üretilir.

## Aşamalar

### F1 — Çekirdek (✅ başladı)
- [x] Menü: kategori, ürün, fiyat, **tükendi** anahtarı
- [x] Masalar: bölge (Salon/Bahçe), masa planında açık adisyon ve tutarı
- [x] Adisyon: masa / paket siparişi, ürün ekleme (not ile: "acılı", "soğansız"), kalem iptali, masa taşıma
- [x] Ödeme: nakit / kart, parçalı ödeme, tam ödenince masa boşalır
- [x] Gün sonu raporu: nakit/kart toplamı, en çok satanlar
- [x] Arayüz: masa planı, adisyon, menü/masa yönetimi, gün sonu (telefon, tablet, PC uyumlu)
- [x] İndirim (yüzde / tutar) ve ikram, adet artır/azalt, para üstü, hesabı kişiye bölme (tutar olarak)
- [x] Ödeme yöntemleri: nakit, kredi kartı, IBAN, borca yaz (veresiye)
- [x] Finans: müşteri ve tedarikçi cari hesapları (borç, tahsilat, alım, ödeme, bakiye)
- [x] Kullanıcılar, PIN ile giriş, rol yetkileri (garson / kasa / yönetici)
- [x] Yazıcı ayarı (IP / port) ve test fişi
- [x] Ürün görselleri, kolay ürün ekleme / düzenleme
- [x] Mutfak fişi: "Mutfağa gönder" ile sadece gönderilmemiş ürünler; sonradan çıkarılanlar için İPTAL fişi
- [x] Hesap fişi yazdırma (restoran adı, alt not, 80 / 58 mm), ayrı mutfak yazıcısı desteği

### F2 — Günlük kullanım
- [x] Ürün seçenekleri (porsiyon, ekstra; zorunlu/çoklu grup, fiyat farkı) ve yöneticinin düzenlediği sık kullanılan notlar
- [x] Ürün bazlı hesap bölme (seçilen ürünleri ayrı ödeme; tutar kalan tutardan oranla hesaplanır, indirimle tutarlı)
- [x] Tabletler arası güncelleme: 3 sn'lik yenileme yeterli bulundu (SignalR yapılmayacak)
- [x] Otomatik yedek (günlük kopya + rclone ile bulut, durum Sistem sayfasında)

### F3 — Trendyol Yemek entegrasyonu
- [x] API bilgileri (satıcı no, API key/secret) Ayarlar → Trendyol'da; bağlantı denemesi ve restoran seçimi
- [x] Arka plan servisi siparişleri sorgular (webhook yok, dışarıdan erişim gerekmez) → `Channel = Trendyol` adisyon, mutfağa fiş
- [x] Sipariş durumları: kabul, hazır, yola çıktı, teslim (kendi kurye), reddet/iptal; platformdaki iptaller; otomatik kabul
- [x] Restoran: açık/kapalı, teslimat süresi, çalışma saatleri
- [x] Trendyol ürünleri ile menü ürünlerinin eşleştirilmesi; tükendi ve fiyat senkronu
- [x] İade (listele, kabul, nedenle reddet) ve yorum (listele, cevapla)
- [x] Rapor ayrımı: online (Trendyol) ödemeler ayrı satır
- [ ] Gerçek Trendyol hesabıyla (test ortamı sonra canlı) deneme; alan adları dokümana göre yazıldı, sahte sunucuyla doğrulandı
- [ ] Rapor ayrımı: salon / paket / Trendyol satış adetleri (kanal bazlı özet)

### Sonra (ihtiyaç olursa)
- Stok / reçete, cari (veresiye) hesap, QR menü, mutfak ekranı

## Kurulum hedefi
Restorandaki bir PC (Windows ya da Linux) API'yi çalıştırır, tabletler aynı Wi‑Fi'dan
`http://<pc-ip>:5000` adresine bağlanır. PC'ye modemden sabit IP verilir.

## Kurulum ve raporlama

- [x] Ayarlar → E-posta (SMTP, alıcılar, test maili) ve günlük / haftalık / aylık ciro raporu (zamanlayıcı, kaçırılan raporu sonradan gönderir)
- [x] Ayarlar → Sistem: veritabanı, klasör, disk, saat dilimi, yazıcılar, e-posta ve yedek için ✔ / ! / ✘ ön kontrol
- [x] `deploy/paketle.sh` (self-contained paket), `kur.sh` (adım adım ✔/✘, tek adım tekrarı), `guncelle.sh` (yedek + geri dönüş), `yedekle.sh` (gece yedeği)
- [ ] Restoran PC'sinde gerçek kurulum denemesi (`sudo ./kur.sh`)
- [ ] Lisans anahtarı + makineye bağlama (isteğe bağlı)
