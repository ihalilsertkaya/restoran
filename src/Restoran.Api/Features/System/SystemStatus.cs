using System.Globalization;
using System.Net.Sockets;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Features.Printing;
using Restoran.Api.Features.Reporting;
using Restoran.Api.Features.Trendyol;

namespace Restoran.Api.Features.System;

public enum CheckState { Ok, Warning, Error }

/// <summary>Ön kontrolün tek satırı: ✔ (Ok), ! (Warning: ayarlanmamış) veya ✘ (Error: çalışmıyor).</summary>
public record StatusCheck(string Id, string Title, CheckState State, string Detail);

public static class SystemStatusEndpoints
{
    private const long MinFreeBytes = 500L * 1024 * 1024;
    private const long WarnFreeBytes = 2L * 1024 * 1024 * 1024;
    private static readonly TimeSpan MaxBackupAge = TimeSpan.FromHours(36);

    public static void MapSystemStatusEndpoints(this IEndpointRouteBuilder api) =>
        api.MapGet("/system/status", GetStatus).WithTags("Sistem").RequireAuthorization(Policies.Admin);

    private static async Task<Ok<IReadOnlyList<StatusCheck>>> GetStatus(
        AppDbContext db, IConfiguration configuration, TimeProvider clock, CancellationToken ct)
    {
        var print = await PrintSettings.LoadAsync(db, ct);
        var mail = await MailSettings.LoadAsync(db, ct);
        var dataDir = DataDirectory(db);

        var checks = new List<StatusCheck>
        {
            await Database(db, ct),
            WritableFolder("datadir", "Veri klasörü yazılabilir", dataDir),
            DiskSpace(dataDir),
            TimeZone(clock),
            await Printer("printer", "Fiş yazıcısı", print.Receipt, ct),
        };
        if (print.KitchenHost is not null)
            checks.Add(await Printer("kitchen", "Mutfak yazıcısı", print.Kitchen, ct));
        checks.Add(await Mail(db, mail, ct));
        checks.Add(await TrendyolCheck(db, clock, ct));
        checks.Add(Backup(configuration["Backup:Dir"]));
        checks.Add(CloudBackup(configuration["Backup:Dir"], clock));

        return TypedResults.Ok<IReadOnlyList<StatusCheck>>(checks);
    }

    private static async Task<StatusCheck> Database(AppDbContext db, CancellationToken ct)
    {
        const string id = "database", title = "Veritabanı";
        try
        {
            if (!await db.Database.CanConnectAsync(ct))
                return new(id, title, CheckState.Error, "Veritabanına bağlanılamıyor.");
            var pending = (await db.Database.GetPendingMigrationsAsync(ct)).Count();
            return pending > 0
                ? new(id, title, CheckState.Error, $"{pending} güncelleme uygulanmamış. Uygulamayı yeniden başlatın.")
                : new(id, title, CheckState.Ok, "Hazır, güncel.");
        }
        catch (Exception e)
        {
            return new(id, title, CheckState.Error, e.Message);
        }
    }

    private static StatusCheck WritableFolder(string id, string title, string? directory)
    {
        if (directory is null)
            return new(id, title, CheckState.Error, "Veri klasörü belirlenemedi.");
        try
        {
            var probe = Path.Combine(directory, $".yazma-testi-{Guid.NewGuid():N}");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return new(id, title, CheckState.Ok, directory);
        }
        catch (Exception e)
        {
            return new(id, title, CheckState.Error, $"{directory} klasörüne yazılamıyor: {e.Message}");
        }
    }

    private static StatusCheck DiskSpace(string? directory)
    {
        const string id = "disk", title = "Disk alanı";
        try
        {
            // Windows'ta sürücü kökü (C:\\), Linux'ta klasörün kendisi verilir (statvfs bağlı olduğu diski bulur).
            var path = directory ?? (OperatingSystem.IsWindows() ? AppContext.BaseDirectory : "/");
            var free = new DriveInfo(OperatingSystem.IsWindows() ? Path.GetPathRoot(path)! : path).AvailableFreeSpace;
            var detail = $"{free / 1024.0 / 1024 / 1024:N1} GB boş";
            return free switch
            {
                < MinFreeBytes => new(id, title, CheckState.Error, $"{detail}. Yer çok az, kayıt yapılamayabilir."),
                < WarnFreeBytes => new(id, title, CheckState.Warning, $"{detail}. Yakında dolabilir."),
                _ => new(id, title, CheckState.Ok, detail),
            };
        }
        catch (Exception e)
        {
            return new(id, title, CheckState.Warning, $"Okunamadı: {e.Message}");
        }
    }

