using System.ComponentModel.DataAnnotations;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Trendyol;

/// <summary>Ayarlar sayfasından gelen Trendyol ayarları. Gizli anahtar boş/null gelirse mevcut anahtar korunur.</summary>
public record TrendyolSettingsRequest(
    bool Enabled,
    [Range(1, long.MaxValue)] long? SupplierId,
    [MaxLength(200)] string? ApiKey,
    [MaxLength(200)] string? ApiSecret,
    [Range(1, long.MaxValue)] long? StoreId,
    [MaxLength(150)] string? AgentEmail,
    bool UseStage,
    bool AutoAccept,
    [Range(5, 90)] int DefaultPrepMinutes,
    bool SyncMenu);

/// <summary>Gizli anahtar ekrana geri gönderilmez; sadece kayıtlı olup olmadığı söylenir.</summary>
public record TrendyolSettingsResponse(
    bool Enabled,
    long? SupplierId,
    string? ApiKey,
    bool HasApiSecret,
    long? StoreId,
    string? AgentEmail,
    bool UseStage,
    bool AutoAccept,
    int DefaultPrepMinutes,
    bool SyncMenu,
    bool IsConfigured);

/// <summary>Sunucunun kullandığı Trendyol ayarları (gizli anahtar dahil).</summary>
public record TrendyolSettings(
    bool Enabled,
    long? SupplierId,
    string? ApiKey,
    string? ApiSecret,
    long? StoreId,
    string? AgentEmail,
    bool UseStage,
    bool AutoAccept,
    int DefaultPrepMinutes,
    bool SyncMenu)
{
    public const string ProdUrl = "https://api.tgoapis.com/integrator/";
    public const string StageUrl = "https://stageapi.tgoapis.com/integrator/";
    public const int DefaultPrep = 25;

    private static readonly Dictionary<string, string> Keys = new()
    {
        [nameof(Enabled)] = "trendyol.enabled",
        [nameof(SupplierId)] = "trendyol.supplierId",
        [nameof(ApiKey)] = "trendyol.apiKey",
        [nameof(ApiSecret)] = "trendyol.apiSecret",
        [nameof(StoreId)] = "trendyol.storeId",
        [nameof(AgentEmail)] = "trendyol.agentEmail",
        [nameof(UseStage)] = "trendyol.useStage",
        [nameof(AutoAccept)] = "trendyol.autoAccept",
        [nameof(DefaultPrepMinutes)] = "trendyol.prepMinutes",
        [nameof(SyncMenu)] = "trendyol.syncMenu",
    };

    public string BaseUrl => UseStage ? StageUrl : ProdUrl;

    /// <summary>Bağlanmak için satıcı numarası, anahtarlar ve işlemi yapanın e-postası gerekir.</summary>
    public bool IsConfigured => SupplierId is > 0
        && !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(ApiSecret)
        && !string.IsNullOrWhiteSpace(AgentEmail);

    public TrendyolSettingsResponse ToResponse() => new(
        Enabled, SupplierId, ApiKey, !string.IsNullOrEmpty(ApiSecret), StoreId, AgentEmail,
        UseStage, AutoAccept, DefaultPrepMinutes, SyncMenu, IsConfigured);

    public static async Task<TrendyolSettings> LoadAsync(AppDbContext db, CancellationToken ct)
    {
        var values = new Dictionary<string, string?>();
        foreach (var (name, key) in Keys)
            values[name] = await SettingsStore.GetAsync(db, key, ct);

        string? Text(string name) => values[name];
        bool Flag(string name) => Text(name) == "true";
        long? Long(string name) => long.TryParse(Text(name), out var n) ? n : null;

        return new TrendyolSettings(
            Flag(nameof(Enabled)),
            Long(nameof(SupplierId)),
            Text(nameof(ApiKey)),
            Text(nameof(ApiSecret)),
            Long(nameof(StoreId)),
            Text(nameof(AgentEmail)),
            Flag(nameof(UseStage)),
            Flag(nameof(AutoAccept)),
            int.TryParse(Text(nameof(DefaultPrepMinutes)), out var prep) && prep is >= 5 and <= 90 ? prep : DefaultPrep,
            Flag(nameof(SyncMenu)));
    }

    public static async Task SaveAsync(AppDbContext db, TrendyolSettingsRequest request, CancellationToken ct)
    {
        if (request.Enabled)
        {
            if (request.SupplierId is not > 0 || string.IsNullOrWhiteSpace(request.ApiKey) || string.IsNullOrWhiteSpace(request.AgentEmail))
                throw new DomainException("Trendyol'u açmak için satıcı numarası, API anahtarı ve e-posta adresi gerekir.");
            var hasSecret = !string.IsNullOrEmpty(request.ApiSecret) || !string.IsNullOrEmpty(await SettingsStore.GetAsync(db, Keys[nameof(ApiSecret)], ct));
            if (!hasSecret)
                throw new DomainException("Trendyol'u açmak için API gizli anahtarı (secret) gerekir.");
        }
        if (!string.IsNullOrWhiteSpace(request.AgentEmail) && !Reporting.MailSettings.IsValidAddress(request.AgentEmail.Trim()))
            throw new DomainException("Geçersiz e-posta adresi.");

        await Set(nameof(Enabled), request.Enabled ? "true" : "false");
        await Set(nameof(SupplierId), request.SupplierId?.ToString());
        await Set(nameof(ApiKey), Clean(request.ApiKey));
        if (!string.IsNullOrEmpty(request.ApiSecret))
            await Set(nameof(ApiSecret), request.ApiSecret.Trim());
        await Set(nameof(StoreId), request.StoreId?.ToString());
        await Set(nameof(AgentEmail), Clean(request.AgentEmail));
        await Set(nameof(UseStage), request.UseStage ? "true" : "false");
        await Set(nameof(AutoAccept), request.AutoAccept ? "true" : "false");
        await Set(nameof(DefaultPrepMinutes), request.DefaultPrepMinutes.ToString());
        await Set(nameof(SyncMenu), request.SyncMenu ? "true" : "false");
        await db.SaveChangesAsync(ct);

        Task Set(string name, string? value) => SettingsStore.SetAsync(db, Keys[name], value, ct);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
