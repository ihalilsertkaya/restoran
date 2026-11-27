# Windows betiklerinin ortak tanımları (kur.ps1, guncelle.ps1, kaldir.ps1, bulut-kur.ps1 bunu yükler).
# Bu dosya UTF-8 (BOM'lu) kaydedilmelidir; Windows PowerShell 5.1 BOM'suz dosyadaki Türkçe harfleri bozar.

$AppDir = Join-Path $env:ProgramFiles 'Restoran'          # C:\Program Files\Restoran: uygulama ve eski sürümler
$DataDir = Join-Path $env:ProgramData 'Restoran'          # C:\ProgramData\Restoran: veritabanı, görseller, yedekler
$StateDir = Join-Path $env:ProgramData 'Restoran-kur'     # kurulum durumu ve günlüğü
$Port = 5000
$ServiceName = 'Restoran'
$ServiceAccount = "NT SERVICE\$ServiceName"               # servise özel sanal hesap (parola yok, yönetici değil)
$EventSource = 'Restoran.Api'                             # uygulama günlüğü: Olay Görüntüleyicisi → Uygulama
$TaskName = 'Restoran Yedek'
$FirewallRule = 'Restoran-5000'
$ExePath = Join-Path $AppDir 'current\Restoran.Api.exe'

# Servisin ortam değişkenleri (Linux'taki systemd Environment= satırlarının karşılığı).
function Get-ServiceEnvironment {
    @(
        'ASPNETCORE_ENVIRONMENT=Production',
        "ASPNETCORE_URLS=http://0.0.0.0:$Port",
        'DOTNET_CLI_TELEMETRY_OPTOUT=1',
        "ConnectionStrings__Default=Data Source=$DataDir\data\restoran.db",
        "Storage__Images=$DataDir\data\images",
        "Backup__Dir=$DataDir\yedek",
        "DataProtection__KeysDir=$DataDir\anahtarlar"
    )
}

function Write-Ok([string]$Text) { Write-Host '[OK] ' -ForegroundColor Green -NoNewline; Write-Host $Text }
function Write-Skip([string]$Text) { Write-Host '[--] ' -ForegroundColor DarkGray -NoNewline; Write-Host $Text }
function Write-Fail([string]$Text, [string]$Detail = '') {
    Write-Host '[X]  ' -ForegroundColor Red -NoNewline; Write-Host $Text
    if ($Detail) { $Detail.Trim() -split "`r?`n" | ForEach-Object { Write-Host "      > $_" } }
}

function Test-Admin {
    $principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Assert-Admin {
    if (-not (Test-Admin)) {
        Write-Fail 'Yönetici izni gerekli.' "Aynı adlı .cmd dosyasına çift tıklayın (izin ister) veya PowerShell'i 'Yönetici olarak çalıştır' ile açın."
        exit 1
    }
}

# Harici komut çalıştırır; hata kodunda istisna atar. (PowerShell 5.1'de 'Stop' altında stderr satırı tek başına
# istisna sayıldığı için tercih geçici olarak gevşetilir.)
function Invoke-Native([string]$File, [string[]]$ArgList) {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { $out = & $File @ArgList 2>&1 | Out-String } finally { $ErrorActionPreference = $previous }
    if ($LASTEXITCODE -ne 0) { throw "$File $($ArgList -join ' ') başarısız (kod $LASTEXITCODE): $($out.Trim())" }
    $out
}

# "current" bir dizin bağlantısıdır (junction), Linux'taki /opt/restoran/current sembolik bağının karşılığı.
# Dönen yol, sürüm klasörünün tam yoludur (sonunda \ olmadan); yoksa $null.
function Get-CurrentRelease {
    $item = Get-Item -LiteralPath (Join-Path $AppDir 'current') -Force -ErrorAction SilentlyContinue
    if (-not $item -or $item.LinkType -ne 'Junction') { return $null }
    "$(@($item.Target)[0])".TrimEnd('\')
}

function Remove-CurrentLink {
    $link = Join-Path $AppDir 'current'
    if (Get-Item -LiteralPath $link -Force -ErrorAction SilentlyContinue) {
        # rmdir yalnızca bağlantıyı siler, hedefteki dosyalara dokunmaz (Remove-Item -Recurse eski PowerShell'de hedefi de silebilir).
        Invoke-Native 'cmd.exe' @('/c', 'rmdir', $link) | Out-Null
    }
}

function Set-CurrentRelease([string]$Release) {
    Remove-CurrentLink
    New-Item -ItemType Junction -Path (Join-Path $AppDir 'current') -Target $Release | Out-Null
}

function Test-Healthy {
    try {
        $r = Invoke-WebRequest -Uri "http://127.0.0.1:$Port/" -UseBasicParsing -TimeoutSec 3
        return $r.StatusCode -eq 200
    } catch { return $false }
}

function Wait-Healthy([int]$Seconds = 40) {
    for ($i = 0; $i -lt $Seconds; $i++) {
        if (Test-Healthy) { return $true }
        Start-Sleep -Seconds 1
    }
    $false
}

# Servis açılmadığında sebebini bulmak için son olaylar (uygulama, .NET çökmesi, servis yöneticisi).
function Get-ServiceLog([int]$Max = 8) {
    $since = (Get-Date).AddMinutes(-15)
    $events = @()
    $events += Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = @($EventSource, '.NET Runtime', 'Application Error'); StartTime = $since } -MaxEvents $Max -ErrorAction SilentlyContinue
    $events += Get-WinEvent -FilterHashtable @{ LogName = 'System'; ProviderName = 'Service Control Manager'; StartTime = $since } -MaxEvents 30 -ErrorAction SilentlyContinue |
        Where-Object { $_.Message -match 'Restoran' } | Select-Object -First 3
    ($events | Sort-Object TimeCreated | ForEach-Object {
        "$($_.TimeCreated.ToString('HH:mm:ss')) $($_.ProviderName): $(($_.Message -split "`r?`n" | Select-Object -First 3) -join ' ')"
    }) -join "`n"
}