    private static StatusCheck TimeZone(TimeProvider clock)
    {
        const string id = "timezone", title = "Saat dilimi (Türkiye)";
        try
        {
            return new(id, title, CheckState.Ok, LocalTime.Now(clock).ToString("dd.MM.yyyy HH:mm"));
        }
        catch (Exception e)
        {
            return new(id, title, CheckState.Error, e.Message);
        }
    }

    private static async Task<StatusCheck> Printer(string id, string title, (string Host, int Port)? printer, CancellationToken ct)
    {
        if (printer is not var (host, port))
            return new(id, title, CheckState.Warning, "IP adresi girilmemiş (Ayarlar → Yazıcı).");
        return await CanConnectAsync(host, port, TimeSpan.FromSeconds(2), ct)
            ? new(id, title, CheckState.Ok, $"{host}:{port} yanıt veriyor.")
            : new(id, title, CheckState.Error, $"{host}:{port} bağlanılamadı. Yazıcı açık ve aynı ağda mı?");
    }

    private static async Task<StatusCheck> Mail(AppDbContext db, MailSettings mail, CancellationToken ct)
    {
        const string id = "mail", title = "E-posta raporları";
        if (!mail.IsConfigured)
            return new(id, title, CheckState.Warning, "Sunucu veya alıcı girilmemiş (Ayarlar → E-posta).");
        if (!await CanConnectAsync(mail.Host!, mail.Port, TimeSpan.FromSeconds(3), ct))
            return new(id, title, CheckState.Error, $"{mail.Host}:{mail.Port} sunucusuna ulaşılamıyor. İnternet var mı?");

        var last = new List<string>();
        foreach (var kind in Enum.GetValues<ReportKind>().Where(mail.IsEnabled))
        {
            var sent = await SettingsStore.GetAsync(db, ReportService.LastSentKey(kind), ct);
            last.Add($"{Label(kind)}: {sent ?? "henüz yok"}");
        }
        return last.Count == 0
            ? new(id, title, CheckState.Warning, "Sunucu hazır ama hiçbir rapor açık değil.")
            : new(id, title, CheckState.Ok, "Sunucu yanıt veriyor. Son gönderilen dönem — " + string.Join(" · ", last));

        static string Label(ReportKind kind) => kind switch
        {
            ReportKind.Daily => "günlük",
            ReportKind.Weekly => "haftalık",
            _ => "aylık",
        };
    }

    /// <summary>Trendyol: kapalıysa uyarı (zorunlu değil); açıksa son başarılı eşitleme 3 dakikadan eskiyse veya hata varsa ✘.</summary>
    private static async Task<StatusCheck> TrendyolCheck(AppDbContext db, TimeProvider clock, CancellationToken ct)
    {
        const string id = "trendyol", title = "Trendyol Yemek";
        var cfg = await TrendyolSettings.LoadAsync(db, ct);
        if (!cfg.Enabled)
            return new(id, title, CheckState.Warning, "Kapalı (Ayarlar → Trendyol).");
        if (!cfg.IsConfigured)
            return new(id, title, CheckState.Error, "Açık ama API bilgileri eksik (Ayarlar → Trendyol).");

        var error = await SettingsStore.GetAsync(db, TrendyolWorker.LastErrorKey, ct);
        if (error is not null)
            return new(id, title, CheckState.Error, $"Siparişler çekilemiyor: {error.Split('|', 2).Last()}");

        var lastOk = await SettingsStore.GetAsync(db, TrendyolWorker.LastOkKey, ct);
        if (!DateTimeOffset.TryParse(lastOk, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var when))
            return new(id, title, CheckState.Warning, "Henüz sipariş çekilmedi (birkaç saniye sürebilir).");
        var age = clock.GetUtcNow() - when;
        var detail = $"Son kontrol: {LocalTime.FromUtc(when.UtcDateTime):HH:mm:ss}" + (cfg.UseStage ? " · TEST ortamı" : "");
        return age > TimeSpan.FromMinutes(3)
            ? new(id, title, CheckState.Error, $"{detail}. Siparişler {(int)age.TotalMinutes} dakikadır çekilemiyor.")
            : new(id, title, CheckState.Ok, detail);
    }

