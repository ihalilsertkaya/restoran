using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Restoran.Api.Data;
using Restoran.Api.Domain;
using Restoran.Api.Features.Menu;
using Restoran.Api.Features.Orders;
using Restoran.Api.Features.Reporting;
using Restoran.Api.Features.System;

namespace Restoran.Api.Tests;

public class ReportScheduleTests
{
    private static readonly TimeOnly Evening = new(23, 30);
    private static readonly TimeOnly Morning = new(8, 0);

    [Fact]
    public void Daily_evening_report_is_for_the_same_day_once_the_time_has_passed()
    {
        // 2026-11-21 Cumartesi
        var before = ReportSchedule.LatestDue(ReportKind.Daily, new DateTime(2026, 11, 21, 20, 0, 0), Evening);
        var after = ReportSchedule.LatestDue(ReportKind.Daily, new DateTime(2026, 11, 21, 23, 45, 0), Evening);
        Assert.Equal(new DateOnly(2026, 11, 20), before.To);
        Assert.Equal(new DateOnly(2026, 11, 21), after.To);
    }

    [Fact]
    public void Daily_morning_report_is_for_the_previous_day()
    {
        var due = ReportSchedule.LatestDue(ReportKind.Daily, new DateTime(2026, 11, 21, 9, 0, 0), Morning);
        Assert.Equal(new DateOnly(2026, 11, 20), due.From);
        Assert.Equal(new DateOnly(2026, 11, 20), due.To);
    }

    [Fact]
    public void Weekly_report_covers_last_monday_to_sunday()
    {
        // Cumartesi: son vadesi gelen pazartesi 16 Kasım → 9-15 Kasım
        var saturday = ReportSchedule.LatestDue(ReportKind.Weekly, new DateTime(2026, 11, 21, 12, 0, 0), Morning);
        Assert.Equal(new DateOnly(2026, 11, 9), saturday.From);
        Assert.Equal(new DateOnly(2026, 11, 15), saturday.To);

        // Pazartesi sabah saatinden önce henüz yeni rapor yok, saatten sonra var.
        var monEarly = ReportSchedule.LatestDue(ReportKind.Weekly, new DateTime(2026, 11, 23, 7, 0, 0), Morning);
        var monLate = ReportSchedule.LatestDue(ReportKind.Weekly, new DateTime(2026, 11, 23, 8, 1, 0), Morning);
        Assert.Equal(new DateOnly(2026, 11, 15), monEarly.To);
        Assert.Equal(new DateOnly(2026, 11, 22), monLate.To);
        Assert.Equal(new DateOnly(2026, 11, 16), monLate.From);
    }

    [Fact]
    public void Monthly_report_covers_the_previous_month()
    {
        var mid = ReportSchedule.LatestDue(ReportKind.Monthly, new DateTime(2026, 11, 21, 12, 0, 0), Morning);
        Assert.Equal(new DateOnly(2026, 10, 1), mid.From);
        Assert.Equal(new DateOnly(2026, 10, 31), mid.To);

        var firstEarly = ReportSchedule.LatestDue(ReportKind.Monthly, new DateTime(2026, 12, 1, 7, 0, 0), Morning);
        var firstLate = ReportSchedule.LatestDue(ReportKind.Monthly, new DateTime(2026, 12, 1, 8, 5, 0), Morning);
        Assert.Equal(new DateOnly(2026, 10, 31), firstEarly.To);
        Assert.Equal(new DateOnly(2026, 11, 1), firstLate.From);
        Assert.Equal(new DateOnly(2026, 11, 30), firstLate.To);
    }

    [Fact]
    public void Previous_period_is_same_weekday_last_week_for_daily_and_previous_month_for_monthly()
    {
        var day = new ReportPeriod(new DateOnly(2026, 11, 21), new DateOnly(2026, 11, 21));
        Assert.Equal(new DateOnly(2026, 11, 14), ReportSchedule.Previous(ReportKind.Daily, day).From);

        var month = new ReportPeriod(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30));
        var previous = ReportSchedule.Previous(ReportKind.Monthly, month);
        Assert.Equal(new DateOnly(2026, 10, 1), previous.From);
        Assert.Equal(new DateOnly(2026, 10, 31), previous.To);
    }
}

