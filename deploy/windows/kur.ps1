#Requires -Version 5.1
<#
Restoran sistemini Windows bilgisayara (örn. mevcut kasa bilgisayarı) kurar. Kaldırmak için: kaldir.cmd

  kur.cmd                       Tüm adımları sırayla yapar. Zaten hazır olanları atlar, bozmaz.
  kur.cmd -Sadece servis        Yalnızca o adımı yeniden kurar (diğerlerine dokunmaz).
  kur.cmd -UykuAtla             Uyku ayarlarına dokunmaz.
  kur.cmd -Liste                Adımları ve son durumlarını gösterir.

kur.cmd yönetici izni isteyip bu betiği çalıştırır. Yönetici PowerShell'den: powershell -ExecutionPolicy Bypass -File .\kur.ps1
Her adım [OK] veya [X] (hata + sebebi) olarak gösterilir. Hata alan adım, sebebi giderildikten sonra tek başına
tekrar denenebilir; tamamlananlar yeniden kurulmaz.
#>
[CmdletBinding()]
param([string]$Sadece = '', [switch]$Liste, [switch]$UykuAtla)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ortak.ps1')

$PkgDir = $PSScriptRoot
$StateFile = Join-Path $StateDir 'durum'
$LogFile = Join-Path $StateDir 'kur.log'
$SleepFile = Join-Path $StateDir 'uyku'
$Version = if (Test-Path (Join-Path $PkgDir 'VERSION')) { (Get-Content (Join-Path $PkgDir 'VERSION') -Raw).Trim() } else { 'bilinmiyor' }

$Steps = @('sistem', 'klasorler', 'dosyalar', 'servis', 'izinler', 'guvenlik', 'uyku', 'yedek', 'baslat', 'saglik')
$Title = @{
    sistem    = "Sistem uyumu (Windows 10/11, 64-bit, port $Port boş)"
    klasorler = "Klasörler ($DataDir)"
    dosyalar  = "Uygulama dosyaları ($AppDir)"
    servis    = "Otomatik başlayan Windows servisi ($ServiceName)"
    izinler   = 'Veri klasörü izinleri (yalnızca servis ve yöneticiler)'
    guvenlik  = "Güvenlik duvarı: tabletler için port $Port (yerel ağ)"
    uyku      = 'Prize takılıyken uyumama / kapak kapanınca çalışmaya devam'
    yedek     = 'Gece yedeği (her gün 04:30, Görev Zamanlayıcı)'
    baslat    = 'Servis çalışıyor'
    saglik    = "Uygulama yanıt veriyor (http://127.0.0.1:$Port)"
}
# Bir adımın çalışması için önce hazır olması gereken adımlar.
$Needs = @{
    klasorler = @('sistem'); dosyalar = @('klasorler'); servis = @('dosyalar'); izinler = @('servis')
    guvenlik = @('sistem'); uyku = @('sistem'); yedek = @('dosyalar'); baslat = @('servis', 'izinler'); saglik = @('baslat')
}

# ---------------------------------------------------------------- durum dosyası
function Save-State([string]$Id, [string]$State, [string]$Reason = '') {
    New-Item -ItemType Directory -Force -Path $StateDir | Out-Null
    $lines = @(if (Test-Path $StateFile) { Get-Content $StateFile -Encoding UTF8 | Where-Object { $_ -notlike "$Id|*" } })
    $lines += "$Id|$State|$(Get-Date -Format 'yyyy-MM-dd HH:mm')|$($Reason -replace '[\r\n|]', ' ')"
    Set-Content -Path $StateFile -Value $lines -Encoding UTF8
}

