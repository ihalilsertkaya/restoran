<h1 align="center">Restoran</h1>

<p align="center">
  <b>Küçük restoranlar için internetsiz çalışan, kendi bilgisayarınızda duran adisyon ve sipariş sistemi.</b><br>
  Garson tabletten siparişi girer, fiş mutfağa ve kasaya kendiliğinden basılır, gün sonu raporu e-postanıza gelir.
</p>

<p align="center">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512BD4">
  <img alt="React 19" src="https://img.shields.io/badge/React-19-61DAFB">
  <img alt="SQLite" src="https://img.shields.io/badge/SQLite-WAL-003B57">
  <img alt="Debian" src="https://img.shields.io/badge/Debian-A81D33?logo=debian&logoColor=white">
  <img alt="Windows" src="https://img.shields.io/badge/Windows-0078D4?logo=windows&logoColor=white">
  <img alt="Lisans: MIT" src="https://img.shields.io/badge/lisans-MIT-green">
</p>

![Masa planı: dolu masalar tutarı ve açık kalma süresiyle](docs/ekranlar/masalar.png)

- **Aylık kira yok.** Bir kez kurulur, restoranın kendi bilgisayarında çalışır.
- **İnternet kesilince restoran durmaz.** Tabletler aynı Wi‑Fi üzerinden bağlanır; internet yalnızca e-posta raporu ve bulut yedeği içindir.
- **Veri sizde kalır.** Tek bir SQLite dosyası, her gece otomatik yedek, isterseniz buluta da kopya.
- **Debian/Ubuntu mini PC'ye ya da mevcut Windows kasa bilgisayarına** kurulur; telefon, tablet ve bilgisayarlar tarayıcıdan kullanır, uygulama yüklemek gerekmez.

> *English:* a self-hosted, offline-first point-of-sale for a single restaurant (table orders, kitchen & receipt printing on
> ESC/POS network printers, split payments, tabs, daily/weekly/monthly sales reports by e-mail). Runs on Debian/Ubuntu or as a
> Windows service. ASP.NET Core 10 + SQLite + React. The UI and docs are in Turkish.

## İçindekiler