public class MailAndReportTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private HttpClient _admin = null!;

    public async Task InitializeAsync()
    {
        _admin = await factory.LoginAsync(UserRole.Admin);
        factory.Mailer.Clear();
        factory.Mailer.Fail = false;
        foreach (var file in Directory.GetFiles(factory.BackupDir))
            File.Delete(file);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static object Settings(string? password = "gizli", string recipients = "sahip@example.com; muhasebe@example.com", bool daily = true) => new
    {
        host = "smtp.example.com",
        port = 587,
        user = "rapor@example.com",
        password,
        fromAddress = "rapor@example.com",
        fromName = "Lezzet Lokantası",
        recipients,
        dailyEnabled = daily,
        dailyTime = "23:30",
        weeklyEnabled = true,
        weeklyTime = "08:00",
        monthlyEnabled = true,
        monthlyTime = "08:00",
    };

    [Fact]
    public async Task Password_is_never_returned_and_survives_a_save_without_password()
    {
        var saved = await _admin.PutAsJsonAsync("/api/settings/mail", Settings());
        saved.EnsureSuccessStatusCode();
        var body = await saved.Content.ReadAsStringAsync();
        Assert.DoesNotContain("gizli", body);
        Assert.Contains("\"hasPassword\":true", body);
        Assert.Contains("sahip@example.com, muhasebe@example.com", body);

        // Şifre alanı boş gönderilirse eskisi kalır.
        (await _admin.PutAsJsonAsync("/api/settings/mail", Settings(password: null))).EnsureSuccessStatusCode();
        var again = await _admin.GetStringAsync("/api/settings/mail");
        Assert.Contains("\"hasPassword\":true", again);
    }

    [Fact]
    public async Task Invalid_recipient_or_time_is_rejected()
    {
        var bad = await _admin.PutAsJsonAsync("/api/settings/mail", Settings(recipients: "bu-adres-degil"));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Contains("bu-adres-degil", await bad.Content.ReadAsStringAsync());

        var badTime = await _admin.PutAsJsonAsync("/api/settings/mail", new { host = "x", port = 587, dailyEnabled = true, dailyTime = "25:99", weeklyEnabled = false, weeklyTime = "08:00", monthlyEnabled = false, monthlyTime = "08:00" });
        Assert.Equal(HttpStatusCode.BadRequest, badTime.StatusCode);
    }

    [Fact]
    public async Task Only_admin_can_see_or_change_mail_settings()
    {
        var waiter = await factory.LoginAsync(UserRole.Waiter);
        Assert.Equal(HttpStatusCode.Forbidden, (await waiter.GetAsync("/api/settings/mail")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await waiter.GetAsync("/api/system/status")).StatusCode);
    }

    [Fact]
    public async Task Test_mail_goes_to_all_recipients_and_failure_is_explained()
    {
        (await _admin.PutAsJsonAsync("/api/settings/mail", Settings())).EnsureSuccessStatusCode();

        (await _admin.PostAsync("/api/settings/mail/test", null)).EnsureSuccessStatusCode();
        var sent = Assert.Single(factory.Mailer.Messages);
        Assert.Equal(["sahip@example.com", "muhasebe@example.com"], sent.To);

        factory.Mailer.Fail = true;
        var failed = await _admin.PostAsync("/api/settings/mail/test", null);
        Assert.Equal(HttpStatusCode.BadRequest, failed.StatusCode);
        Assert.Contains("sunucu yok", await failed.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Send_now_report_contains_the_days_sales()
    {
        (await _admin.PutAsJsonAsync("/api/settings/mail", Settings())).EnsureSuccessStatusCode();
        var category = await PostAsync<CategoryResponse>("/api/categories", new { name = "Izgara" });
        var product = await PostAsync<ProductResponse>("/api/products", new { name = "Köfte <Özel>", price = 250m, categoryId = category.Id });
        var order = await PostAsync<OrderResponse>("/api/orders", new { channel = "Takeaway" });
        await PostAsync<OrderResponse>($"/api/orders/{order.Id}/items", new { productId = product.Id, quantity = 2 });
        await PostAsync<OrderResponse>($"/api/orders/{order.Id}/payments", new { amount = 500m, method = "Cash" });

        (await _admin.PostAsync("/api/settings/mail/send-report?kind=Daily", null)).EnsureSuccessStatusCode();

        var mail = Assert.Single(factory.Mailer.Messages);
        Assert.Contains("Günlük rapor", mail.Subject);
        Assert.Contains("500,00 ₺", mail.Subject);
        // Ürün adındaki < > işaretleri HTML'e kaçırılır; mail içinde etiket gibi çalışmaz.
        Assert.Contains("&lt;", mail.Html);
        Assert.DoesNotContain("<Özel>", mail.Html);
        Assert.Contains("2 adet", mail.Html);
    }

    [Fact]
    public async Task Due_reports_are_sent_once_and_only_after_the_first_baseline()
    {
        (await _admin.PutAsJsonAsync("/api/settings/mail", Settings())).EnsureSuccessStatusCode();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var mailer = new FakeMailer();
        var ct = CancellationToken.None;

        // İlk çalışma: geçmiş rapor gönderilmez, sadece başlangıç noktası kaydedilir.
        var first = new DateTime(2026, 11, 21, 23, 45, 0);
        Assert.Equal(0, await ReportService.SendDueAsync(db, mailer, first, ct));
        Assert.Empty(mailer.Messages);

        // Aynı gün tekrar bakınca yine bir şey gitmez.
        Assert.Equal(0, await ReportService.SendDueAsync(db, mailer, first.AddMinutes(5), ct));

        // Ertesi akşam 23:30'dan sonra günlük rapor gider, iki kez gitmez.
        var nextEvening = new DateTime(2026, 11, 22, 23, 31, 0);
        Assert.Equal(1, await ReportService.SendDueAsync(db, mailer, nextEvening, ct));
        Assert.Equal(0, await ReportService.SendDueAsync(db, mailer, nextEvening.AddMinutes(1), ct));
        Assert.Contains("Günlük rapor", Assert.Single(mailer.Messages).Subject);

        // Pazartesi 2026-11-23 sabahı haftalık rapor, kasadan önce gönderim hata verirse işaretlenmez.
        mailer.Fail = true;
        var monday = new DateTime(2026, 11, 23, 8, 1, 0);
        await Assert.ThrowsAsync<DomainException>(() => ReportService.SendDueAsync(db, mailer, monday, ct));
        mailer.Fail = false;
        var sent = await ReportService.SendDueAsync(db, mailer, monday, ct);
        Assert.Equal(1, sent);
        Assert.Contains(mailer.Messages, m => m.Subject.Contains("Haftalık rapor"));
    }

    [Fact]
    public async Task System_status_lists_the_checks_with_a_state_each()
    {
        var checks = await _admin.GetFromJsonAsync<List<StatusCheck>>("/api/system/status", OrderFlowTests.Json);
        Assert.NotNull(checks);
        Assert.Equal(CheckState.Ok, checks!.Single(c => c.Id == "database").State);
        Assert.Equal(CheckState.Ok, checks.Single(c => c.Id == "datadir").State);
        Assert.Equal(CheckState.Ok, checks.Single(c => c.Id == "timezone").State);
        // Yazıcı ve yedek ayarlanmamış: hata değil, uyarı.
        Assert.Equal(CheckState.Warning, checks.Single(c => c.Id == "printer").State);
        Assert.Equal(CheckState.Warning, checks.Single(c => c.Id == "backup").State);
        Assert.Contains(checks, c => c.Id == "trendyol"); // kapalıysa uyarı, açıksa durum
    }

    private async Task<StatusCheck> CheckAsync(string id) =>
        (await _admin.GetFromJsonAsync<List<StatusCheck>>("/api/system/status", OrderFlowTests.Json))!.Single(c => c.Id == id);

    private static string Stamp(TimeSpan ago) => DateTime.UtcNow.Subtract(ago).ToString("yyyy-MM-ddTHH:mm:ssZ");

    [Fact]
    public async Task Local_backup_check_only_counts_real_backup_files()
    {
        // Bulut durum dosyası "yeni yedek" gibi görünmemeli.
        await File.WriteAllTextAsync(Path.Combine(factory.BackupDir, ".bulut-durum"), $"ok|{Stamp(TimeSpan.Zero)}");
        Assert.Equal(CheckState.Warning, (await CheckAsync("backup")).State);

        await File.WriteAllTextAsync(Path.Combine(factory.BackupDir, "yedek-2026-11-22_043000.tar.gz"), "x");
        Assert.Equal(CheckState.Ok, (await CheckAsync("backup")).State);

        File.SetLastWriteTimeUtc(Path.Combine(factory.BackupDir, "yedek-2026-11-22_043000.tar.gz"), DateTime.UtcNow.AddDays(-3));
        Assert.Equal(CheckState.Error, (await CheckAsync("backup")).State);
    }

    [Fact]
    public async Task Cloud_backup_check_reports_missing_ok_failed_and_stale()
    {
        Assert.Equal(CheckState.Warning, (await CheckAsync("cloud-backup")).State); // ayarlanmamış

        var file = Path.Combine(factory.BackupDir, ".bulut-durum");
        await File.WriteAllTextAsync(file, $"ok|{Stamp(TimeSpan.FromHours(3))}");
        Assert.Equal(CheckState.Ok, (await CheckAsync("cloud-backup")).State);

        await File.WriteAllTextAsync(file, $"hata|{Stamp(TimeSpan.FromHours(1))}|network unreachable");
        var failed = await CheckAsync("cloud-backup");
        Assert.Equal(CheckState.Error, failed.State);
        Assert.Contains("network unreachable", failed.Detail);

        await File.WriteAllTextAsync(file, $"ok|{Stamp(TimeSpan.FromHours(60))}");
        Assert.Equal(CheckState.Error, (await CheckAsync("cloud-backup")).State); // 36 saatten eski

        await File.WriteAllTextAsync(file, "bozuk");
        Assert.Equal(CheckState.Error, (await CheckAsync("cloud-backup")).State);
    }

    private async Task<T> PostAsync<T>(string url, object body)
    {
        var response = await _admin.PostAsJsonAsync(url, body);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<T>(OrderFlowTests.Json))!;
    }
}
