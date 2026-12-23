using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.SiteMenu;

public record SiteMenuItem(string Name, decimal Price, bool Available);

public record SiteMenuCategory(string Category, IReadOnlyList<SiteMenuItem> Items);

/// <summary>Sitenin menu.json dosyası: kategoriler ve satırlar (seçenekli ürünler "Ad - Seçenek" satırlarına açılır).</summary>
public record SiteMenuPayload(DateTime UpdatedAt, IReadOnlyList<SiteMenuCategory> Categories);

/// <summary>Web sitesindeki menünün (pasaetlokantasi.com/menu gibi) programla eş tutulması için ayarlar ve menü çıktısı.</summary>
public static class SiteMenuData
{
    public const string UrlKey = "site.menuUrl";
    public const string SecretKey = "site.menuKey";
    public const string LastSyncKey = "site.lastSync";
    public const string LastErrorKey = "site.lastError";

    public static async Task<Dictionary<string, string?>> LoadAsync(AppDbContext db, CancellationToken ct)
    {
        string[] keys = [UrlKey, SecretKey, LastSyncKey, LastErrorKey];
        return await db.Settings.AsNoTracking().Where(s => keys.Contains(s.Key)).ToDictionaryAsync(s => s.Key, s => s.Value, ct);
    }

    public static async Task SetAsync(AppDbContext db, string key, string? value, CancellationToken ct)
    {
        var setting = await db.Settings.FindAsync([key], ct);
        if (setting is null)
            db.Settings.Add(new Setting { Key = key, Value = value });
        else
            setting.Value = value;
    }

    public static string NewSecret() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));

    /// <summary>
    /// Menüyü sitenin beklediği biçime çevirir. Zorunlu, tek seçimli ilk seçenek grubu (ör. Porsiyon / Dürüm)
    /// sitedeki gibi ayrı satırlara açılır: "Adana Kebap - Dürüm", "Adana Kebap - Porsiyon".
    /// </summary>
    public static async Task<SiteMenuPayload> BuildAsync(AppDbContext db, DateTime now, CancellationToken ct)
    {
        var categories = await db.Categories.AsNoTracking()
            .Include(c => c.Products).ThenInclude(p => p.OptionGroups).ThenInclude(g => g.Options)
            .AsSplitQuery()
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .ToListAsync(ct);

        return new SiteMenuPayload(now, categories
            .Where(c => c.Products.Count > 0)
            .Select(c => new SiteMenuCategory(c.Name, c.Products
                .OrderBy(p => p.SortOrder).ThenBy(p => p.Name)
                .SelectMany(Expand)
                .ToList()))
            .ToList());
    }

    private static IEnumerable<SiteMenuItem> Expand(Product p)
    {
        var variants = p.OptionGroups.OrderBy(g => g.SortOrder).FirstOrDefault(g => g.IsRequired && !g.AllowMultiple && g.Options.Count > 0);
        if (variants is null)
            return [new SiteMenuItem(p.Name, p.Price, p.IsAvailable)];
        return variants.Options.OrderBy(o => o.SortOrder)
            .Select(o => new SiteMenuItem($"{p.Name} - {o.Name}", p.Price + o.PriceDelta, p.IsAvailable));
    }

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
}

/// <summary>Menü değiştiğinde (ürün, fiyat, kategori, seçenek, tükendi) yayılan sinyal; site menüsü gönderimini tetikler.</summary>
public static class MenuChangeSignal
{
    public static event Action? Changed;

    public static void Raise() => Changed?.Invoke();
}
