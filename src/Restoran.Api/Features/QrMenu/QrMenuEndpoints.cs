using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;
using Restoran.Api.Features.Printing;

namespace Restoran.Api.Features.QrMenu;

public record PublicOption(string Name, decimal PriceDelta);

public record PublicOptionGroup(string Name, IReadOnlyList<PublicOption> Options);

public record PublicProduct(int Id, string Name, decimal Price, bool IsAvailable, string? ImageUrl, IReadOnlyList<PublicOptionGroup> OptionGroups);

public record PublicCategory(int Id, string Name, IReadOnlyList<PublicProduct> Products);

public record PublicMenu(string? RestaurantName, IReadOnlyList<PublicCategory> Categories);

public record QrSettings(bool Enabled, [MaxLength(200)] string? BaseUrl);

public record QrSettingsResponse(bool Enabled, string? BaseUrl, IReadOnlyList<string> LanAddresses);

/// <summary>
/// QR menü: müşteri masadaki QR kodu okutunca giriş yapmadan menüyü ve fiyatları görür (sadece görüntüleme).
/// Telefon restoranın Wi-Fi ağında olmalıdır (ya da BaseUrl dışarıdan erişilen bir adres olmalı).
/// </summary>
public static class QrMenuEndpoints
{
    private const string EnabledKey = "qr.enabled";
    private const string BaseUrlKey = "qr.baseUrl";

    public static void MapQrMenuEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGet("/public/menu", PublicMenuAsync).WithTags("QR menü").AllowAnonymous();
        var settings = api.MapGroup("/settings/qr").WithTags("QR menü").RequireAuthorization(Policies.Admin);
        settings.MapGet("/", GetSettings);
        settings.MapPut("/", SaveSettings);
    }

    private static async Task<Results<Ok<PublicMenu>, NotFound>> PublicMenuAsync(AppDbContext db, CancellationToken ct)
    {
        var (enabled, _) = await LoadAsync(db, ct);
        if (!enabled)
            return TypedResults.NotFound();
        var categories = await db.Categories.AsNoTracking()
            .Include(c => c.Products).ThenInclude(p => p.OptionGroups).ThenInclude(g => g.Options)
            .AsSplitQuery()
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .ToListAsync(ct);
        var print = await PrintSettings.LoadAsync(db, ct);
        return TypedResults.Ok(new PublicMenu(
            print.RestaurantName,
            categories
                .Where(c => c.Products.Count > 0)
                .Select(c => new PublicCategory(c.Id, c.Name, c.Products
                    .OrderBy(p => p.SortOrder).ThenBy(p => p.Name)
                    .Select(p => new PublicProduct(p.Id, p.Name, p.Price, p.IsAvailable,
                        p.ImageFile is null ? null : ImageStorage.UrlOf(p.ImageFile),
                        p.OptionGroups.OrderBy(g => g.SortOrder)
                            .Select(g => new PublicOptionGroup(g.Name, g.Options.OrderBy(o => o.SortOrder).Select(o => new PublicOption(o.Name, o.PriceDelta)).ToList()))
                            .ToList()))
                    .ToList()))
                .ToList()));
    }

    private static async Task<Ok<QrSettingsResponse>> GetSettings(AppDbContext db, CancellationToken ct)
    {
        var (enabled, baseUrl) = await LoadAsync(db, ct);
        return TypedResults.Ok(new QrSettingsResponse(enabled, baseUrl, LanAddresses()));
    }

    private static async Task<Ok<QrSettingsResponse>> SaveSettings(QrSettings request, AppDbContext db, CancellationToken ct)
    {
        var baseUrl = string.IsNullOrWhiteSpace(request.BaseUrl) ? null : request.BaseUrl.Trim().TrimEnd('/');
        if (baseUrl is not null && !(Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"))
            throw new DomainException("Adres http:// ya da https:// ile başlamalı.");
        await SetAsync(db, EnabledKey, request.Enabled ? "true" : "false", ct);
        await SetAsync(db, BaseUrlKey, baseUrl, ct);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(new QrSettingsResponse(request.Enabled, baseUrl, LanAddresses()));
    }

    private static async Task<(bool Enabled, string? BaseUrl)> LoadAsync(AppDbContext db, CancellationToken ct)
    {
        var values = await db.Settings.AsNoTracking().Where(s => s.Key == EnabledKey || s.Key == BaseUrlKey).ToDictionaryAsync(s => s.Key, s => s.Value, ct);
        return (values.GetValueOrDefault(EnabledKey) != "false", values.GetValueOrDefault(BaseUrlKey));
    }

    private static async Task SetAsync(AppDbContext db, string key, string? value, CancellationToken ct)
    {
        var setting = await db.Settings.FindAsync([key], ct);
        if (setting is null)
            db.Settings.Add(new Setting { Key = key, Value = value });
        else
            setting.Value = value;
    }

    /// <summary>Bu bilgisayarın yerel ağ adresleri (Wi-Fi / kablo). Tailscale (100.64/10) ve loopback atlanır.</summary>
    private static List<string> LanAddresses() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Select(a => a.Address)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a) && IsPrivateLan(a))
            .Select(a => a.ToString())
            .Distinct()
            .ToList();

    private static bool IsPrivateLan(IPAddress address)
    {
        var b = address.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168);
    }
}
