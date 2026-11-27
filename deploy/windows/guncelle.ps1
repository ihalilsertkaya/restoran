#Requires -Version 5.1
<#
Kurulu sistemi yeni paketle günceller. Yeni paketin zip'ini çıkarıp, klasördeki guncelle.cmd dosyasına çift tıklayın.

Sıra: yedek al → yeni sürümü yan klasöre koy → servisi geçir → sağlık kontrolü.
Yeni sürüm açılmazsa kendiliğinden ESKİ sürüme döner. Veritabanı ve görsellere dokunulmaz.
#>
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ortak.ps1')
Assert-Admin

$PkgDir = $PSScriptRoot
$KeepReleases = 3
$NewVersion = (Get-Content (Join-Path $PkgDir 'VERSION') -Raw).Trim()
$OldRelease = Get-CurrentRelease
if (-not $OldRelease -or -not (Get-Service $ServiceName -ErrorAction SilentlyContinue)) {
    Write-Fail 'Önce ilk kurulum gerekli: kur.cmd'; exit 1
}
$OldVersion = (Get-Content (Join-Path $OldRelease 'VERSION') -Raw -ErrorAction SilentlyContinue)
$OldVersion = if ($OldVersion) { $OldVersion.Trim() } else { 'bilinmiyor' }

Write-Host "Güncelleme: $OldVersion  →  $NewVersion"
if ($OldVersion -eq $NewVersion) { Write-Ok 'Bu sürüm zaten kurulu.'; exit 0 }

# 1) Yedek (çalışan eski sürümün kendi yedek komutuyla; yalnızca yerel)
try {
    Invoke-Native (Join-Path $OldRelease 'Restoran.Api.exe') @('yedekle', '--veri', "$DataDir\data", '--hedef', "$DataDir\yedek", '--sakla', '14') | Out-Null
    Write-Ok 'Güncelleme öncesi yedek alındı'
} catch {
    Write-Fail 'Yedek alınamadı; güncelleme durduruldu (hiçbir şey değişmedi).' $_.Exception.Message; exit 1
}

# 2) Yedek ve bulut betikleri yeni sürümle birlikte yenilenir
foreach ($f in @('yedekle.ps1', 'ortak.ps1', 'bulut-kur.ps1', 'bulut-kur.cmd')) {
    $src = Join-Path $PkgDir $f
    if (Test-Path $src) { Copy-Item $src (Join-Path $AppDir $f) -Force; Unblock-File (Join-Path $AppDir $f) }
}

# 3) Yeni sürümü yan klasöre koy
$NewRelease = Join-Path $AppDir "releases\$NewVersion"
try {
    if (Test-Path "$NewRelease.tmp") { Remove-Item "$NewRelease.tmp" -Recurse -Force }
    Copy-Item -Path (Join-Path $PkgDir 'app') -Destination "$NewRelease.tmp" -Recurse
    Copy-Item (Join-Path $PkgDir 'VERSION') "$NewRelease.tmp\VERSION"
    Get-ChildItem "$NewRelease.tmp" -Recurse -File | Unblock-File
    if (Test-Path $NewRelease) { Remove-Item $NewRelease -Recurse -Force }
    Move-Item "$NewRelease.tmp" $NewRelease
    Write-Ok 'Yeni sürüm kopyalandı'
} catch {
    Write-Fail 'Dosyalar kopyalanamadı; güncelleme durduruldu (hiçbir şey değişmedi).' $_.Exception.Message; exit 1
}

# 4) Geçiş (çalışan program dosyası Windows'ta kilitli olduğu için servis önce durdurulur)
function Switch-Release([string]$Release) {
    Stop-Service $ServiceName -Force
    Set-CurrentRelease $Release
    Start-Service $ServiceName -ErrorAction SilentlyContinue
}

Switch-Release $NewRelease
if (Wait-Healthy 40) {
    Write-Ok 'Yeni sürüm çalışıyor'
} else {
    Write-Fail 'Yeni sürüm açılmadı. Eski sürüme dönülüyor…' (Get-ServiceLog)
    Switch-Release $OldRelease
    if (Wait-Healthy 40) { Write-Ok "Eski sürüme dönüldü ($OldVersion); sistem çalışıyor." }
    else { Write-Fail 'Eski sürüm de açılmadı.' 'Olay Görüntüleyicisi → Windows Günlükleri → Uygulama (kaynak: Restoran.Api)' }
    exit 1
}

# 5) Eski sürümleri temizle (son $KeepReleases kalır; çalışan sürüm hiçbir zaman silinmez)
Get-ChildItem (Join-Path $AppDir 'releases') -Directory | Sort-Object LastWriteTime -Descending |
    Select-Object -Skip $KeepReleases | Where-Object { $_.FullName.TrimEnd('\') -ne $NewRelease } |
    ForEach-Object { Remove-Item $_.FullName -Recurse -Force -ErrorAction SilentlyContinue }
Write-Ok "Güncelleme tamam: $NewVersion"