if ($Liste) {
    foreach ($id in $Steps) {
        $line = if (Test-Path $StateFile) { Get-Content $StateFile -Encoding UTF8 | Where-Object { $_ -like "$id|*" } | Select-Object -First 1 }
        $parts = if ($line) { $line -split '\|', 4 } else { @($id, '', 'henüz çalışmadı', '') }
        switch ($parts[1]) {
            'ok' { Write-Host '[OK] ' -ForegroundColor Green -NoNewline }
            'hata' { Write-Host '[X]  ' -ForegroundColor Red -NoNewline }
            default { Write-Host '[ ]  ' -ForegroundColor DarkGray -NoNewline }
        }
        Write-Host ('{0,-10} {1}  ' -f $id, $Title[$id]) -NoNewline
        Write-Host $parts[2] -ForegroundColor DarkGray
        if ($parts[3]) { Write-Host "      > $($parts[3])" }
    }
    exit 0
}

Assert-Admin
New-Item -ItemType Directory -Force -Path $StateDir | Out-Null

# ---------------------------------------------------------------- yardımcılar
function Get-ServiceInfo { Get-CimInstance Win32_Service -Filter "Name='$ServiceName'" -ErrorAction SilentlyContinue }

function Get-ServiceSid {
    (New-Object Security.Principal.NTAccount($ServiceAccount)).Translate([Security.Principal.SecurityIdentifier]).Value
}

# Uyku ayarları: (alt grup, ayar) → AC (prizde) değeri. 0 = hiçbir zaman / hiçbir şey yapma.
$SleepSettings = @(
    @('SUB_SLEEP', 'STANDBYIDLE'),    # şu kadar dakika sonra uyku
    @('SUB_SLEEP', 'HIBERNATEIDLE'),  # şu kadar dakika sonra hazırda beklet
    @('SUB_BUTTONS', 'LIDACTION')     # kapak kapanınca (masaüstünde bu ayar yoktur)
)
function Get-AcValue([string]$Sub, [string]$Setting) {
    $previous = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
    try { $out = (& powercfg.exe /query SCHEME_CURRENT $Sub $Setting 2>&1 | Out-String) } finally { $ErrorActionPreference = $previous }
    if ($LASTEXITCODE -ne 0) { return $null }
    # Çıktı Windows diline göre değişir; sayılar değişmez. Son iki onaltılık değer: AC (prizde) ve DC (pilde).
    $hex = @([regex]::Matches($out, '0x[0-9a-fA-F]{8}') | ForEach-Object { $_.Value })
    if ($hex.Count -lt 2) { return $null }
    [Convert]::ToUInt32($hex[$hex.Count - 2].Substring(2), 16)
}

# ---------------------------------------------------------------- adımlar
# Check: hazırsa hiçbir şey döndürmez, değilse sebebi döndürür.  Do: adımı yapar.
$Check = @{}
$Do = @{}

$Check.sistem = {
    $os = [Environment]::OSVersion.Version
    if ($os.Major -lt 10 -or $os.Build -lt 14393) { return "Windows 10 (1607) veya üstü gerekli; bu bilgisayar: $os" }
    $arch = if ($env:PROCESSOR_ARCHITEW6432) { $env:PROCESSOR_ARCHITEW6432 } else { $env:PROCESSOR_ARCHITECTURE }
    $have = switch ($arch) { 'AMD64' { 'win-x64' } 'ARM64' { 'win-arm64' } default { $arch } }
    $want = if (Test-Path (Join-Path $PkgDir 'ARCH')) { (Get-Content (Join-Path $PkgDir 'ARCH') -Raw).Trim() } else { 'win-x64' }
    if ($want -ne $have) { return "Bu paket $want için hazırlanmış, bu bilgisayar $have" }
    if (-not (Test-Path (Join-Path $PkgDir 'app\Restoran.Api.exe'))) { return 'Paket eksik: app\Restoran.Api.exe bulunamadı (zip dosyasını tamamen çıkardınız mı?)' }
    $listeners = @(Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue)
    if ($listeners.Count) {
        $svc = Get-ServiceInfo
        $ours = $svc -and $svc.ProcessId -and ($listeners | Where-Object { $_.OwningProcess -eq $svc.ProcessId })
        if (-not $ours) {
            $proc = Get-Process -Id $listeners[0].OwningProcess -ErrorAction SilentlyContinue
            return "Port $Port başka bir program tarafından kullanılıyor: $(if ($proc) { $proc.ProcessName } else { "işlem $($listeners[0].OwningProcess)" })"
        }
    }
}