    private static StatusCheck Backup(string? directory)
    {
        const string id = "backup", title = "Gece yedeği";
        if (string.IsNullOrWhiteSpace(directory))
            return new(id, title, CheckState.Warning, "Yedek klasörü tanımlı değil (kurulum betiği ayarlar).");
        if (!Directory.Exists(directory))
            return new(id, title, CheckState.Error, $"{directory} klasörü yok.");

        // Sadece gerçek yedek dosyaları sayılır (bulut durum dosyası vb. "yeni yedek" gibi görünmesin).
        var newest = new DirectoryInfo(directory).EnumerateFiles("yedek-*.tar.gz").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
        if (newest is null)
            return new(id, title, CheckState.Warning, "Henüz yedek alınmamış.");
        var age = DateTime.UtcNow - newest.LastWriteTimeUtc;
        var detail = $"Son yedek: {newest.Name} ({(int)age.TotalHours} saat önce)";
        return age > MaxBackupAge ? new(id, title, CheckState.Error, detail) : new(id, title, CheckState.Ok, detail);
    }

    /// <summary>Kullanıcıya gösterilen komutlar kurulu olduğu sisteme göre (Linux: systemd betikleri, Windows: PowerShell).</summary>
    private static class Hint
    {
        public static string CloudSetup => OperatingSystem.IsWindows()
            ? @"C:\Program Files\Restoran\bulut-kur.cmd dosyasını çalıştırın"
            : "kurulum klasöründe: sudo ./bulut-kur.sh";

        public static string RunBackup => OperatingSystem.IsWindows()
            ? "Görev Zamanlayıcı'da 'Restoran Yedek' görevini çalıştırın"
            : "sudo systemctl start restoran-yedek";
    }

    /// <summary>Yedekleme betiği (yedekle.sh / yedekle.ps1) bulut kopyasının sonucunu <c>.bulut-durum</c> dosyasına yazar: "ok|zaman" veya "hata|zaman|sebep".</summary>
    private static StatusCheck CloudBackup(string? directory, TimeProvider clock)
    {
        const string id = "cloud-backup", title = "Bulut yedeği";
        var file = string.IsNullOrWhiteSpace(directory) ? null : Path.Combine(directory, ".bulut-durum");
        if (file is null || !File.Exists(file))
            return new(id, title, CheckState.Warning, $"Ayarlanmamış. Yedeği buluta da almak için {Hint.CloudSetup}");

        var parts = File.ReadAllText(file).Trim().Split('|');
        if (parts.Length < 2 || !DateTimeOffset.TryParse(parts[1], CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var when))
            return new(id, title, CheckState.Error, $"Durum dosyası okunamadı. Yedeği elle çalıştırın: {Hint.RunBackup}");

        var local = LocalTime.FromUtc(when.UtcDateTime).ToString("dd.MM.yyyy HH:mm");
        if (parts[0] != "ok")
            return new(id, title, CheckState.Error, $"Son deneme başarısız ({local}): {(parts.Length > 2 ? parts[2] : "bilinmeyen hata")}. İnternet ve bulut hesabını kontrol edin.");

        var age = clock.GetUtcNow() - when;
        var detail = $"Son kopyalama: {local} ({(int)age.TotalHours} saat önce)";
        return age > MaxBackupAge
            ? new(id, title, CheckState.Error, detail + ". Gece kopyalaması çalışmıyor.")
            : new(id, title, CheckState.Ok, detail);
    }

    private static string? DataDirectory(AppDbContext db)
    {
        var source = new SqliteConnectionStringBuilder(db.Database.GetConnectionString()).DataSource;
        return Path.GetDirectoryName(Path.GetFullPath(source));
    }

    private static async Task<bool> CanConnectAsync(string host, int port, TimeSpan timeout, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(host, port, cts.Token);
            return true;
        }
        catch (Exception e) when (e is SocketException or IOException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            return false;
        }
    }
}