- [Ekranlar](#ekranlar) · [Özellikler](#özellikler) · [Nasıl çalışır](#nasıl-çalışır) · [Hızlı deneme](#hızlı-deneme-geliştirme)
- Kurulum: [Debian](#restoran-bilgisayarına-kurulum-debian) · [Windows](#windowsa-kurulum) · [Yazıcı](#fiş-yazıcısı) · [E-posta raporları](#e-posta-raporları) · [Trendyol Yemek](#trendyol-yemek-uber-eats-trendyol-go)
- [Yedekleme](#yedekleme-ve-geri-yükleme) · [Kaldırma](#kaldırma) · [Güvenlik](#güvenlik-notları) · [Geliştirme](#geliştirme) · [Yol haritası](#yol-haritası)

## Ekranlar

**Adisyon.** Kategoriye dokunup ürünü ekleyin; sağda adisyon, notlar ("Acılı"), ikram ve iptal. Tükenen ürün seçilemez.

![Adisyon ekranı: ürünler solda, adisyon sağda](docs/ekranlar/adisyon.png)

<table>
  <tr>
    <td width="50%"><img src="docs/ekranlar/secenek.png" alt="Ürün seçenekleri penceresi"></td>
    <td width="50%"><img src="docs/ekranlar/odeme.png" alt="Ödeme al penceresi"></td>
  </tr>
  <tr>
    <td><b>Ürün seçenekleri.</b> Porsiyon zorunlu, yanında isteğe bağlı ve çoklu; fiyat farkı kendiliğinden eklenir.</td>
    <td><b>Ödeme.</b> Nakit, kart, IBAN veya borca yaz; 1/2, 1/3 bölme ve para üstü hesabı.</td>
  </tr>
  <tr>
    <td><img src="docs/ekranlar/bolme.png" alt="Ürüne göre hesap bölme"></td>
    <td><img src="docs/ekranlar/rapor.png" alt="Gün sonu raporu"></td>
  </tr>
  <tr>
    <td><b>Ürüne göre öde.</b> Her misafir kendi yediğini öder; kalan ürünler masada kalır.</td>
    <td><b>Gün sonu.</b> Ödeme türlerine göre ciro, kasada olması gereken nakit, en çok satanlar.</td>
  </tr>
  <tr>
    <td><img src="docs/ekranlar/finans.png" alt="Finans: müşteri ve tedarikçi cari hesapları"></td>
    <td><img src="docs/ekranlar/sistem.png" alt="Ayarlar, Sistem: ön kontroller"></td>
  </tr>
  <tr>
    <td><b>Finans.</b> Veresiye müşteriler ve tedarikçiler: borç, tahsilat, bakiye.</td>
    <td><b>Sistem.</b> Veritabanı, disk, yazıcılar, e-posta ve yedek tek sayfada ✔ / ! / ✘.</td>
  </tr>
</table>

**Telefonda.** Aynı uygulama telefona göre düzenlenir: alttan menü, büyük dokunma alanları, PIN ile hızlı giriş.

<table>
  <tr>
    <td width="33%"><img src="docs/ekranlar/giris-mobil.png" alt="Telefonda giriş ekranı"></td>
    <td width="33%"><img src="docs/ekranlar/masalar-mobil.png" alt="Telefonda masa planı"></td>
    <td width="33%"><img src="docs/ekranlar/adisyon-mobil.png" alt="Telefonda adisyon"></td>
  </tr>
</table>

<sub>Ekranlardaki menü, masalar ve tutarlar örnek veridir.</sub>

## Özellikler

| | |
|---|---|
| **Sipariş** | Masa planı (bölgelere ayrılmış), masa veya paket adisyonu, ürün notu ("acılı", "soğansız"), kalem iptali, masa taşıma |
| **Ödeme** | Nakit, kredi kartı, IBAN, **borca yaz (veresiye)**, parçalı ödeme, **ürüne göre hesap bölme** (her misafir kendi ürünlerini öder), para üstü, yüzde veya tutar indirimi, ikram |
| **Fiş yazdırma** | Ağ üzerindeki termal fiş yazıcılarına (ESC/POS) doğrudan basar. **Kasa ve mutfak için ayrı yazıcı** kullanılabilir. 80 / 58 mm, Türkçe karakter desteği. "Mutfağa gönder" sadece henüz gönderilmemiş ürünleri basar, sonradan çıkarılan ürün için **İPTAL fişi** çıkar |
| **Menü** | Kategori, ürün, fiyat, ürün görseli, **tükendi** anahtarı. Sipariş anında fiyat kopyalanır, menü fiyatı değişince eski adisyonlar bozulmaz |
| **Ürün seçenekleri** | Porsiyon (yarım/tam), ekstra malzeme, pişirme gibi **seçenek grupları**: zorunlu veya isteğe bağlı, tekli veya çoklu seçim, **fiyat farkı** (yarım −60 ₺, peynir +25 ₺). Seçimler mutfak ve hesap fişinde görünür. Yöneticinin düzenlediği **hazır notlar** ("Soğansız") tek dokunuşla eklenir |
| **Finans** | Müşteri (veresiye) ve tedarikçi cari hesapları: borç, tahsilat, alım, ödeme, bakiye |
| **Raporlar** | Gün sonu raporu (nakit/kart/IBAN, kasadaki nakit, en çok satanlar) ve **e-postayla otomatik günlük / haftalık / aylık rapor** (önceki dönemle karşılaştırmalı) |
| **Kullanıcılar** | PIN ile giriş, üç rol (Garson / Kasa / Yönetici). Yetkiler sunucuda da denetlenir, arayüzde sadece gizlenmez |
| **Trendyol Yemek** | Siparişler **otomatik çekilir**, yeni sipariş sesli uyarıyla düşer; **kabul / hazır / yola çıktı / teslim / iptal** (kısmi iptal dahil) Trendyol'a bildirilir, kabulde mutfak fişi basılır. Restoranı açıp kapatma, teslimat süresi ve çalışma saatleri, menü ürünlerini eşleme ("tükendi" ve fiyat Trendyol'a gider), iade onay/ret ve yorum cevaplama. Siparişleri biz sorguladığımız için bilgisayara **dışarıdan erişim gerekmez** |
| **Çoklu cihaz** | Aynı Wi‑Fi'daki tüm telefon, tablet ve bilgisayarlar aynı anda kullanabilir; değişiklikler birkaç saniyede diğer cihazlara yansır |
| **Kolay işletme** | Tek komutla kurulum, **Sistem** sayfasında ✔ / ✘ ön kontrol, her gece otomatik yedek, geri dönüşlü güncelleme |

### Roller

| | Garson | Kasa | Yönetici |
|---|:---:|:---:|:---:|
| Masa / sipariş, ürün ekle-çıkar, not | ✓ | ✓ | ✓ |
| Ödeme al: nakit, kart, IBAN | ✓ | ✓ | ✓ |
| İndirim, ikram, sipariş iptali, borca yazma | | ✓ | ✓ |
| Finans (müşteri / tedarikçi cari), gün sonu | | ✓ | ✓ |
| Menü, masalar, kullanıcılar, yazıcı ve e-posta ayarı | | | ✓ |

## Nasıl çalışır

```
 Telefon / Tablet / PC  ──Wi‑Fi──►  Restoran bilgisayarı (Debian veya Windows)
   (tarayıcıda açılır)               ├─ Restoran servisi  (ASP.NET Core + SQLite, port 5000)
                                     ├─ Fiş yazıcısı  ◄── TCP 9100 (ESC/POS)
                                     ├─ Mutfak yazıcısı ◄── TCP 9100 (isteğe bağlı)
                                     └─ Gece yedeği, e-posta raporları (internet varsa)
```

Tek program çalışır: API arayüzü de sunar. Veritabanı tek bir SQLite dosyasıdır, ayrı bir veritabanı sunucusu kurmazsınız.
İnternet sadece e-posta raporu için gerekir; kesilirse rapor bağlantı gelince gönderilir, siparişler etkilenmez.

## Hızlı deneme (geliştirme)

Gereksinimler: [.NET 10 SDK](https://dotnet.microsoft.com/download) ve Node.js 24.

```bash
git clone https://github.com/ihalilsertkaya/restoran.git && cd restoran

# 1. terminal: API (http://localhost:5255)
dotnet run --project src/Restoran.Api

# 2. terminal: arayüz (http://localhost:5173)
cd web && npm install && npm run dev
```

Tarayıcıda **http://localhost:5173** açılır. Geliştirme ortamında boş veritabanına örnek menü, 8 masa ve üç kullanıcı eklenir:

| Kullanıcı | PIN |
|---|---|
| Yönetici | `1234` |
| Kasa | `2222` |
| Garson Ali | `1111` |

Üretimde hiç kullanıcı yoksa ilk açılışta **yönetici hesabı oluşturma** ekranı gelir. API dokümanı: http://localhost:5255/scalar/v1

## Restoran bilgisayarına kurulum (Debian)

Kurulum betikleri **Debian** (ve Ubuntu) için hazırlandı; 7/24 açık duracak sade bir bilgisayar yeterlidir.
Restoranda Windows kasa bilgisayarı varsa ona da kurulabilir: [Windows'a kurulum](#windowsa-kurulum).
Hedef bilgisayara .NET, Node ya da kaynak kod kurmanız gerekmez.

**1. Paketi hazırlayın** (geliştirme bilgisayarında):

```bash
./deploy/paketle.sh
```

Testleri çalıştırır ve `dist/restoran-<sürüm>-linux-x64.tar.gz` üretir. Pakette yalnızca derlenmiş uygulama ve betikler bulunur.

**2. Restoran bilgisayarında kurun:**

```bash
tar xzf restoran-*.tar.gz && cd restoran-*/
sudo ./kur.sh
```

Kurulum adım adım ilerler ve her adımı gösterir:

```
[✔] Sistem uyumu (Debian/Ubuntu, systemd, işlemci)
[✔] Gerekli sistem paketleri (ICU, saat dilimi, sertifika, sqlite3)
[✘] Servis kullanıcısı (restoran)
      ↳ useradd: ...sebep...
[–] Klasörler ve izinler  (önce düzelmeli: Servis kullanıcısı (restoran))
```

Bir adım hata verirse sebebi yanında yazar. Sorunu giderdikten sonra **yalnızca o adımı** yeniden deneyebilirsiniz, tamamlananlar bozulmaz:

```bash
sudo ./kur.sh --sadece kullanici
./kur.sh --liste                 # adımların son durumu
```

Kurulum şunları yapar: servis kullanıcısı, `/opt/restoran` (uygulama), `/var/lib/restoran` (veritabanı, görseller, yedekler),
açılışta başlayıp çökerse yeniden başlayan systemd servisi, **kapak kapanınca / boşta uyumama** ayarı (`--kapak-atla` ile atlanır) ve gece yedeği.
Bittiğinde tabletler için adresi yazar: `http://<bilgisayar-ip>:5000`. Bilgisayara modemden **sabit IP** vermenizi öneririz.

**3. Güncelleme** (yeni paketi açıp):

```bash
sudo ./guncelle.sh
```

Önce yedek alır, yeni sürümü yan klasöre koyar, geçiş yapar ve sağlık kontrolü yapar. Yeni sürüm açılmazsa **otomatik olarak eski sürüme döner**.
Veritabanına ve görsellere dokunulmaz; veritabanı şeması uygulama açılırken kendiliğinden güncellenir.

**Durum kontrolü:** uygulamada **Ayarlar → Sistem** sayfası veritabanı, disk, saat dilimi, yazıcılar, e-posta ve yedeği ✔ / ! / ✘ olarak gösterir.
Servis günlüğü: `journalctl -u restoran -e`.

## Windows'a kurulum

Restoranda zaten bir **Windows kasa bilgisayarı** varsa ayrı bir bilgisayar gerekmez: sistem o bilgisayara Windows servisi olarak kurulur.
Kasa programı / tarayıcı kullanılmaya devam eder; adisyon sistemi arka planda çalışır (yaklaşık 150–220 MB bellek, 120 MB disk).

**Gerekenler:** Windows 10 (1607 veya üstü) ya da Windows 11, 64-bit Intel/AMD işlemci, yönetici hesabı.
.NET, Node veya başka bir program kurmanız gerekmez. Yazıcı ağ üzerinden (ESC/POS, port 9100) bağlanır; USB yazıcı desteklenmez.

**1. Paketi hazırlayın** (geliştirme bilgisayarında, Linux):

```bash
./deploy/paketle.sh win-x64
```

Testleri çalıştırır ve `dist/restoran-<sürüm>-win-x64.zip` üretir.

**2. Kasa bilgisayarında kurun:** zip dosyasına sağ tıklayıp **Tümünü ayıkla** deyin, açılan klasördeki **`kur.cmd`** dosyasına çift tıklayın.
Windows yönetici izni sorar; kurulum Linux'taki gibi adım adım ilerler ve her adımı `[OK]` / `[X]` olarak gösterir.
Hata alan adım, sebebi giderildikten sonra tek başına tekrar denenebilir (komut satırından, paket klasöründe):

```bat
kur.cmd -Sadece servis
kur.cmd -Liste
kur.cmd -UykuAtla          :: uyku ayarlarına dokunmadan kurar
```

Kurulum şunları yapar:

| | |
|---|---|
| Uygulama | `C:\Program Files\Restoran\releases\<sürüm>`; çalışan sürüm `C:\Program Files\Restoran\current` bağlantısıdır |
| Veri | `C:\ProgramData\Restoran\data` (veritabanı, görseller) ve `\yedek`. Klasöre yalnızca SİSTEM, Yöneticiler ve servis erişebilir |
| Servis | `Restoran` adlı Windows servisi: açılışta kendiliğinden başlar, çökerse yeniden başlar. Kendine özel `NT SERVICE\Restoran` hesabıyla çalışır (yönetici değildir) |
| Güvenlik duvarı | Port 5000'e **yalnızca yerel ağdan** (tabletler, telefonlar) gelen bağlantıya izin verir |
| Uyku | Prizdeyken uyku / hazırda bekletme kapatılır, dizüstünde kapak kapanınca bir şey yapılmaz (`-UykuAtla` ile atlanır; kaldırınca eski ayar geri gelir) |
| Gece yedeği | Görev Zamanlayıcı'da `Restoran Yedek` görevi: her gece 04:30, son 14 yedek. Bilgisayar o saatte kapalıysa açılınca alınır |

Bittiğinde tabletler için adresi yazar: `http://<bilgisayar-ip>:5000`. Kasa bilgisayarının kendisinden: `http://localhost:5000`.
Kasa bilgisayarına modemden **sabit IP** verin. Bu bilgisayar kapalıyken tabletler çalışmaz; gün boyu açık kalmalıdır.
Ayrı bir antivirüs/güvenlik duvarı programı varsa 5000 portuna orada da izin vermek gerekebilir.

**Güncelleme:** yeni paketin zip'ini çıkarıp klasördeki **`guncelle.cmd`** dosyasına çift tıklayın. Linux'taki gibi önce yedek alır,
yeni sürümü yan klasöre koyar, servisi geçirip sağlık kontrolü yapar; yeni sürüm açılmazsa **otomatik olarak eski sürüme döner**.

**Durum ve günlük:** uygulamada **Ayarlar → Sistem**. Servis günlüğü: Olay Görüntüleyicisi → Windows Günlükleri → Uygulama (kaynak `Restoran.Api`).

**Yedek:** elle yedek almak için Görev Zamanlayıcı'da `Restoran Yedek` görevini çalıştırın (veya yönetici PowerShell'de
`Start-ScheduledTask -TaskName 'Restoran Yedek'`). Arşiv Linux'takiyle aynı biçimdedir (`yedek-<tarih>.tar.gz`); sonuçlar
`C:\ProgramData\Restoran\yedek.log` dosyasına yazılır. Buluta da almak için `C:\Program Files\Restoran\bulut-kur.cmd`
(rclone'u resmi siteden indirmeyi önerir; `-Durum` ve `-Kapat` seçenekleri Linux'taki gibidir).

Geri yükleme (yönetici PowerShell; Windows 10'da `tar` hazır gelir):

```powershell
Stop-Service Restoran
Remove-Item C:\ProgramData\Restoran\data\restoran.db*
tar -xzf C:\ProgramData\Restoran\yedek\yedek-XXXX.tar.gz -C C:\ProgramData\Restoran\data
Start-Service Restoran
```

**Kaldırma** (paket klasöründe):

```bat
kaldir.cmd -Deneme         :: hiçbir şey yapmaz, neleri kaldıracağını gösterir
kaldir.cmd                 :: servisi, görevi, güvenlik duvarı kuralını ve uygulamayı kaldırır, VERİYİ KORUR
kaldir.cmd -VeriyiDeSil    :: veritabanı, görseller ve yedekler dahil her şeyi siler (SIL yazmanızı ister)
```

## Trendyol Yemek (Uber Eats Trendyol Go)

**Ayarlar → Trendyol** bölümüne satıcı numarası, API anahtarı ve gizli anahtarı girin (Trendyol satıcı panelinde mağaza adınız → *Hesap Bilgilerim → Entegrasyon Bilgileri*), **Bağlantıyı dene** ile restoranı seçin ve açın.

- Sistem, siparişleri Trendyol'dan düzenli aralıkla **kendisi sorgular**; bilgisayarın internetten erişilebilir olması, sabit IP veya port açılması gerekmez (canlı ortamda IP yetkilendirmesi yok). Aynı paket iki kez adisyon açmaz.
- **Trendyol** sayfasında yeni siparişler uyarı sesiyle düşer: hazırlık süresini seçip **Kabul et** (mutfağa fiş basılır) ya da nedeniyle **Reddet**; sonra **Hazır**, kendi kuryenizle çalışıyorsanız **Yola çıktı** ve **Teslim edildi**. İsterseniz otomatik kabul açılır.
- Online ödenmiş siparişler gün sonu raporunda **Online (Trendyol)** olarak ayrı görünür; kapıda ödemeler nakit/kart olarak işlenir.
- **Menü**: Trendyol menüsünü Trendyol tutar (API'den ürün eklenemez). Ürünlerinizi Trendyol ürünleriyle eşleştirirsiniz; bizde *tükendi* olan ürün Trendyol'da da kapanır, fiyat farkları tek düğmeyle gönderilir.
- **İade** talepleri (4 saat içinde yanıt gerekir) kabul/ret edilir; **yorumlar** okunup cevaplanır (Uber Eats'e geçen restoranlarda yorum servisleri kapandığı için orada "kullanılamıyor" yazar).
- Trendyol'un test ortamı (stage) için **Test ortamı** anahtarı vardır; test hesabı ve IP yetkisi Trendyol'dan istenir. Canlıda kapalı olmalı.

Kapsam dışı: fatura linki gönderimi (e-fatura entegrasyonu olanlar için) ve teslimat bölgeleri düzenleme (Trendyol panelinden yapılır).

## Fiş yazıcısı

Ağ bağlantılı, **ESC/POS** destekleyen termal fiş yazıcılarıyla çalışır (TCP, genelde port 9100; Türkçe için PC857 kod sayfası).
Xprinter XP-Q805K ile kullanılmaktadır.

1. Yazıcının IP adresini öğrenin: yazıcı kapalıyken **FEED** tuşuna basılı tutup açın, yazdırdığı sayfada IP yazar.
2. **Ayarlar → Yazıcı**'ya IP adresini girin, **Test fişi yazdır**'a basın.
3. Mutfak için ikinci bir yazıcı varsa ayrıca girin; boş bırakılırsa mutfak fişleri de fiş yazıcısından çıkar.

Yazıcıya modemden sabit IP verin; adres değişirse fiş çıkmaz. Yazıcıya ulaşılamazsa hiçbir sipariş kaybolmaz, ürünler "gönderilmedi" olarak kalır.

## E-posta raporları

**Ayarlar → E-posta** sayfasından SMTP bilgilerinizi ve alıcıları girin, **Test e-postası gönder** ile deneyin.

| Rapor | Ne zaman | İçerik |
|---|---|---|
| Günlük | Varsayılan 23:30 | O günün ciro, ödeme türü dağılımı, kasadaki nakit, en çok satanlar, geçen haftanın aynı gününe göre fark |
| Haftalık | Pazartesi 08:00 | Geçen pazartesi-pazar, gün gün satış, önceki haftaya göre fark |
| Aylık | Ayın 1'i 08:00 | Geçen ayın tamamı, gün gün satış, önceki aya göre fark |

- Bilgisayar gönderim saatinde kapalıysa ya da internet yoksa, açılınca / bağlanınca **kaçırılan rapor gönderilir**; aynı rapor iki kez gitmez.
- Port 587 (STARTTLS) ve 465 (SSL) otomatik tanınır. Gmail için normal şifre değil **uygulama şifresi** gerekir.
- Bu iş için **ayrı, boş bir posta hesabı** kullanmanızı öneririz (şifre bkz. [Güvenlik notları](#güvenlik-notları)).

## Yedekleme ve geri yükleme

Her gece 04:30'da veritabanı ve ürün görselleri `/var/lib/restoran/yedek/yedek-<tarih>.tar.gz` olarak yedeklenir, son 14 yedek tutulur.
Elle yedek almak için: `sudo systemctl start restoran-yedek`

Yerel yedekler bilgisayarla birlikte gider; bu yüzden yedeği **buluta da** alın:

```bash
sudo /opt/restoran/bulut-kur.sh          # sihirbaz: rclone'u kurar, bulut hesabını bağlatır, dener, açar
sudo /opt/restoran/bulut-kur.sh --durum  # bulut yedeği durumu
sudo /opt/restoran/bulut-kur.sh --kapat  # kapatır ve erişim bilgisini bilgisayardan siler
```

[rclone](https://rclone.org/) sayesinde Google Drive, Dropbox, OneDrive, S3, SFTP ve onlarca başka hedef desteklenir.
Yedek önce yerelde alınır, sonra buluta kopyalanır; internet yoksa yerel yedek yine alınır, **kaçan geceler bir sonraki başarılı çalışmada kendiliğinden tamamlanır**.
Bulutta 60 gün tutulur. Sonuç **Ayarlar → Sistem** sayfasında ✔ / ✘ görünür; son kopyalama 36 saatten eskiyse veya başarısızsa uyarır.
Yedeğin içinde tüm adisyon ve cari verisi vardır: bu iş için ayrı, sadece sizin erişebildiğiniz bir hesap kullanın.

Geri yükleme:

```bash
sudo systemctl stop restoran
sudo rm -f /var/lib/restoran/data/restoran.db*
sudo tar -xzf /var/lib/restoran/yedek/yedek-XXXX.tar.gz -C /var/lib/restoran/data
sudo chown -R restoran:restoran /var/lib/restoran/data
sudo systemctl start restoran
```

## Kaldırma

```bash
./kaldir.sh --deneme              # hiçbir şey yapmaz, neleri kaldıracağını gösterir
sudo ./kaldir.sh                  # uygulamayı ve servisleri kaldırır, VERİYİ KORUR
sudo ./kaldir.sh --veriyi-de-sil  # veritabanı, görseller ve yedekler dahil her şeyi siler (SIL yazmanızı ister)
```

Kaldırma, kurulumun yaptığı her şeyi geri alır (servis, zamanlayıcı, uyumama ayarı, klasörler). Genel sistem paketleri (libicu, sqlite3, curl…) başka programlar da kullanabileceği için bırakılır.

## Güvenlik notları

- Sistem **yerel ağ için** tasarlandı. Port 5000'i internete açmayın. Uzaktan erişim için VPN (örn. Tailscale) veya uzak masaüstü kullanın.
- PIN'ler düz metin saklanmaz (PBKDF2-SHA256, tuzlu). Giriş çerezi `HttpOnly` ve `SameSite=Strict`'tir.
- SMTP şifresi, uygulamanın e-postayı gönderebilmesi için veritabanında **düz metin** saklanır (hash'lenemez, uygulamanın kendisi kullanır). Veri klasörü yalnızca servis hesabına (ve Windows'ta yöneticilere) açıktır; yine de bu iş için ayrılmış bir posta hesabı kullanın.
- Linux'ta servis ayrıcalıksız `restoran` kullanıcısıyla, `NoNewPrivileges` ve `ProtectSystem=strict` ile çalışır.
  Windows'ta kendine özel `NT SERVICE\Restoran` hesabıyla çalışır; veri klasörüne yalnızca SİSTEM, Yöneticiler ve servis erişir.
- Bir güvenlik açığı bulursanız lütfen herkese açık issue yerine GitHub profilimdeki iletişim yoluyla bildirin.

## Geliştirme

```bash
dotnet test                                   # 98 test: iş kuralları, uçtan uca API akışı, yazıcı ve e-posta taklitleriyle
cd web && npm run lint && npx tsc -b          # arayüz denetimi
dotnet ef migrations add <Ad> -p src/Restoran.Api -o Data/Migrations   # model değişince
```

```
src/Restoran.Api/
  Domain/      Varlıklar ve iş kuralları (Order: kalem ekleme, iptal, ödeme)
  Data/        DbContext, migration'lar, örnek veri
  Features/    Endpoint'ler: Menu, Tables, Orders, Accounts, Printing, Reports, Reporting (e-posta), System (ön kontrol)
  Common/      Ortak altyapı (hata yönetimi, yetki, ayar deposu)
web/src/
  api/         Fetch istemcisi, tipler, React Query kancaları
  pages/       Masalar, Adisyon, Menü ve Masalar, Gün Sonu, Finans, Ayarlar
  components/  ui/ = shadcn/ui bileşenleri, ResponsiveDialog (PC'de pencere, telefonda alttan panel)
deploy/        paketle.sh, kur.sh, guncelle.sh, kaldir.sh, yedekle.sh, bulut-kur.sh
deploy/windows kur / guncelle / kaldir / yedekle / bulut-kur .ps1, ortak.ps1, calistir.cmd (UTF-8 BOM'lu kalmalı)
tests/         OrderTests, OrderFlowTests, PrintingTests, RoleAndFinanceTests, ReportingTests, BackupCommandTests
docs/ekranlar README ekran görüntüleri
```

**Teknoloji:** ASP.NET Core 10 (Minimal API) · EF Core + SQLite (WAL) · MailKit · React 19 · Vite · TypeScript · Tailwind CSS 4 · shadcn/ui · TanStack Query · xUnit.

Temel API akışı (tam doküman geliştirme ortamında `/scalar/v1`):

```
POST /api/orders                    { "channel": "DineIn", "tableId": 3 }
POST /api/orders/{id}/items         { "productId": 5, "quantity": 2, "note": "acılı" }
POST /api/orders/{id}/payments      { "amount": 500, "method": "Cash" }
GET  /api/tables                    masa planı + açık adisyonlar
GET  /api/reports/daily?date=2026-11-10
```

## Yol haritası

Ayrıntılar [docs/PLAN.md](docs/PLAN.md) içinde. Öneri ve katkılar için issue açabilirsiniz.

## Lisans

[MIT](LICENSE) © 2026 İbrahim Halil Sertkaya
