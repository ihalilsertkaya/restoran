using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using MimeKit;
using Microsoft.EntityFrameworkCore;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Reporting;

public enum ReportKind { Daily, Weekly, Monthly }

/// <summary>Ayarlar sayfasından gelen e-posta ayarları. Şifre boş/null gelirse mevcut şifre korunur.</summary>
public record MailSettingsRequest(
    [MaxLength(100)] string? Host,
    [Range(1, 65535)] int Port,
    [MaxLength(150)] string? User,
    [MaxLength(200)] string? Password,
    [MaxLength(150)] string? FromAddress,
    [MaxLength(60)] string? FromName,
    [MaxLength(1000)] string? Recipients,
    bool DailyEnabled,
    [RegularExpression(MailSettings.TimePattern)] string DailyTime,
    bool WeeklyEnabled,
    [RegularExpression(MailSettings.TimePattern)] string WeeklyTime,
    bool MonthlyEnabled,
    [RegularExpression(MailSettings.TimePattern)] string MonthlyTime);

/// <summary>Şifre ekrana geri gönderilmez; sadece kayıtlı olup olmadığı söylenir.</summary>
public record MailSettingsResponse(
    string? Host,
    int Port,
    string? User,
    bool HasPassword,
    string? FromAddress,
    string? FromName,
    string? Recipients,
    bool DailyEnabled,
    string DailyTime,
    bool WeeklyEnabled,
    string WeeklyTime,
    bool MonthlyEnabled,
    string MonthlyTime,
    bool IsConfigured);

