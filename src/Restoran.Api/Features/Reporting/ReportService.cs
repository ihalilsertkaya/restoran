using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;
using Restoran.Api.Features.Printing;
using Restoran.Api.Features.Reports;

namespace Restoran.Api.Features.Reporting;

public static class ReportService
{
    /// <summary>Son gönderilen dönemin son günü ("yyyy-MM-dd") bu anahtarda tutulur; aynı rapor iki kez gitmesin.</summary>
    public static string LastSentKey(ReportKind kind) => $"report.last.{kind.ToString().ToLowerInvariant()}";

    /// <summary>
    /// Vadesi gelmiş ve henüz gönderilmemiş raporları gönderir; kaç rapor gittiğini döndürür.
    /// Bir rapor ilk kez açıldığında geçmiş döneme ait rapor gönderilmez, sadece bundan sonrakiler gider.
    /// Gönderim hata verirse istisna fırlatır; o rapor "gönderildi" işaretlenmez ve sonra yeniden denenir.
    /// </summary>
    public static async Task<int> SendDueAsync(AppDbContext db, IMailSender mailer, DateTime localNow, CancellationToken ct)
    {
        var mail = await MailSettings.LoadAsync(db, ct);
        if (!mail.IsConfigured)
            return 0;

        var sent = 0;
        foreach (var kind in Enum.GetValues<ReportKind>())
        {
            if (!mail.IsEnabled(kind))
                continue;

            var period = ReportSchedule.LatestDue(kind, localNow, mail.TimeOf(kind));
            var last = await SettingsStore.GetAsync(db, LastSentKey(kind), ct);

            if (!DateOnly.TryParseExact(last, "yyyy-MM-dd", out var lastSent))
            {
                // İlk açılış: geçmişe dönük rapor gönderme, sadece bu dönemi "geçildi" say.
                await SettingsStore.SetAsync(db, LastSentKey(kind), period.To.ToString("yyyy-MM-dd"), ct);
                await db.SaveChangesAsync(ct);
                continue;
            }
            if (lastSent >= period.To)
                continue;

            await SendAsync(db, mailer, mail, kind, period, ct);
            await SettingsStore.SetAsync(db, LastSentKey(kind), period.To.ToString("yyyy-MM-dd"), ct);
            await db.SaveChangesAsync(ct);
            sent++;
        }
        return sent;
    }

    /// <summary>"Şimdi gönder" düğmesi: günlükte bugünün şu ana kadarki raporu, diğerlerinde son tamamlanan dönem.</summary>
    public static async Task SendNowAsync(AppDbContext db, IMailSender mailer, ReportKind kind, DateTime localNow, CancellationToken ct)
    {
        var mail = await MailSettings.LoadAsync(db, ct);
        if (!mail.IsConfigured)
            throw new DomainException("E-posta sunucusu ve en az bir alıcı adresi girilmeden rapor gönderilemez.");

        var period = kind == ReportKind.Daily
            ? new ReportPeriod(DateOnly.FromDateTime(localNow), DateOnly.FromDateTime(localNow))
            : ReportSchedule.LatestDue(kind, localNow, mail.TimeOf(kind));
        await SendAsync(db, mailer, mail, kind, period, ct);
    }

    public static async Task SendTestAsync(AppDbContext db, IMailSender mailer, CancellationToken ct)
    {
        var mail = await MailSettings.LoadAsync(db, ct);
        var print = await PrintSettings.LoadAsync(db, ct);
        var (subject, html) = ReportEmail.RenderTest(print.RestaurantName);
        await mailer.SendAsync(mail, mail.RecipientList, subject, html, ct);
    }

    private static async Task SendAsync(
        AppDbContext db, IMailSender mailer, MailSettings mail, ReportKind kind, ReportPeriod period, CancellationToken ct)
    {
        var report = await ReportBuilder.BuildAsync(db, period.From, period.To, ct);
        var before = ReportSchedule.Previous(kind, period);
        var previous = await ReportBuilder.BuildAsync(db, before.From, before.To, ct);
        var print = await PrintSettings.LoadAsync(db, ct);

        var (subject, html) = ReportEmail.Render(kind, report, previous, print.RestaurantName);
        await mailer.SendAsync(mail, mail.RecipientList, subject, html, ct);
    }
}