$Check.klasorler = {
    foreach ($d in @("$DataDir\data", "$DataDir\yedek", "$AppDir\releases")) { if (-not (Test-Path $d)) { return "$d yok" } }
}
$Do.klasorler = {
    foreach ($d in @("$DataDir\data", "$DataDir\yedek", "$AppDir\releases")) { New-Item -ItemType Directory -Force -Path $d | Out-Null }
}

$Check.dosyalar = {
    if (-not (Test-Path $ExePath)) { return 'Uygulama kurulu değil' }
    $installed = (Get-Content (Join-Path $AppDir 'current\VERSION') -Raw -ErrorAction SilentlyContinue)
    if (-not $installed -or $installed.Trim() -ne $Version) { return 'Kurulu sürüm paketten farklı (güncelleme için guncelle.cmd kullanın)' }
}
$Do.dosyalar = {
    $svc = Get-Service $ServiceName -ErrorAction SilentlyContinue
    $wasRunning = $svc -and $svc.Status -eq 'Running'
    if ($wasRunning) { Stop-Service $ServiceName -Force }   # çalışan program dosyası Windows'ta silinemez
    $release = Join-Path $AppDir "releases\$Version"
    if (Test-Path "$release.tmp") { Remove-Item "$release.tmp" -Recurse -Force }
    Copy-Item -Path (Join-Path $PkgDir 'app') -Destination "$release.tmp" -Recurse
    Copy-Item (Join-Path $PkgDir 'VERSION') "$release.tmp\VERSION"
    # İnternetten indirilen zip'ten çıkan dosyalardaki "indirildi" işaretini kaldırır.
    Get-ChildItem "$release.tmp" -Recurse -File | Unblock-File
    if ((Get-CurrentRelease) -eq $release) { Remove-CurrentLink }   # aynı sürüm yeniden kuruluyor
    if (Test-Path $release) { Remove-Item $release -Recurse -Force }
    Move-Item "$release.tmp" $release
    Set-CurrentRelease $release
    if ($wasRunning) { Start-Service $ServiceName }
}