/// <summary>Şifre dahil, sunucunun kullandığı e-posta ayarları.</summary>
public record MailSettings(
    string? Host,
    int Port,
    string? User,
    string? Password,
    string? FromAddress,
    string? FromName,
    string? Recipients,
    bool DailyEnabled,
    string DailyTime,
    bool WeeklyEnabled,
    string WeeklyTime,
    bool MonthlyEnabled,
    string MonthlyTime)
{
    public const string TimePattern = @"^([01]\d|2[0-3]):[0-5]\d$";
    public const int DefaultPort = 587;

    private static readonly Dictionary<string, string> Keys = new()
    {
        [nameof(Host)] = "mail.host",
        [nameof(Port)] = "mail.port",
        [nameof(User)] = "mail.user",
        [nameof(Password)] = "mail.password",
        [nameof(FromAddress)] = "mail.fromAddress",
        [nameof(FromName)] = "mail.fromName",
        [nameof(Recipients)] = "mail.recipients",
        [nameof(DailyEnabled)] = "report.daily.enabled",
        [nameof(DailyTime)] = "report.daily.time",
        [nameof(WeeklyEnabled)] = "report.weekly.enabled",
        [nameof(WeeklyTime)] = "report.weekly.time",
        [nameof(MonthlyEnabled)] = "report.monthly.enabled",
        [nameof(MonthlyTime)] = "report.monthly.time",
    };

    /// <summary>Gönderim için sunucu ve en az bir alıcı gerekir.</summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host) && RecipientList.Count > 0;

    public IReadOnlyList<string> RecipientList => ParseRecipients(Recipients);

    public bool IsEnabled(ReportKind kind) => kind switch
    {
        ReportKind.Daily => DailyEnabled,
        ReportKind.Weekly => WeeklyEnabled,
        _ => MonthlyEnabled,
    };

    public TimeOnly TimeOf(ReportKind kind) => TimeOnly.Parse(kind switch
    {
        ReportKind.Daily => DailyTime,
        ReportKind.Weekly => WeeklyTime,
        _ => MonthlyTime,
    });

    /// <summary>"ad@alanadi.com" biçimi. MimeKit "@"sız metni de kabul ettiği için ayrıca denetlenir.</summary>
    public static bool IsValidAddress(string address) =>
        Regex.IsMatch(address, @"^[^@\s,;<>]+@[^@\s,;<>]+\.[^@\s,;<>]+$") && MailboxAddress.TryParse(address, out _);

    /// <summary>Virgül, noktalı virgül, boşluk veya satır sonuyla ayrılmış adresleri listeler.</summary>
    public static List<string> ParseRecipients(string? text) =>
        Regex.Split(text ?? "", @"[,;\s]+").Where(a => a.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    public MailSettingsResponse ToResponse() => new(
        Host, Port, User, !string.IsNullOrEmpty(Password), FromAddress, FromName, Recipients,
        DailyEnabled, DailyTime, WeeklyEnabled, WeeklyTime, MonthlyEnabled, MonthlyTime, IsConfigured);

    public static async Task<MailSettings> LoadAsync(AppDbContext db, CancellationToken ct)
    {
        var keys = Keys.Values.ToList();
        var values = await db.Settings.Where(s => keys.Contains(s.Key)).ToDictionaryAsync(s => s.Key, s => s.Value, ct);
        string? Text(string name) => values.GetValueOrDefault(Keys[name]);
        bool Flag(string name) => Text(name) == "true";
        string Time(string name, string fallback) => Text(name) is { } t && Regex.IsMatch(t, TimePattern) ? t : fallback;

        return new MailSettings(
            Text(nameof(Host)),
            int.TryParse(Text(nameof(Port)), out var port) ? port : DefaultPort,
            Text(nameof(User)),
            Text(nameof(Password)),
            Text(nameof(FromAddress)),
            Text(nameof(FromName)),
            Text(nameof(Recipients)),
            Flag(nameof(DailyEnabled)),
            Time(nameof(DailyTime), "23:30"),
            Flag(nameof(WeeklyEnabled)),
            Time(nameof(WeeklyTime), "08:00"),
            Flag(nameof(MonthlyEnabled)),
            Time(nameof(MonthlyTime), "08:00"));
    }

    /// <summary>İstekteki ayarları doğrulayıp kaydeder. Şifre boşsa eskisi kalır.</summary>
    public static async Task SaveAsync(AppDbContext db, MailSettingsRequest request, CancellationToken ct)
    {
        foreach (var (label, time) in new[] { ("Günlük", request.DailyTime), ("Haftalık", request.WeeklyTime), ("Aylık", request.MonthlyTime) })
        {
            if (!Regex.IsMatch(time ?? "", TimePattern))
                throw new DomainException($"{label} rapor saati geçersiz: {time}. Örnek: 23:30");
        }
        foreach (var address in ParseRecipients(request.Recipients))
        {
            if (!IsValidAddress(address))
                throw new DomainException($"Geçersiz e-posta adresi: {address}");
        }
        if (!string.IsNullOrWhiteSpace(request.FromAddress) && !IsValidAddress(request.FromAddress.Trim()))
            throw new DomainException($"Geçersiz gönderen adresi: {request.FromAddress}");

        await Set(nameof(Host), Clean(request.Host));
        await Set(nameof(Port), request.Port.ToString());
        await Set(nameof(User), Clean(request.User));
        if (!string.IsNullOrEmpty(request.Password))
            await Set(nameof(Password), request.Password);
        await Set(nameof(FromAddress), Clean(request.FromAddress));
        await Set(nameof(FromName), Clean(request.FromName));
        await Set(nameof(Recipients), string.Join(", ", ParseRecipients(request.Recipients)));
        await Set(nameof(DailyEnabled), request.DailyEnabled ? "true" : "false");
        await Set(nameof(DailyTime), request.DailyTime);
        await Set(nameof(WeeklyEnabled), request.WeeklyEnabled ? "true" : "false");
        await Set(nameof(WeeklyTime), request.WeeklyTime);
        await Set(nameof(MonthlyEnabled), request.MonthlyEnabled ? "true" : "false");
        await Set(nameof(MonthlyTime), request.MonthlyTime);
        await db.SaveChangesAsync(ct);

        async Task Set(string name, string? value)
        {
            var setting = await db.Settings.FindAsync([Keys[name]], ct);
            if (setting is null)
                db.Settings.Add(new Setting { Key = Keys[name], Value = value });
            else
                setting.Value = value;
        }
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
