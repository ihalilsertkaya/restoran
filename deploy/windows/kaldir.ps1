#Requires -Version 5.1
<#
Restoran sistemini bilgisayardan temiz bir şekilde kaldırır (kur.ps1'in tersi).

  kaldir.cmd -Deneme          Hiçbir şey yapmaz; neleri kaldıracağını gösterir. Önce bunu çalıştırın.
  kaldir.cmd                  Uygulamayı, servisi, zamanlanmış görevi ve ayarları kaldırır. VERİYİ KORUR:
                              veritabanı, ürün görselleri ve yedekler C:\ProgramData\Restoran'da kalır.
  kaldir.cmd -VeriyiDeSil     Veritabanı, görseller ve yedekler dahil HER ŞEYİ siler (onay ister).

Kaldırılmayan: bulut-kur.cmd'nin indirdiği rclone (C:\Program Files\Restoran içindeyse onunla birlikte silinir).
#>
[CmdletBinding()]
param([switch]$Deneme, [switch]$VeriyiDeSil)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ortak.ps1')
if (-not $Deneme) { Assert-Admin }
$SleepFile = Join-Path $StateDir 'uyku'
$Failed = @()

function Invoke-Removal([string]$Title, [scriptblock]$Present, [string]$Describe, [scriptblock]$Action) {
    # Yönetici olmadan (-Deneme) bazı kontroller izin hatası verebilir; o zaman "var" sayılır.
    try { $exists = & $Present } catch { $exists = $true }
    if (-not $exists) { Write-Skip "$Title  (zaten yok)"; return }
    if ($Deneme) { Write-Host '[..] ' -ForegroundColor DarkGray -NoNewline; Write-Host $Title; Write-Host "      > $Describe"; return }
    try { & $Action | Out-Null; Write-Ok $Title }
    catch { Write-Fail $Title $_.Exception.Message; $script:Failed += $Title }
}

Write-Host "Restoran kaldırma$(if ($Deneme) { '  (DENEME: hiçbir şey silinmeyecek)' })" -ForegroundColor White
Write-Host ''

if ($VeriyiDeSil -and -not $Deneme) {
    $size = if (Test-Path $DataDir) { '{0:N0} MB' -f ((Get-ChildItem $DataDir -Recurse -File -ErrorAction SilentlyContinue | Measure-Object Length -Sum).Sum / 1MB) } else { 'boş' }
    Write-Host 'DİKKAT: ' -ForegroundColor Red -NoNewline
    Write-Host "$DataDir ($size) silinecek: veritabanı (tüm adisyonlar, cariler), ürün görselleri ve tüm yedekler."
    Write-Host 'Bu işlem GERİ ALINAMAZ.'
    $answer = Read-Host 'Devam etmek için büyük harflerle SIL yazın'
    if ($answer -cne 'SIL') { Write-Host 'İptal edildi, hiçbir şey silinmedi.'; exit 1 }
    Write-Host ''
}

Invoke-Removal "Servis durduruldu ve kaldırıldı ($ServiceName)" { Get-Service $ServiceName -ErrorAction SilentlyContinue } `
    'Restoran servisi durdurulur, açılışta başlamaz ve silinir' {
    Stop-Service $ServiceName -Force -ErrorAction SilentlyContinue
    Invoke-Native 'sc.exe' @('delete', $ServiceName)
}
Invoke-Removal 'Uygulama günlüğü kaynağı kaldırıldı' { [Diagnostics.EventLog]::SourceExists($EventSource) } `
    "Olay Görüntüleyicisi'ndeki '$EventSource' kaynağı silinir (eski kayıtlar durur)" { [Diagnostics.EventLog]::DeleteEventSource($EventSource) }
Invoke-Removal 'Gece yedeği görevi kaldırıldı' { Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue } `
    "Görev Zamanlayıcı'daki '$TaskName' görevi silinir" { Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false }
Invoke-Removal 'Güvenlik duvarı kuralı kaldırıldı' { Get-NetFirewallRule -Name $FirewallRule -ErrorAction SilentlyContinue } `
    "Port $Port için gelen bağlantı izni silinir" { Remove-NetFirewallRule -Name $FirewallRule }
Invoke-Removal "Uygulama dosyaları silindi ($AppDir)" { Test-Path $AppDir } `
    "$AppDir klasörü silinir (uygulama ve eski sürümler; veri DEĞİL)" {
    Remove-CurrentLink
    Remove-Item -LiteralPath $AppDir -Recurse -Force
}
Invoke-Removal 'Bulut erişim bilgisi silindi (rclone.conf)' { (Test-Path "$DataDir\rclone.conf") -or (Test-Path "$DataDir\bulut.env") } `
    'Bulut hesabı erişim anahtarı bu bilgisayardan silinir (bulutta duran yedeklere dokunulmaz)' {
    Remove-Item "$DataDir\rclone.conf", "$DataDir\bulut.env", "$DataDir\yedek\.bulut-durum" -Force -ErrorAction SilentlyContinue
}
Invoke-Removal 'Uyku ayarları eski haline getirildi' { Test-Path $SleepFile } `
    'kur.cmd öncesindeki uyku / hazırda bekletme / kapak ayarları geri konur' {
    foreach ($line in Get-Content $SleepFile -Encoding UTF8) {
        $p = $line -split ' '
        if ($p.Count -eq 3) { Invoke-Native 'powercfg.exe' @('/setacvalueindex', 'SCHEME_CURRENT', $p[0], $p[1], $p[2]) }
    }
    Invoke-Native 'powercfg.exe' @('/setactive', 'SCHEME_CURRENT')
    Remove-Item $SleepFile -Force
}

if ($VeriyiDeSil) {
    Invoke-Removal "Veri silindi ($DataDir)" { Test-Path $DataDir } `
        "$DataDir SİLİNİR: veritabanı, görseller, yedekler (geri alınamaz)" { Remove-Item -LiteralPath $DataDir -Recurse -Force }
} elseif (Test-Path $DataDir) {
    Write-Skip "Veri korundu: $DataDir  (silmek için: kaldir.cmd -VeriyiDeSil)"
}
Invoke-Removal "Kurulum kayıtları silindi ($StateDir)" { Test-Path $StateDir } `
    "$StateDir (kurulum durumu ve günlüğü) silinir" { Remove-Item -LiteralPath $StateDir -Recurse -Force }

Write-Host ''
if ($Deneme) {
    Write-Host 'Bu bir denemeydi; hiçbir şey değişmedi. Gerçekten kaldırmak için: kaldir.cmd'
} elseif ($Failed.Count) {
    Write-Host "Tamamlanamayan adımlar var: $($Failed -join ', ')" -ForegroundColor Red
    Write-Host "Betiği tekrar çalıştırabilirsiniz; tamamlanan adımlar 'zaten yok' olarak geçilir."
    exit 1
} else {
    Write-Host 'Kaldırma tamam.' -ForegroundColor Green
    if (-not $VeriyiDeSil -and (Test-Path $DataDir)) { Write-Host "Veri $DataDir içinde duruyor; yeniden kurulumda kullanılır." }
}
