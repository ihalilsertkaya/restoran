using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Trendyol;

/// <summary>Restoran (açık/kapalı, çalışma saatleri, teslimat süresi) kuralları.</summary>
public static class TrendyolStores
{
    private static readonly string[] Days = ["MONDAY", "TUESDAY", "WEDNESDAY", "THURSDAY", "FRIDAY", "SATURDAY", "SUNDAY"];

    /// <summary>Teslimat süresi (sadece kendi kuryesiyle teslim edenler): 5'in katları, en çok 20-90, en az 15-85.</summary>
    public static void ValidateDeliveryTime(int min, int max)
    {
        if (min % 5 != 0 || max % 5 != 0)
            throw new DomainException("Teslimat süreleri 5'in katı olmalı (ör. 30 - 40).");
        if (max is < 20 or > 90)
            throw new DomainException("En uzun teslimat süresi 20 ile 90 dakika arasında olmalı.");
        if (min is < 15 or > 85)
            throw new DomainException("En kısa teslimat süresi 15 ile 85 dakika arasında olmalı.");
        if (min >= max)
            throw new DomainException("En kısa süre, en uzun süreden küçük olmalı.");
    }

    /// <summary>
    /// Çalışma saatlerini Trendyol biçimine çevirir. Gece yarısını geçen aralık (ör. Cumartesi 11:00-02:30)
    /// iki kayda bölünür: Cumartesi 11:00-23:59 ve Pazar 00:00-02:30.
    /// </summary>
    public static IReadOnlyList<TrendyolWorkingHour> NormalizeHours(IEnumerable<TrendyolWorkingHour> hours)
    {
        var result = new List<TrendyolWorkingHour>();
        foreach (var h in hours)
        {
            var day = h.DayOfWeek.Trim().ToUpperInvariant();
            var index = Array.IndexOf(Days, day);
            if (index < 0)
                throw new DomainException($"Geçersiz gün: {h.DayOfWeek}.");
            var open = ParseTime(h.OpeningTime);
            var close = ParseTime(h.ClosingTime);
            if (close > open)
            {
                result.Add(new TrendyolWorkingHour(day, Format(open), Format(close)));
                continue;
            }
            // Gece yarısını geçen aralık
            result.Add(new TrendyolWorkingHour(day, Format(open), "23:59:00"));
            result.Add(new TrendyolWorkingHour(Days[(index + 1) % 7], "00:00:00", Format(close)));
        }
        if (result.Count > 28)
            throw new DomainException("Çok fazla çalışma saati aralığı girildi.");
        return result;
    }

    private static TimeOnly ParseTime(string text) =>
        TimeOnly.TryParse(text, CultureInfo.InvariantCulture, out var t) ? t : throw new DomainException($"Geçersiz saat: {text}. Örnek: 11:00");

    private static string Format(TimeOnly t) => t.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
}

public record MenuMatch(int ProductId, string ProductName, decimal ProductPrice, bool ProductAvailable, long? TrendyolProductId, string? TrendyolName, decimal? TrendyolPrice, bool? TrendyolActive);

public record MenuSyncResult(int Changed);