$Check.servis = {
    $svc = Get-ServiceInfo
    if (-not $svc) { return 'Servis yok' }
    if ($svc.StartMode -ne 'Auto') { return 'Servis açılışta başlayacak şekilde ayarlı değil' }
    if ($svc.PathName -ne "`"$ExePath`"") { return "Servis başka bir dosyayı çalıştırıyor: $($svc.PathName)" }
    if ($svc.StartName -ne $ServiceAccount) { return "Servis hesabı $ServiceAccount olmalı (şu an: $($svc.StartName))" }
    $vars = @((Get-ItemProperty "HKLM:\SYSTEM\CurrentControlSet\Services\$ServiceName" -Name Environment -ErrorAction SilentlyContinue).Environment)
    if (($vars -join "`n") -ne ((Get-ServiceEnvironment) -join "`n")) { return 'Servis ayarları (ortam değişkenleri) eksik veya eski' }
    if (-not [Diagnostics.EventLog]::SourceExists($EventSource)) { return 'Uygulama günlüğü kaynağı kayıtlı değil' }
}
$Do.servis = {
    if (-not (Get-Service $ServiceName -ErrorAction SilentlyContinue)) {
        New-Service -Name $ServiceName -BinaryPathName "`"$ExePath`"" -DisplayName 'Restoran adisyon sistemi' -StartupType Automatic | Out-Null
    } else {
        $svc = Get-ServiceInfo
        if ($svc.PathName -ne "`"$ExePath`"") {
            $r = Invoke-CimMethod -InputObject $svc -MethodName Change -Arguments @{ PathName = "`"$ExePath`"" }
            if ($r.ReturnValue -ne 0) { throw "Servis yolu değiştirilemedi (kod $($r.ReturnValue))" }
        }
    }
    Invoke-Native 'sc.exe' @('config', $ServiceName, 'start=', 'auto', 'obj=', $ServiceAccount) | Out-Null
    Invoke-Native 'sc.exe' @('description', $ServiceName, 'Garson tabletleri ve kasa için adisyon sistemi (http://bu-bilgisayar:5000)') | Out-Null
    # Çökerse yeniden başlat (systemd Restart=always karşılığı): 3 sn, 3 sn, 10 sn; sayaç günde bir sıfırlanır.
    Invoke-Native 'sc.exe' @('failure', $ServiceName, 'reset=', '86400', 'actions=', 'restart/3000/restart/3000/restart/10000') | Out-Null
    New-ItemProperty -Path "HKLM:\SYSTEM\CurrentControlSet\Services\$ServiceName" -Name Environment `
        -PropertyType MultiString -Value ([string[]](Get-ServiceEnvironment)) -Force | Out-Null
    if (-not [Diagnostics.EventLog]::SourceExists($EventSource)) { [Diagnostics.EventLog]::CreateEventSource($EventSource, 'Application') }
}

$Check.izinler = {
    $acl = Get-Acl $DataDir
    if (-not $acl.AreAccessRulesProtected) { return "$DataDir başka kullanıcılara açık (izinler üst klasörden geliyor)" }
    $sids = @($acl.GetAccessRules($true, $true, [Security.Principal.SecurityIdentifier]) | ForEach-Object { $_.IdentityReference.Value })
    $sid = Get-ServiceSid
    if ($sids -notcontains $sid) { return "Servis hesabının $DataDir klasörüne yazma izni yok" }
    $extra = @($sids | Where-Object { $_ -notin @('S-1-5-18', 'S-1-5-32-544', $sid) })
    if ($extra.Count) { return "$DataDir klasöründe fazladan izin var: $($extra -join ', ')" }
}
$Do.izinler = {
    # Veritabanında tüm adisyonlar ve parola özetleri var: yalnızca SİSTEM, Yöneticiler ve servis hesabı erişir
    # (Linux'taki chmod 700 karşılığı). Adlar Windows diline göre değiştiği için SID kullanılır.
    Invoke-Native 'icacls.exe' @($DataDir, '/inheritance:r', '/grant:r',
        '*S-1-5-18:(OI)(CI)F', '*S-1-5-32-544:(OI)(CI)F', "*$(Get-ServiceSid):(OI)(CI)M", '/Q') | Out-Null
    # Alt klasör ve dosyalarda önceden açıkça verilmiş izin kalmasın; hepsi üstteki kuralları miras alsın.
    Invoke-Native 'icacls.exe' @("$DataDir\*", '/reset', '/T', '/C', '/Q') | Out-Null
    Invoke-Native 'icacls.exe' @($AppDir, '/grant', "*$(Get-ServiceSid):(OI)(CI)RX", '/Q') | Out-Null
}

$Check.guvenlik = {
    $rule = Get-NetFirewallRule -Name $FirewallRule -ErrorAction SilentlyContinue
    if (-not $rule) { return 'Güvenlik duvarı kuralı yok (tabletler bağlanamaz)' }
    if ($rule.Enabled -ne 'True') { return 'Güvenlik duvarı kuralı kapalı' }
}
$Do.guvenlik = {
    Remove-NetFirewallRule -Name $FirewallRule -ErrorAction SilentlyContinue
    # Yalnızca aynı yerel ağdaki cihazlar (tabletler, telefonlar) bağlanabilir; ağ "Ortak" işaretli olsa da çalışır.
    New-NetFirewallRule -Name $FirewallRule -DisplayName "Restoran adisyon (tabletler, TCP $Port)" -Direction Inbound `
        -Action Allow -Protocol TCP -LocalPort $Port -RemoteAddress LocalSubnet -Profile Any | Out-Null
}

