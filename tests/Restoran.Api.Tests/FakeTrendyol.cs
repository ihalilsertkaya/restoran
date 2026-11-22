using System.Text.Json;
using Restoran.Api.Data;
using Restoran.Api.Domain;
using Restoran.Api.Features.Trendyol;

namespace Restoran.Api.Tests;

/// <summary>Test için sahte Trendyol: bellekteki paketleri döndürür, yapılan çağrıları kaydeder, istenirse hata verir.</summary>
public sealed class FakeTrendyolApi : ITrendyolApi
{
    public List<TrendyolPackage> Packages { get; } = [];
    public List<string> Calls { get; } = [];
    public Exception? Fail { get; set; }
    public TrendyolMenu Menu { get; set; } = new([], []);
    public JsonElement Claims { get; set; } = Parse("""{"content":[]}""");
    public JsonElement Reviews { get; set; } = Parse("""{"content":[]}""");
    public Exception? ReviewsError { get; set; }
    public List<TrendyolStore> Stores { get; } = [];

    public void Reset()
    {
        Packages.Clear(); Calls.Clear(); Fail = null; Menu = new([], []); Stores.Clear(); ReviewsError = null;
        Claims = Parse("""{"content":[]}"""); Reviews = Parse("""{"content":[]}""");
    }

    public static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement.Clone();

    /// <summary>Örnek paket: her satır için adet kadar kalem kimliği üretir.</summary>
    public static TrendyolPackage Pack(
        string id, string status = "Created", bool prepaid = true, string? paymentDetail = null, bool ownCourier = true,
        bool storePickup = false, params (string Name, int Qty, decimal Price, string? Options)[] lines)
    {
        if (lines.Length == 0) lines = [("Adana Kebap", 2, 380m, "Yarım, +Peynir")];
        var tLines = lines.Select((l, i) => new TrendyolLine(l.Name, l.Qty, l.Price, l.Options, 1000 + i,
            Enumerable.Range(0, l.Qty).Select(n => $"{id}-{i}-{n}").ToList())).ToList();
        return new TrendyolPackage(id, $"N{id[..Math.Min(6, id.Length)]}", "1E1", status, tLines.Sum(l => l.UnitPrice * l.Quantity),
            "Ayşe Y.", "5551112233", "Moda Cd. 5, Kadıköy", "zil bozuk",
            prepaid ? "PAY_WITH_CARD" : "PAY_WITH_ON_DELIVERY", paymentDetail, storePickup, ownCourier, null,
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, false, tLines, tLines.SelectMany(l => l.ItemIds).ToList(), "{}");
    }

    public Task<IReadOnlyList<TrendyolStore>> GetStoresAsync(CancellationToken ct) { Check(); return Task.FromResult<IReadOnlyList<TrendyolStore>>(Stores); }

    public Task<TrendyolPage> GetPackagesAsync(long? storeId, IReadOnlyList<string>? statuses, long? from, long? to, int page, int size, CancellationToken ct)
    {
        Check();
        var q = Packages.AsEnumerable();
        if (statuses is { Count: > 0 }) q = q.Where(p => statuses.Contains(p.Status));
        if (from is not null) q = q.Where(p => p.Modified is null || p.Modified.Value.ToUnixTimeMilliseconds() >= from);
        var all = q.ToList();
        return Task.FromResult(new TrendyolPage(all.Skip(page * size).Take(size).ToList(), Math.Max(1, (int)Math.Ceiling(all.Count / (double)size))));
    }

    public Task AcceptAsync(string id, int minutes, CancellationToken ct) => Log($"accept:{id}:{minutes}");
    public Task ReadyAsync(string id, long ms, CancellationToken ct) => Log($"ready:{id}");
    public Task ShipAsync(string id, long ms, CancellationToken ct) => Log($"ship:{id}");
    public Task DeliverAsync(string id, long ms, CancellationToken ct) => Log($"deliver:{id}");
    public Task RejectAsync(string id, IReadOnlyList<string> items, int reason, CancellationToken ct) => Log($"reject:{id}:{reason}:{string.Join('+', items)}");

    public Task SetStoreOpenAsync(long storeId, bool open, CancellationToken ct) => Log($"open:{storeId}:{open}");
    public Task SetWorkingHoursAsync(long storeId, IReadOnlyList<TrendyolWorkingHour> hours, CancellationToken ct) =>
        Log($"hours:{storeId}:{string.Join(';', hours.Select(h => $"{h.DayOfWeek} {h.OpeningTime}-{h.ClosingTime}"))}");
    public Task SetDeliveryTimeAsync(long storeId, int min, int max, CancellationToken ct) => Log($"delivery:{storeId}:{min}-{max}");

    public Task<TrendyolMenu> GetMenuAsync(long storeId, CancellationToken ct) { Check(); return Task.FromResult(Menu); }

    public Task SetProductActiveAsync(long storeId, long productId, bool active, CancellationToken ct)
    {
        Menu = Menu with { Products = Menu.Products.Select(p => p.Id == productId ? p with { Active = active } : p).ToList() };
        return Log($"product:{productId}:{(active ? "ACTIVE" : "PASSIVE")}");
    }

    public Task SetSectionActiveAsync(long storeId, long sectionId, bool active, CancellationToken ct) => Log($"section:{sectionId}:{active}");

    public Task<string?> UpdatePricesAsync(long? storeId, IReadOnlyList<TrendyolPriceChange> changes, CancellationToken ct)
    {
        Check();
        Calls.Add($"price:{string.Join(';', changes.Select(c => $"{c.ProductId}={c.SellingPrice}"))}");
        return Task.FromResult<string?>("batch-1");
    }

    public Task<JsonElement> GetBatchResultAsync(string batchId, CancellationToken ct) { Check(); return Task.FromResult(Parse("""{"status":"COMPLETED","items":[]}""")); }

    public Task<JsonElement> GetClaimsAsync(long? storeId, IReadOnlyList<string>? statuses, int page, int size, CancellationToken ct) { Check(); return Task.FromResult(Claims); }
    public Task AcceptClaimAsync(string claimId, IReadOnlyList<string> items, CancellationToken ct) => Log($"claim-accept:{claimId}:{string.Join('+', items)}");
    public Task RejectClaimAsync(string claimId, IReadOnlyList<string> items, int reason, string? note, CancellationToken ct) => Log($"claim-reject:{claimId}:{reason}:{string.Join('+', items)}");

    public Task<JsonElement> GetReviewsAsync(long storeId, int page, int size, bool? hasAnswer, CancellationToken ct)
    {
        if (ReviewsError is not null) throw ReviewsError;
        Check();
        return Task.FromResult(Reviews);
    }

    public Task AnswerReviewAsync(long storeId, string reviewId, string text, CancellationToken ct) => Log($"answer:{reviewId}:{text}");

    private Task Log(string call) { Check(); Calls.Add(call); return Task.CompletedTask; }
    private void Check() { if (Fail is not null) throw Fail; }
}

public sealed class FakeTrendyolFactory(FakeTrendyolApi api) : ITrendyolApiFactory
{
    public async Task<(ITrendyolApi Api, TrendyolSettings Settings)> CreateAsync(AppDbContext db, CancellationToken ct)
    {
        var settings = await TrendyolSettings.LoadAsync(db, ct);
        if (!settings.IsConfigured)
            throw new DomainException("Trendyol ayarları eksik.");
        return (api, settings);
    }
}