/// <summary>
/// Menü: Trendyol menüsünü kendisi tutar (API'den ürün oluşturulamaz). Biz bizim ürünlerimizi Trendyol ürünleriyle eşleştirir,
/// "tükendi" durumunu ve (istenirse) fiyatı Trendyol'a göndeririz.
/// </summary>
public static class TrendyolMenuSync
{
    public static string Normalize(string text) =>
        string.Join(' ', text.ToLower(CultureInfo.GetCultureInfo("tr-TR")).Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Eşleşmemiş ürünleri adına göre otomatik eşler (adı tek ve aynı olanlar). Eklenen eşleşme sayısını döndürür.</summary>
    public static async Task<int> AutoMatchAsync(AppDbContext db, TrendyolMenu menu, CancellationToken ct)
    {
        var mapped = await db.TrendyolProductMaps.ToListAsync(ct);
        var usedProducts = mapped.Select(m => m.ProductId).ToHashSet();
        var usedTrendyol = mapped.Select(m => m.TrendyolProductId).ToHashSet();
        var byName = menu.Products.Where(p => !usedTrendyol.Contains(p.Id)).GroupBy(p => Normalize(p.Name)).Where(g => g.Count() == 1)
            .ToDictionary(g => g.Key, g => g.Single());

        var added = 0;
        foreach (var product in await db.Products.Where(p => !usedProducts.Contains(p.Id)).ToListAsync(ct))
        {
            if (byName.TryGetValue(Normalize(product.Name), out var match) && usedTrendyol.Add(match.Id))
            {
                db.TrendyolProductMaps.Add(new TrendyolProductMap { ProductId = product.Id, TrendyolProductId = match.Id, TrendyolName = match.Name });
                added++;
            }
        }
        if (added > 0)
            await db.SaveChangesAsync(ct);
        return added;
    }

    public static async Task<List<MenuMatch>> MatchesAsync(AppDbContext db, TrendyolMenu menu, CancellationToken ct)
    {
        var maps = await db.TrendyolProductMaps.ToDictionaryAsync(m => m.ProductId, ct);
        var remote = menu.Products.ToDictionary(p => p.Id);
        return (await db.Products.OrderBy(p => p.Name).ToListAsync(ct)).Select(p =>
        {
            maps.TryGetValue(p.Id, out var map);
            var r = map is not null && remote.TryGetValue(map.TrendyolProductId, out var found) ? found : null;
            return new MenuMatch(p.Id, p.Name, p.Price, p.IsAvailable, map?.TrendyolProductId, r?.Name ?? map?.TrendyolName, r?.Price, r?.Active);
        }).ToList();
    }

    /// <summary>Elle eşleştirme: null = eşleşmeyi kaldır. Bir Trendyol ürünü tek ürüne bağlanır.</summary>
    public static async Task SetMapAsync(AppDbContext db, int productId, long? trendyolProductId, string? trendyolName, CancellationToken ct)
    {
        if (!await db.Products.AnyAsync(p => p.Id == productId, ct))
            throw new DomainException("Ürün bulunamadı.");
        var existing = await db.TrendyolProductMaps.FirstOrDefaultAsync(m => m.ProductId == productId, ct);
        if (trendyolProductId is null)
        {
            if (existing is not null) db.TrendyolProductMaps.Remove(existing);
        }
        else
        {
            var taken = await db.TrendyolProductMaps.FirstOrDefaultAsync(m => m.TrendyolProductId == trendyolProductId && m.ProductId != productId, ct);
            if (taken is not null)
                throw new DomainException("Bu Trendyol ürünü başka bir ürünle zaten eşleşmiş.");
            if (existing is null)
                db.TrendyolProductMaps.Add(new TrendyolProductMap { ProductId = productId, TrendyolProductId = trendyolProductId.Value, TrendyolName = trendyolName });
            else
            {
                existing.TrendyolProductId = trendyolProductId.Value;
                existing.TrendyolName = trendyolName;
            }
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Bizde "tükendi" olan ürünü Trendyol'da kapatır, tekrar satışa açılanı açar. Sadece farkları gönderir.</summary>
    public static async Task<MenuSyncResult> SyncAvailabilityAsync(AppDbContext db, ITrendyolApi api, long storeId, CancellationToken ct)
    {
        var menu = await api.GetMenuAsync(storeId, ct);
        var remote = menu.Products.ToDictionary(p => p.Id);
        var changed = 0;
        foreach (var (product, map) in await MappedAsync(db, ct))
        {
            if (remote.TryGetValue(map.TrendyolProductId, out var r) && r.Active != product.IsAvailable)
            {
                await api.SetProductActiveAsync(storeId, r.Id, product.IsAvailable, ct);
                changed++;
            }
        }
        return new MenuSyncResult(changed);
    }

    /// <summary>Fiyatı farklı olan eşleşmiş ürünlerin fiyatını Trendyol'a gönderir (tekrarlı aynı istek hata verdiği için sadece değişenler). Toplu işlem numarasını döndürür.</summary>
    public static async Task<(int Count, string? BatchId)> PushPricesAsync(AppDbContext db, ITrendyolApi api, long storeId, CancellationToken ct)
    {
        var menu = await api.GetMenuAsync(storeId, ct);
        var remote = menu.Products.ToDictionary(p => p.Id);
        var changes = (await MappedAsync(db, ct))
            .Where(x => remote.TryGetValue(x.Map.TrendyolProductId, out var r) && r.Price != x.Product.Price)
            .Select(x => new TrendyolPriceChange(x.Map.TrendyolProductId, x.Product.Price))
            .ToList();
        if (changes.Count == 0)
            return (0, null);
        return (changes.Count, await api.UpdatePricesAsync(storeId, changes, ct));
    }

    private static async Task<List<(Product Product, TrendyolProductMap Map)>> MappedAsync(AppDbContext db, CancellationToken ct)
    {
        var maps = await db.TrendyolProductMaps.ToListAsync(ct);
        var products = await db.Products.Where(p => maps.Select(m => m.ProductId).Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        return maps.Where(m => products.ContainsKey(m.ProductId)).Select(m => (products[m.ProductId], m)).ToList();
    }
}