$Check.uyku = {
    if ($UykuAtla) { return }
    foreach ($s in $SleepSettings) {
        $v = Get-AcValue $s[0] $s[1]
        if ($null -ne $v -and $v -ne 0) { return "$($s[1]) = $v (0 olmalı)" }
    }
}
$Do.uyku = {
    # Önceki değerler bir kez kaydedilir: kaldir.cmd yalnızca bizim değiştirdiklerimizi geri koyar.
    if (-not (Test-Path $SleepFile)) {
        $saved = foreach ($s in $SleepSettings) { $v = Get-AcValue $s[0] $s[1]; if ($null -ne $v) { "$($s[0]) $($s[1]) $v" } }
        Set-Content -Path $SleepFile -Value @($saved) -Encoding UTF8
    }
    foreach ($s in $SleepSettings) {
        if ($null -ne (Get-AcValue $s[0] $s[1])) { Invoke-Native 'powercfg.exe' @('/setacvalueindex', 'SCHEME_CURRENT', $s[0], $s[1], '0') | Out-Null }
    }
    Invoke-Native 'powercfg.exe' @('/setactive', 'SCHEME_CURRENT') | Out-Null
}

$BackupScripts = @('yedekle.ps1', 'ortak.ps1', 'bulut-kur.ps1', 'bulut-kur.cmd')
$BackupArgs = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File `"$AppDir\yedekle.ps1`""
$Check.yedek = {
    foreach ($f in $BackupScripts) {
        $src = Join-Path $PkgDir $f; $dst = Join-Path $AppDir $f
        if (-not (Test-Path $dst)) { return "$f kurulu değil" }
        if ((Get-FileHash $src).Hash -ne (Get-FileHash $dst).Hash) { return "$f paketten farklı (eski sürüm)" }
    }
    $task = Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue
    if (-not $task) { return 'Zamanlanmış yedek görevi yok' }
    if ($task.State -eq 'Disabled') { return 'Zamanlanmış yedek görevi kapalı' }
    if ($task.Actions[0].Arguments -ne $BackupArgs) { return 'Zamanlanmış yedek görevi eski' }
    if ($task.Triggers[0].StartBoundary -notmatch 'T04:30:00') { return 'Zamanlanmış yedek görevinin saati 04:30 değil' }
}
$Do.yedek = {
    foreach ($f in $BackupScripts) { Copy-Item (Join-Path $PkgDir $f) (Join-Path $AppDir $f) -Force; Unblock-File (Join-Path $AppDir $f) }
    $action = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument $BackupArgs
    $trigger = New-ScheduledTaskTrigger -Daily -At '04:30'
    $principal = New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
    # StartWhenAvailable: bilgisayar 04:30'da kapalıysa yedek açılınca alınır (systemd Persistent=true karşılığı).
    $settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
        -ExecutionTimeLimit (New-TimeSpan -Hours 2)
    Register-ScheduledTask -TaskName $TaskName -Action $action -Trigger $trigger -Principal $principal -Settings $settings `
        -Description 'Restoran veritabanı ve görsellerinin gece yedeği (son 14 tutulur).' -Force | Out-Null
}

$Check.baslat = { if ((Get-Service $ServiceName -ErrorAction SilentlyContinue).Status -ne 'Running') { return 'Servis çalışmıyor' } }
$Do.baslat = {
    try { Start-Service $ServiceName } catch { throw "$($_.Exception.Message)`n$(Get-ServiceLog)" }
}

$Check.saglik = { if (-not (Test-Healthy)) { return "http://127.0.0.1:$Port yanıt vermiyor" } }
$Do.saglik = {
    # Uygulama açılırken veritabanı güncellemelerini uygular; birkaç saniye sürebilir.
    if (-not (Wait-Healthy 30)) { Get-ServiceLog }
}

