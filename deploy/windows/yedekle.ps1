#Requires -Version 5.1
<#
Veritabanı ve ürün görsellerini tek bir tar.gz olarak yedekler; son 14 yedeği tutar (yedekle.sh'ın Windows karşılığı).
Bulut yedeği açıksa (bulut-kur.cmd; bulut.env varsa) yedekleri rclone ile buluta da kopyalar.
Görev Zamanlayıcı her gece 04:30'da SİSTEM hesabıyla çalıştırır. Elle çalıştırmak için (yönetici PowerShell):
  Start-ScheduledTask -TaskName 'Restoran Yedek'
Arşivi uygulamanın kendisi hazırlar (Restoran.Api.exe yedekle): sqlite3 veya tar programı gerekmez.
Her çalışmanın sonucu C:\ProgramData\Restoran\yedek.log dosyasına yazılır.
#>
param(
    [string]$Veri = (Join-Path $env:ProgramData 'Restoran\data'),
    [string]$Hedef = (Join-Path $env:ProgramData 'Restoran\yedek'),
    [int]$Sakla = 14,
    [int]$BulutGun = 60   # bulutta bu kadar gün saklanır
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ortak.ps1')
$Log = Join-Path $DataDir 'yedek.log'
$CloudEnv = Join-Path $DataDir 'bulut.env'

function Write-Log([string]$Text) {
    $line = "$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') $Text"
    Write-Host $line
    Add-Content -Path $Log -Value $line -Encoding UTF8
}

function Invoke-Quiet([string]$File, [string[]]$ArgList) {
    $previous = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
    try { $out = & $File @ArgList 2>&1 | Out-String } finally { $ErrorActionPreference = $previous }
    [pscustomobject]@{ Code = $LASTEXITCODE; Output = $out.Trim() }
}

# Günlük şişmesin: son 1000 satır kalır.
if ((Test-Path $Log) -and (Get-Item $Log).Length -gt 200KB) {
    $keep = Get-Content $Log -Encoding UTF8 | Select-Object -Last 1000
    Set-Content -Path $Log -Value $keep -Encoding UTF8
}

if (-not (Test-Path $ExePath)) { Write-Log "HATA: uygulama bulunamadı: $ExePath (kur.cmd çalıştırıldı mı?)"; exit 1 }
$r = Invoke-Quiet $ExePath @('yedekle', '--veri', $Veri, '--hedef', $Hedef, '--sakla', "$Sakla")
if ($r.Code -ne 0) { Write-Log "HATA: yerel yedek alınamadı: $($r.Output)"; exit 1 }
Write-Log $r.Output

# Bulut kopyası: yerel yedek ZATEN alınmıştır, bulut hatası onu etkilemez. "copy" bulutta eksik olan tüm yedekleri
# gönderdiği için internet yok diye kaçan geceler bir sonraki başarılı çalışmada kendiliğinden tamamlanır.
# Sonuç yedek klasöründeki .bulut-durum dosyasına yazılır; uygulamadaki Ayarlar → Sistem sayfası bunu okur.
if (-not (Test-Path $CloudEnv)) { exit 0 }
$cfg = @{}
Get-Content $CloudEnv -Encoding UTF8 | Where-Object { $_ -match '^\s*([A-Z_]+)=(.*)$' } | ForEach-Object { $cfg[$Matches[1]] = $Matches[2].Trim() }
if (-not $cfg['RESTORAN_CLOUD']) { exit 0 }

$status = Join-Path $Hedef '.bulut-durum'
$now = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
$rclone = if ($cfg['RCLONE_EXE']) { $cfg['RCLONE_EXE'] } else { 'rclone.exe' }
$common = @('--config', $cfg['RCLONE_CONFIG'])
$r = Invoke-Quiet $rclone (@('copy', $Hedef, $cfg['RESTORAN_CLOUD'], '--include', 'yedek-*.tar.gz', '--retries', '3', '--low-level-retries', '5') + $common)
if ($r.Code -eq 0) {
    Invoke-Quiet $rclone (@('delete', $cfg['RESTORAN_CLOUD'], '--include', 'yedek-*.tar.gz', '--min-age', "$($BulutGun)d") + $common) | Out-Null
    # BOM'suz yazılır: uygulama dosyayı düz metin olarak okur.
    [IO.File]::WriteAllText($status, "ok|$now`n")
    Write-Log "Buluta kopyalandı: $($cfg['RESTORAN_CLOUD'])"
} else {
    $reason = (($r.Output -split "`r?`n") | Where-Object { $_ } | Select-Object -Last 1) -replace '\|', ''
    if ($reason.Length -gt 200) { $reason = $reason.Substring(0, 200) }
    [IO.File]::WriteAllText($status, "hata|$now|$reason`n")
    Write-Log "HATA: buluta kopyalanamadı: $reason"
    exit 1
}
