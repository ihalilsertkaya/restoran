#Requires -Version 5.1
<#
Gece yedeğini buluta da kopyalar (rclone ile: Google Drive, Dropbox, OneDrive, S3, SFTP…). bulut-kur.sh'ın Windows karşılığı.

  bulut-kur.cmd             Sihirbaz: rclone'u indirir, bulut hesabını bağlatır, dener, açar.
  bulut-kur.cmd -Durum      Bulut yedeğinin şu anki durumunu gösterir.
  bulut-kur.cmd -Kapat      Bulut yedeğini kapatır ve bulut erişim bilgisini bu bilgisayardan siler.
                            (Bulutta zaten duran yedeklere dokunmaz.)

Önce kur.cmd çalışmış olmalı. Sonra her gece 04:30'da yedek önce yerelde alınır, sonra buluta kopyalanır.
İnternet yoksa yerel yedek yine alınır; kaçan geceler bir sonraki başarılı çalışmada tamamlanır.
Yedek içinde tüm adisyon ve cari verisi vardır: bu iş için ayrı, sadece sizin erişebildiğiniz bir hesap kullanın.
#>
[CmdletBinding()]
param([switch]$Durum, [switch]$Kapat)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ortak.ps1')
Assert-Admin

$Conf = Join-Path $DataDir 'rclone.conf'
$EnvFile = Join-Path $DataDir 'bulut.env'
$StatusFile = Join-Path $DataDir 'yedek\.bulut-durum'
$Remote = 'restoran-yedek'
$RemotePath = 'restoran-yedekleri'
$RcloneDir = Join-Path $AppDir 'rclone'

function Find-Rclone {
    $local = Join-Path $RcloneDir 'rclone.exe'
    if (Test-Path $local) { return $local }
    $cmd = Get-Command rclone.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $null
}

function Invoke-Rclone([string[]]$ArgList) { Invoke-Native $script:Rclone (@($ArgList) + @('--config', $Conf)) }

function Test-Remote {
    if (-not $script:Rclone -or -not (Test-Path $Conf)) { return $false }
    try { (Invoke-Rclone @('listremotes')) -split "`r?`n" -contains "$($Remote):" } catch { $false }
}

$script:Rclone = Find-Rclone

# ------------------------------------------------------------------ durum
if ($Durum) {
    Write-Host 'Bulut yedeği durumu' -ForegroundColor White; Write-Host ''
    if (Test-Path $EnvFile) {
        $target = (Get-Content $EnvFile -Encoding UTF8 | Where-Object { $_ -like 'RESTORAN_CLOUD=*' }) -replace '^RESTORAN_CLOUD=', ''
        Write-Ok "Açık (hedef: $target)"
    } else { Write-Skip 'Kapalı (açmak için: bulut-kur.cmd)' }
    if (Test-Path $StatusFile) {
        $p = (Get-Content $StatusFile -Raw).Trim() -split '\|'
        if ($p[0] -eq 'ok') { Write-Ok "Son başarılı kopyalama: $($p[1])" } else { Write-Fail "Son deneme başarısız ($($p[1]))" ($p | Select-Object -Skip 2) }
    } else { Write-Skip 'Henüz bulut kopyalaması yapılmadı' }
    if (Test-Remote) {
        $n = @((Invoke-Rclone @('lsf', "$($Remote):$RemotePath", '--include', 'yedek-*.tar.gz')) -split "`r?`n" | Where-Object { $_ }).Count
        Write-Host "      Bulutta $n yedek dosyası var."
    }
    exit 0
}

# ------------------------------------------------------------------ kapat
if ($Kapat) {
    Write-Host 'Bulut yedeği kapatılıyor' -ForegroundColor White; Write-Host ''
    Remove-Item $EnvFile, $StatusFile -Force -ErrorAction SilentlyContinue
    Write-Ok 'Bulut yedeği kapatıldı (yerel gece yedeği devam eder)'
    if (Test-Path $Conf) { Remove-Item $Conf -Force; Write-Ok "Bulut erişim bilgisi bu bilgisayardan silindi ($Conf)" }
    Write-Host 'Bulutta duran yedek dosyalarına dokunulmadı. rclone programı bırakıldı.'
    exit 0
}

# ------------------------------------------------------------------ sihirbaz
Write-Host 'Bulut yedeği kurulumu' -ForegroundColor White; Write-Host ''

if (-not (Test-Path $DataDir) -or -not (Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue)) {
    Write-Fail 'Önce ilk kurulum gerekli' 'kur.cmd'; exit 1
}

