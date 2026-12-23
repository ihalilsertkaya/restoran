using System.ComponentModel.DataAnnotations;
using System.Text;
using Microsoft.AspNetCore.Http.HttpResults;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;
using Restoran.Api.Features.Printing;

namespace Restoran.Api.Features.SiteMenu;

public record SiteMenuSettingsRequest([MaxLength(300)] string? Url);

public record SiteMenuKey(string Key);

public record SiteMenuStatus(string? Url, bool HasKey, DateTime? LastSync, string? LastError);

/// <summary>Ayarlar → Site menüsü (yalnızca yönetici).</summary>
public static class SiteMenuEndpoints
{
    public static void MapSiteMenuEndpoints(this IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/settings/site-menu").WithTags("Site menüsü").RequireAuthorization(Policies.Admin);
        group.MapGet("/", async (AppDbContext db, CancellationToken ct) => TypedResults.Ok(await StatusAsync(db, ct)));
        group.MapPut("/", Save);
        group.MapPost("/publish", Publish);
        group.MapGet("/preview", async (AppDbContext db, TimeProvider clock, CancellationToken ct) =>
            TypedResults.Ok(await SiteMenuData.BuildAsync(db, clock.GetUtcNow().UtcDateTime, ct)));
        group.MapGet("/key", GetKey);
        group.MapPost("/renew-key", RenewKey);
        group.MapGet("/files/guncelle.php", DownloadPhp);
        group.MapGet("/files/index.html", async (AppDbContext db, CancellationToken ct) =>
            TypedResults.File(Encoding.UTF8.GetBytes(SiteFiles.MenuPage((await PrintSettings.LoadAsync(db, ct)).RestaurantName)),
                "text/html; charset=utf-8", "index.html"));
        group.MapGet("/files/menu.js", async (AppDbContext db, TimeProvider clock, CancellationToken ct) =>
            TypedResults.File(Encoding.UTF8.GetBytes(SiteFiles.MenuJs(await SiteMenuData.BuildAsync(db, clock.GetUtcNow().UtcDateTime, ct))),
                "text/javascript; charset=utf-8", "menu.js"));
    }

    private static async Task<SiteMenuStatus> StatusAsync(AppDbContext db, CancellationToken ct)
    {
        var s = await SiteMenuData.LoadAsync(db, ct);
        return new SiteMenuStatus(
            s.GetValueOrDefault(SiteMenuData.UrlKey),
            !string.IsNullOrEmpty(s.GetValueOrDefault(SiteMenuData.SecretKey)),
            DateTime.TryParse(s.GetValueOrDefault(SiteMenuData.LastSyncKey), null, global::System.Globalization.DateTimeStyles.RoundtripKind, out var at) ? at : null,
            s.GetValueOrDefault(SiteMenuData.LastErrorKey));
    }

    private static async Task<Ok<SiteMenuStatus>> Save(SiteMenuSettingsRequest request, AppDbContext db, CancellationToken ct)
    {
        var url = string.IsNullOrWhiteSpace(request.Url) ? null : request.Url.Trim();
        if (url is not null && !(Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http"))
            throw new DomainException("Adres https:// ile başlamalı (ör. https://pasaetlokantasi.com/menu/guncelle.php).");
        await SiteMenuData.SetAsync(db, SiteMenuData.UrlKey, url, ct);
        await SiteMenuData.SetAsync(db, SiteMenuData.LastErrorKey, null, ct);
        await db.SaveChangesAsync(ct);
        MenuChangeSignal.Raise();
        return TypedResults.Ok(await StatusAsync(db, ct));
    }

    private static async Task<Ok<SiteMenuStatus>> Publish(AppDbContext db, SiteMenuPublisher publisher, CancellationToken ct)
    {
        var result = await publisher.PublishAsync(ct);
        if (result is null)
            throw new DomainException("Önce site adresini kaydedin ve guncelle.php dosyasını indirip siteye yükleyin.");
        return TypedResults.Ok(await StatusAsync(db, ct));
    }

    /// <summary>Anahtar yoksa oluşturur (ilk dosya indirmede ya da anahtar ilk görüntülendiğinde).</summary>
    private static async Task<string> EnsureSecretAsync(AppDbContext db, CancellationToken ct)
    {
        var secret = (await SiteMenuData.LoadAsync(db, ct)).GetValueOrDefault(SiteMenuData.SecretKey);
        if (!string.IsNullOrEmpty(secret))
            return secret;
        secret = SiteMenuData.NewSecret();
        await SiteMenuData.SetAsync(db, SiteMenuData.SecretKey, secret, ct);
        await db.SaveChangesAsync(ct);
        return secret;
    }

    /// <summary>guncelle.php elle düzenlenecekse anahtar buradan kopyalanır.</summary>
    private static async Task<Ok<SiteMenuKey>> GetKey(AppDbContext db, CancellationToken ct) =>
        TypedResults.Ok(new SiteMenuKey(await EnsureSecretAsync(db, ct)));

    /// <summary>
    /// Yeni anahtar: eski guncelle.php artık kabul etmez (anahtar sızdıysa ya da site değiştiyse).
    /// Yeni guncelle.php indirilip siteye yüklenene kadar gönderim durur.
    /// </summary>
    private static async Task<Ok<SiteMenuStatus>> RenewKey(AppDbContext db, CancellationToken ct)
    {
        await SiteMenuData.SetAsync(db, SiteMenuData.SecretKey, SiteMenuData.NewSecret(), ct);
        await SiteMenuData.SetAsync(db, SiteMenuData.LastSyncKey, null, ct);
        await SiteMenuData.SetAsync(db, SiteMenuData.LastErrorKey, "Anahtar yenilendi: yeni guncelle.php dosyasını indirip siteye yükleyin, sonra \"Şimdi gönder\"e basın.", ct);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(await StatusAsync(db, ct));
    }

    private static async Task<FileContentHttpResult> DownloadPhp(AppDbContext db, CancellationToken ct) =>
        TypedResults.File(Encoding.UTF8.GetBytes(SiteFiles.UpdatePhp(await EnsureSecretAsync(db, ct))), "application/x-httpd-php", "guncelle.php");
}