# ---------------------------------------------------------------- çalıştırıcı
$Result = @{}

function Invoke-CheckStep([string]$Id) {
    try { $reason = & $Check[$Id] } catch { $reason = $_.Exception.Message }
    if ($reason) { ($reason | Out-String).Trim() } else { $null }
}

function Invoke-Step([string]$Id, [bool]$Force = $false) {
    $title = $Title[$Id]
    if (-not $Force) {
        if (-not (Invoke-CheckStep $Id)) { Write-Ok $title; Save-State $Id 'ok'; $Result[$Id] = 'ok'; return }
    }
    foreach ($dep in @($Needs[$Id])) {
        if ($dep -and (Invoke-CheckStep $dep)) {
            Write-Skip "$title  (önce düzelmeli: $($Title[$dep]))"
            Save-State $Id 'hata' "önce '$dep' adımı düzelmeli"; $Result[$Id] = 'skip'; return
        }
    }
    $out = ''
    if ($Do.ContainsKey($Id)) {
        try { $out = (& $Do[$Id] | Out-String).Trim() } catch { $out = $_.Exception.Message }
        Add-Content -Path $LogFile -Value "=== $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') $Id`n$out" -Encoding UTF8
    }
    $reason = Invoke-CheckStep $Id
    if (-not $reason) { Write-Ok $title; Save-State $Id 'ok'; $Result[$Id] = 'ok'; return }
    $detail = $reason
    if ($out) { $detail += "`n" + ((($out -split "`r?`n") | Select-Object -Last 6) -join "`n") }
    Write-Fail $title $detail
    Save-State $Id 'hata' (($reason -split "`r?`n")[0])
    $Result[$Id] = 'fail'
}

Write-Host "Restoran kurulumu  (sürüm $Version)" -ForegroundColor White
Write-Host ''

if ($Sadece) {
    if (-not $Title.ContainsKey($Sadece)) { Write-Host "Bilinmeyen adım: $Sadece. Adımlar: $($Steps -join ' ')"; exit 2 }
    Invoke-Step $Sadece $true
} else {
    foreach ($id in $Steps) {
        if ($id -eq 'uyku' -and $UykuAtla) { Write-Skip "$($Title[$id])  (atlandı: -UykuAtla)"; continue }
        Invoke-Step $id
    }
}

$failed = @($Steps | Where-Object { $Result[$_] -in @('fail', 'skip') })
Write-Host ''
if (-not $failed.Count -and $Sadece) {
    Write-Host "'$Sadece' adımı tamam." -ForegroundColor Green -NoNewline; Write-Host '  Tüm adımların durumu için: kur.cmd'
} elseif (-not $failed.Count) {
    Write-Host 'Kurulum tamam.' -ForegroundColor Green
    Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue |
        Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254.*' } |
        ForEach-Object { Write-Host "  Tabletlerden / telefondan:  http://$($_.IPAddress):$Port" }
    Write-Host '  Bu bilgisayardan:  http://localhost:5000'
    Write-Host '  İlk açılışta tarayıcıda yönetici hesabı oluşturma ekranı gelir.'
    Write-Host "  Sonra: Ayarlar → Yazıcı, E-posta, Sistem. Yedeği buluta da almak için: $AppDir\bulut-kur.cmd"
    Write-Host '  Bu bilgisayar kapalıyken tabletler çalışmaz; gün boyu açık kalmalı.'
} else {
    Write-Host "Tamamlanamayan adımlar: $($failed -join ' ')" -ForegroundColor Red
    Write-Host 'Sebebi giderip yalnızca o adımı tekrar deneyin (diğerleri bozulmaz):'
    foreach ($id in $failed) { Write-Host "  kur.cmd -Sadece $id" }
    Write-Host "Ayrıntılı kayıt: $LogFile"
    exit 1
}