# 1) rclone
if ($script:Rclone) {
    Write-Skip "rclone zaten var ($script:Rclone)"
} else {
    $url = 'https://downloads.rclone.org/rclone-current-windows-amd64.zip'
    Write-Host "rclone bu bilgisayarda yok. Resmi siteden indirilecek: $url (yaklaşık 25 MB)"
    $answer = Read-Host 'İndirilsin mi? (e/h)'
    if ($answer -notmatch '^[eEyY]') {
        Write-Fail 'rclone olmadan bulut yedeği kurulamaz.' "rclone.exe'yi kendiniz indirip $RcloneDir klasörüne koyabilir, sonra bu betiği tekrar çalıştırabilirsiniz."
        exit 1
    }
    try {
        [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
        $tmp = Join-Path $env:TEMP "rclone-$([guid]::NewGuid().ToString('N'))"
        New-Item -ItemType Directory -Path $tmp | Out-Null
        $ProgressPreference = 'SilentlyContinue'   # PowerShell 5.1'de ilerleme çubuğu indirmeyi çok yavaşlatır
        Invoke-WebRequest -Uri $url -OutFile "$tmp\rclone.zip" -UseBasicParsing
        Expand-Archive "$tmp\rclone.zip" -DestinationPath $tmp
        $exe = Get-ChildItem $tmp -Recurse -Filter rclone.exe | Select-Object -First 1
        if (-not $exe) { throw 'Zip içinde rclone.exe bulunamadı' }
        New-Item -ItemType Directory -Force -Path $RcloneDir | Out-Null
        Copy-Item $exe.FullName (Join-Path $RcloneDir 'rclone.exe') -Force
        Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
        $script:Rclone = Join-Path $RcloneDir 'rclone.exe'
        Write-Ok "rclone indirildi ($script:Rclone)"
    } catch {
        Write-Fail 'rclone indirilemedi' $_.Exception.Message; exit 1
    }
}

# 2) Bulut hesabı
if (Test-Remote) {
    Write-Skip "Bulut hesabı zaten tanımlı ('$Remote'). Yeniden tanımlamak için önce: bulut-kur.cmd -Kapat"
} else {
    Write-Host ''
    Write-Host 'Bulut hesabını tanımlayın (rclone sorularını yanıtlayarak):' -ForegroundColor White
    Write-Host "  • n  (New remote)  →  name:  $Remote   (adı tam olarak böyle yazın)"
    Write-Host '  • Storage: listeden bulutunuzu seçin (drive = Google Drive, dropbox, onedrive, s3, sftp …)'
    Write-Host '  • client_id / client_secret / diğer sorular: boş bırakıp Enter'
    Write-Host '  • "Use auto config?" sorusuna  y  deyin: tarayıcı açılır, hesabınıza izin verin.'
    Write-Host '  • Sonunda  y  ile onaylayıp  q  ile çıkın.'
    Write-Host ''
    Read-Host "Hazır olunca Enter'a basın" | Out-Null
    & $script:Rclone config --config $Conf
    if (-not (Test-Remote)) {
        Write-Fail "'$Remote' adlı bulut hesabı tanımlanmadı" "Adı tam olarak '$Remote' yazdığınızdan emin olup betiği tekrar çalıştırın."; exit 1
    }
    Write-Ok 'Bulut hesabı tanımlandı'
}

# 3) Bağlantı testi
$probe = Join-Path $env:TEMP "restoran-bulut-testi-$([guid]::NewGuid().ToString('N')).txt"
Set-Content -Path $probe -Value "bağlantı testi $((Get-Date).ToUniversalTime().ToString('s'))Z"
try {
    Invoke-Rclone @('copyto', $probe, "$($Remote):$RemotePath/.baglanti-testi") | Out-Null
    Invoke-Rclone @('deletefile', "$($Remote):$RemotePath/.baglanti-testi") | Out-Null
    Write-Ok "Buluta dosya yüklenebiliyor ($($Remote):$RemotePath)"
} catch {
    Write-Fail 'Buluta dosya yüklenemedi' $_.Exception.Message; exit 1
} finally { Remove-Item $probe -Force -ErrorAction SilentlyContinue }

# 4) Aç
Set-Content -Path $EnvFile -Encoding UTF8 -Value @(
    "RESTORAN_CLOUD=$($Remote):$RemotePath",
    "RCLONE_CONFIG=$Conf",
    "RCLONE_EXE=$script:Rclone"
)
Write-Ok 'Bulut yedeği açıldı'

# 5) Şimdi bir yedek alıp buluta gönder (gece görevinin aynısı, SİSTEM hesabıyla)
Write-Host '      Şimdi bir yedek alınıp buluta gönderiliyor (veri büyükse biraz sürebilir)…'
Remove-Item $StatusFile -Force -ErrorAction SilentlyContinue
Start-ScheduledTask -TaskName $TaskName
Start-Sleep -Seconds 2
$deadline = (Get-Date).AddMinutes(30)
while ((Get-ScheduledTask -TaskName $TaskName).State -eq 'Running' -and (Get-Date) -lt $deadline) { Start-Sleep -Seconds 2 }
$state = if (Test-Path $StatusFile) { ((Get-Content $StatusFile -Raw).Trim() -split '\|')[0] } else { '' }
if ($state -eq 'ok') {
    Write-Ok 'İlk yedek buluta gönderildi'
} else {
    $log = if (Test-Path "$DataDir\yedek.log") { (Get-Content "$DataDir\yedek.log" -Encoding UTF8 | Select-Object -Last 4) -join "`n" } else { '' }
    Write-Fail 'İlk yedek buluta gönderilemedi' $log; exit 1
}

Write-Host ''
Write-Host 'Bulut yedeği hazır.' -ForegroundColor Green -NoNewline
Write-Host " Her gece 04:30'da yedek yerelde alınıp buluta da kopyalanır."
Write-Host 'Durum: uygulamada Ayarlar → Sistem   veya   bulut-kur.cmd -Durum'
