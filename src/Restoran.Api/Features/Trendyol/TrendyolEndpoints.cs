using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Trendyol;

public record TrendyolStatusResponse(
    bool Enabled, bool Configured, bool UseStage, string? LastOkAt, string? LastError, int PendingCount, int ActiveCount,
    int DefaultPrepMinutes, bool AutoAccept, long? StoreId);

public record TrendyolOrderItem(string Name, int Quantity, decimal UnitPrice, string? Options);

public record TrendyolOrderResponse(
    int OrderId, string PackageId, string? OrderNumber, string? OrderCode, string Status, OrderStatus LocalStatus,
    DateTime ReceivedAt, DateTime? AcceptedAt, int? PreparationMinutes, DateTime? DueAt,
    decimal Total, decimal ExternalTotal, bool TotalMismatch,
    string? CustomerName, string? Phone, string? Address, string? Note,
    string? PaymentType, string? PaymentDetail, bool IsPrepaid, bool IsOwnCourier, bool IsStorePickup, bool PartialCancel,
    IReadOnlyList<TrendyolOrderItem> Items);

public record AcceptRequest([Range(5, 90)] int? PreparationMinutes);
public record RejectRequest(int ReasonId);
public record StoreStatusRequest(bool Open);
public record DeliveryTimeRequest([Range(15, 90)] int Min, [Range(15, 90)] int Max);
public record WorkingHourRequest([Required] string DayOfWeek, [Required] string OpeningTime, [Required] string ClosingTime);
public record WorkingHoursRequest([MinLength(0)] List<WorkingHourRequest> Hours);
public record MapRequest(int ProductId, long? TrendyolProductId, string? TrendyolName);
public record ClaimActionRequest([MinLength(1)] List<string> ClaimItemIds, int? ReasonId = null, [MaxLength(300)] string? Note = null);
public record ReviewAnswerRequest([Required, MaxLength(500)] string Text);

public record ClaimItemResponse(string Id, string Status, string? Reason, string? Note, decimal Price, IReadOnlyList<string> ImageUrls);
public record ClaimResponse(string Id, string? OrderNumber, DateTime? CreatedAt, string? Type, string? RefundType, decimal TotalPrice, IReadOnlyList<ClaimItemResponse> Items);
public record ReviewResponse(
    string ReviewId, DateTime? CreatedAt, decimal? Average, decimal? Flavor, decimal? Service, decimal? Delivery,
    IReadOnlyList<string> Products, string? Comment, string? AnswerText, string? AnswerStatus, string? RejectReason);

/// <summary>Trendyol'da çalışmayan servisler (Uber Eats geçişi) için "kullanılamıyor" yanıtı.</summary>
public record RemoteList<T>(bool Available, IReadOnlyList<T> Items, string? Message);

public record TrendyolHistoryResponse(IReadOnlyList<TrendyolOrderResponse> Orders, bool Truncated);

public static class TrendyolEndpoints
{
    /// <summary>Müşteriye reddedilen iadeler için nedenler (dokümandan).</summary>
    public static readonly Dictionary<int, string> ClaimRejectReasons = new()
    {
        [5000] = "Gönderdiğim ürün yanlış değil",
        [5001] = "Gönderdiğim ürün kusurlu değil",
        [5002] = "Müşteriyle görüşüldü, sorun çözüldü",
        [5003] = "Gönderdiğim ürünlerde eksik yok",
        [5004] = "Satıcı kaynaklı gecikme yok",
        [5005] = "Ürünler müşteriye teslim edildi",
        [5006] = "İletilen görseller veya bilgiler yanlış / yetersiz",
        [5016] = "Fiş müşteriye yeniden gönderildi, iade yapılmayacak",
        [5017] = "Ürün notu eklenmemişti / uygulanabilir değildi",
    };

    public static void MapTrendyolEndpoints(this IEndpointRouteBuilder api)
    {
        var settings = api.MapGroup("/settings/trendyol").WithTags("Trendyol").RequireAuthorization(Policies.Admin);
        settings.MapGet("/", async (AppDbContext db, CancellationToken ct) => TypedResults.Ok((await TrendyolSettings.LoadAsync(db, ct)).ToResponse()));
        settings.MapPut("/", SaveSettings);
        settings.MapPost("/test", TestConnection);

        var g = api.MapGroup("/trendyol").WithTags("Trendyol").RequireAuthorization(Policies.Cashier);
        g.MapGet("/status", GetStatus);
        g.MapGet("/orders", GetOrders);
        g.MapGet("/orders/history", GetHistory);
        g.MapGet("/reject-reasons", () => TypedResults.Ok(TrendyolOrders.RejectReasons.Select(r => new { id = r.Key, name = r.Value })));
        g.MapPost("/sync", Sync);
        g.MapPost("/orders/{id:int}/accept", AcceptOrder);
        g.MapPost("/orders/{id:int}/ready", (int id, AppDbContext db, ITrendyolApiFactory f, TimeProvider c, CancellationToken ct) => Act(db, f, ct, (a, _) => TrendyolOrders.ReadyAsync(db, a, id, Now(c), ct)));
        g.MapPost("/orders/{id:int}/ship", (int id, AppDbContext db, ITrendyolApiFactory f, TimeProvider c, CancellationToken ct) => Act(db, f, ct, (a, _) => TrendyolOrders.ShipAsync(db, a, id, Now(c), ct)));
        g.MapPost("/orders/{id:int}/deliver", (int id, AppDbContext db, ITrendyolApiFactory f, TimeProvider c, CancellationToken ct) => Act(db, f, ct, (a, _) => TrendyolOrders.DeliverAsync(db, a, id, Now(c), ct)));
        g.MapPost("/orders/{id:int}/reject", (int id, RejectRequest r, AppDbContext db, ITrendyolApiFactory f, TimeProvider c, CancellationToken ct) => Act(db, f, ct, (a, _) => TrendyolOrders.RejectAsync(db, a, id, r.ReasonId, Now(c), ct)));

        g.MapGet("/restaurant", GetRestaurant);
        g.MapPut("/restaurant/status", SetStoreStatus);
        g.MapPut("/restaurant/delivery-time", SetDeliveryTime);
        g.MapPut("/restaurant/working-hours", SetWorkingHours).RequireAuthorization(Policies.Admin);

        var menu = g.MapGroup("/menu").RequireAuthorization(Policies.Admin);
        menu.MapGet("/", GetMenu);
        menu.MapPost("/auto-match", AutoMatch);
        menu.MapPut("/map", SetMap);
        menu.MapPost("/sync-availability", SyncAvailability);
        menu.MapPost("/push-prices", PushPrices);
        menu.MapGet("/batch/{batchId}", GetBatch);

        g.MapGet("/claims", GetClaims);
        g.MapGet("/claim-reject-reasons", () => TypedResults.Ok(ClaimRejectReasons.Select(r => new { id = r.Key, name = r.Value })));
        g.MapPost("/claims/{id}/accept", AcceptClaim);
        g.MapPost("/claims/{id}/reject", RejectClaim);

        g.MapGet("/reviews", GetReviews);
        g.MapPost("/reviews/{reviewId}/answer", AnswerReview);
    }

    private static DateTime Now(TimeProvider clock) => clock.GetUtcNow().UtcDateTime;

    // ------------------------------------------------------------------ ayarlar
    private static async Task<Ok<TrendyolSettingsResponse>> SaveSettings(TrendyolSettingsRequest request, AppDbContext db, CancellationToken ct)
    {
        await TrendyolSettings.SaveAsync(db, request, ct);
        return TypedResults.Ok((await TrendyolSettings.LoadAsync(db, ct)).ToResponse());
    }

    /// <summary>Bağlantıyı dener ve restoranları listeler (restoran seçimi için). Ekrandaki son ayarlarla denenebilmesi için önce kaydedilir.</summary>
    private static async Task<Ok<IReadOnlyList<TrendyolStore>>> TestConnection(AppDbContext db, ITrendyolApiFactory factory, CancellationToken ct)
    {
        var (api, _) = await factory.CreateAsync(db, ct);
        return TypedResults.Ok(await api.GetStoresAsync(ct));
    }

    // ------------------------------------------------------------------ durum, sipariş
    private static async Task<Ok<TrendyolStatusResponse>> GetStatus(AppDbContext db, CancellationToken ct)
    {
        var cfg = await TrendyolSettings.LoadAsync(db, ct);
        var lastOk = await SettingsStore.GetAsync(db, TrendyolWorker.LastOkKey, ct);
        var lastError = await SettingsStore.GetAsync(db, TrendyolWorker.LastErrorKey, ct);
        var open = db.Orders.Where(o => o.Status == OrderStatus.Open && o.External != null && o.External.Source == ExternalOrder.Trendyol);
        return TypedResults.Ok(new TrendyolStatusResponse(
            cfg.Enabled, cfg.IsConfigured, cfg.UseStage, lastOk,
            lastError is null ? null : lastError.Split('|', 2).Last(),
            await open.CountAsync(o => o.External!.Status == "Created", ct),
            await open.CountAsync(ct),
            cfg.DefaultPrepMinutes, cfg.AutoAccept, cfg.StoreId));
    }

    /// <summary>Açık Trendyol siparişleri ile son 24 saatte kapananlar.</summary>
    private static async Task<Ok<List<TrendyolOrderResponse>>> GetOrders(AppDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var since = Now(clock).AddHours(-24);
        var orders = await TrendyolOrders.Query(db).AsNoTracking()
            .Where(o => o.External != null && o.External.Source == ExternalOrder.Trendyol
                        && (o.Status == OrderStatus.Open || o.External.ReceivedAt >= since))
            .OrderByDescending(o => o.External!.ReceivedAt)
            .Take(150)
            .ToListAsync(ct);
        return TypedResults.Ok(orders.Select(ToResponse).ToList());
    }

    /// <summary>Geçmiş siparişler: [from, to] günleri arasında (Türkiye saati) gelenler, en yeni önce. En fazla 1 yıl, 1000 sipariş.</summary>
    private static async Task<Results<Ok<TrendyolHistoryResponse>, ValidationProblem>> GetHistory(
        DateOnly from, DateOnly to, AppDbContext db, CancellationToken ct)
    {
        if (to < from || to.DayNumber - from.DayNumber > 366)
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["to"] = ["Tarih aralığı geçersiz (en fazla 1 yıl)."] });

        var start = TimeZoneInfo.ConvertTimeToUtc(from.ToDateTime(TimeOnly.MinValue), LocalTime.Zone);
        var end = TimeZoneInfo.ConvertTimeToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue), LocalTime.Zone);
        const int max = 1000;
        var orders = await TrendyolOrders.Query(db).AsNoTracking()
            .Where(o => o.External != null && o.External.Source == ExternalOrder.Trendyol
                        && o.External.ReceivedAt >= start && o.External.ReceivedAt < end)
            .OrderByDescending(o => o.External!.ReceivedAt)
            .Take(max + 1)
            .ToListAsync(ct);
        var rows = orders.Take(max).Select(ToResponse).ToList();
        return TypedResults.Ok(new TrendyolHistoryResponse(rows, orders.Count > max));
    }

    private static TrendyolOrderResponse ToResponse(Order o)
    {
        var e = o.External!;
        return new TrendyolOrderResponse(
            o.Id, e.PackageId, e.OrderNumber, e.OrderCode, e.Status, o.Status, e.ReceivedAt, e.AcceptedAt, e.PreparationMinutes,
            e.AcceptedAt is { } a && e.PreparationMinutes is { } m ? a.AddMinutes(m) : null,
            o.Total, e.ExternalTotal, e.ExternalTotal > 0 && Math.Abs(e.ExternalTotal - o.Total) > 0.01m,
            e.CustomerName, e.CustomerPhone, e.Address, e.CustomerNote, e.PaymentType, e.PaymentDetail,
            e.IsPrepaid, e.IsOwnCourier, e.IsStorePickup, e.PartialCancel,
            o.Items.Where(i => !i.IsCancelled).Select(i => new TrendyolOrderItem(i.ProductName, i.Quantity, i.UnitPrice, i.Options)).ToList());
    }

    private static async Task<Ok<SyncResult>> Sync(AppDbContext db, ITrendyolApiFactory factory, TimeProvider clock, CancellationToken ct)
    {
        var (api, cfg) = await factory.CreateAsync(db, ct);
        return TypedResults.Ok(await TrendyolOrders.SyncAsync(db, api, cfg, Now(clock), ct));
    }

    private static async Task<Ok<AcceptResponse>> AcceptOrder(
        int id, AcceptRequest request, AppDbContext db, ITrendyolApiFactory factory, TimeProvider clock, CancellationToken ct)
    {
        var (api, cfg) = await factory.CreateAsync(db, ct);
        var warning = await TrendyolOrders.AcceptAsync(db, api, id, request.PreparationMinutes ?? cfg.DefaultPrepMinutes, Now(clock), ct);
        return TypedResults.Ok(new AcceptResponse(warning));
    }

    public record AcceptResponse(string? KitchenWarning);

    private static async Task<NoContent> Act(AppDbContext db, ITrendyolApiFactory factory, CancellationToken ct, Func<ITrendyolApi, TrendyolSettings, Task> action)
    {
        var (api, cfg) = await factory.CreateAsync(db, ct);
        await action(api, cfg);
        return TypedResults.NoContent();
    }

    // ------------------------------------------------------------------ restoran
    private static long RequireStore(TrendyolSettings cfg) =>
        cfg.StoreId ?? throw new DomainException("Restoran seçilmemiş. Ayarlar → Trendyol'da \"Bağlantıyı dene\" ile restoranınızı seçin.");

    private static async Task<Ok<TrendyolStore>> GetRestaurant(AppDbContext db, ITrendyolApiFactory factory, CancellationToken ct)
    {
        var (api, cfg) = await factory.CreateAsync(db, ct);
        var storeId = RequireStore(cfg);
        var store = (await api.GetStoresAsync(ct)).FirstOrDefault(s => s.Id == storeId)
            ?? throw new DomainException("Seçili restoran Trendyol'da bulunamadı.");
        return TypedResults.Ok(store);
    }

    private static async Task<NoContent> SetStoreStatus(StoreStatusRequest request, AppDbContext db, ITrendyolApiFactory factory, CancellationToken ct) =>
        await Act(db, factory, ct, (api, cfg) => api.SetStoreOpenAsync(RequireStore(cfg), request.Open, ct));

    private static async Task<NoContent> SetDeliveryTime(DeliveryTimeRequest request, AppDbContext db, ITrendyolApiFactory factory, CancellationToken ct)
    {
        TrendyolStores.ValidateDeliveryTime(request.Min, request.Max);
        return await Act(db, factory, ct, (api, cfg) => api.SetDeliveryTimeAsync(RequireStore(cfg), request.Min, request.Max, ct));
    }

    private static async Task<NoContent> SetWorkingHours(WorkingHoursRequest request, AppDbContext db, ITrendyolApiFactory factory, CancellationToken ct)
    {
        var hours = TrendyolStores.NormalizeHours(request.Hours.Select(h => new TrendyolWorkingHour(h.DayOfWeek, h.OpeningTime, h.ClosingTime)));
        return await Act(db, factory, ct, (api, cfg) => api.SetWorkingHoursAsync(RequireStore(cfg), hours, ct));
    }

    // ------------------------------------------------------------------ menü
    public record MenuResponse(IReadOnlyList<MenuMatch> Matches, IReadOnlyList<TrendyolMenuProduct> TrendyolProducts, IReadOnlyList<TrendyolSection> Sections);

    private static async Task<Ok<MenuResponse>> GetMenu(AppDbContext db, ITrendyolApiFactory factory, CancellationToken ct)
    {
        var (api, cfg) = await factory.CreateAsync(db, ct);
        var menu = await api.GetMenuAsync(RequireStore(cfg), ct);
        return TypedResults.Ok(new MenuResponse(await TrendyolMenuSync.MatchesAsync(db, menu, ct), menu.Products, menu.Sections));
    }

    private static async Task<Ok<MenuResponse>> AutoMatch(AppDbContext db, ITrendyolApiFactory factory, CancellationToken ct)
    {
        var (api, cfg) = await factory.CreateAsync(db, ct);
        var menu = await api.GetMenuAsync(RequireStore(cfg), ct);
        await TrendyolMenuSync.AutoMatchAsync(db, menu, ct);
        return TypedResults.Ok(new MenuResponse(await TrendyolMenuSync.MatchesAsync(db, menu, ct), menu.Products, menu.Sections));
    }

    private static async Task<NoContent> SetMap(MapRequest request, AppDbContext db, CancellationToken ct)
    {
        await TrendyolMenuSync.SetMapAsync(db, request.ProductId, request.TrendyolProductId, request.TrendyolName, ct);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<MenuSyncResult>> SyncAvailability(AppDbContext db, ITrendyolApiFactory factory, CancellationToken ct)
    {
        var (api, cfg) = await factory.CreateAsync(db, ct);
        return TypedResults.Ok(await TrendyolMenuSync.SyncAvailabilityAsync(db, api, RequireStore(cfg), ct));
    }

    public record PriceResponse(int Count, string? BatchId);

    private static async Task<Ok<PriceResponse>> PushPrices(AppDbContext db, ITrendyolApiFactory factory, CancellationToken ct)
    {
        var (api, cfg) = await factory.CreateAsync(db, ct);
        var (count, batch) = await TrendyolMenuSync.PushPricesAsync(db, api, RequireStore(cfg), ct);
        return TypedResults.Ok(new PriceResponse(count, batch));
    }

    private static async Task<Ok<JsonElement>> GetBatch(string batchId, AppDbContext db, ITrendyolApiFactory factory, CancellationToken ct)
    {
        var (api, _) = await factory.CreateAsync(db, ct);
        return TypedResults.Ok(await api.GetBatchResultAsync(batchId, ct));
    }

    // ------------------------------------------------------------------ iade
    private static async Task<Ok<RemoteList<ClaimResponse>>> GetClaims(AppDbContext db, ITrendyolApiFactory factory, CancellationToken ct)
    {
        var (api, cfg) = await factory.CreateAsync(db, ct);
        try
        {
            var json = await api.GetClaimsAsync(cfg.StoreId, ["WaitingInAction", "Unresolved"], 0, 50, ct);
            return TypedResults.Ok(new RemoteList<ClaimResponse>(true, TrendyolParser.Array(json, "content").Select(ParseClaim).ToList(), null));
        }
        catch (TrendyolException e) when (e.EndpointUnavailable)
        {
            return TypedResults.Ok(new RemoteList<ClaimResponse>(false, [], "İade servisi bu restoran için kullanılamıyor."));
        }
    }

    private static ClaimResponse ParseClaim(JsonElement c) => new(
        TrendyolParser.Str(c, "id") ?? "",
        TrendyolParser.Str(c, "orderNumber"),
        TrendyolParser.Long(c, "createdDate") is { } ms ? DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime : null,
        TrendyolParser.Str(c, "type"),
        TrendyolParser.Str(c, "sellerRefundType"),
        TrendyolParser.Dec(c, "totalPrice") ?? 0,
        TrendyolParser.Array(c, "claimItems").Select(i => new ClaimItemResponse(
            TrendyolParser.Str(i, "id") ?? "",
            TrendyolParser.Str(i, "status") ?? "",
            TrendyolParser.Prop(i, "customerClaimItemReason") is { } r ? TrendyolParser.Str(r, "name") : null,
            TrendyolParser.Str(i, "note"),
            TrendyolParser.Dec(i, "price") ?? 0,
            TrendyolParser.Array(i, "imageUrls").Select(u => u.GetString()).OfType<string>().ToList())).ToList());

    private static async Task<NoContent> AcceptClaim(string id, ClaimActionRequest request, AppDbContext db, ITrendyolApiFactory factory, CancellationToken ct) =>
        await Act(db, factory, ct, (api, _) => api.AcceptClaimAsync(id, request.ClaimItemIds, ct));

    private static async Task<NoContent> RejectClaim(string id, ClaimActionRequest request, AppDbContext db, ITrendyolApiFactory factory, CancellationToken ct)
    {
        if (request.ReasonId is not { } reason || !ClaimRejectReasons.ContainsKey(reason))
            throw new DomainException("Reddetmek için geçerli bir neden seçin.");
        return await Act(db, factory, ct, (api, _) => api.RejectClaimAsync(id, request.ClaimItemIds, reason, request.Note, ct));
    }

    // ------------------------------------------------------------------ yorum
    private static async Task<Ok<RemoteList<ReviewResponse>>> GetReviews(AppDbContext db, ITrendyolApiFactory factory, CancellationToken ct)
    {
        var (api, cfg) = await factory.CreateAsync(db, ct);
        try
        {
            var json = await api.GetReviewsAsync(RequireStore(cfg), 0, 30, null, ct);
            var items = (json.ValueKind == JsonValueKind.Array ? json.EnumerateArray() : TrendyolParser.Array(json, "content").Concat(TrendyolParser.Array(json, "reviews"))).Select(ParseReview).ToList();
            return TypedResults.Ok(new RemoteList<ReviewResponse>(true, items, null));
        }
        catch (TrendyolException e) when (e.EndpointUnavailable)
        {
            // Uber Eats'e geçen restoranlarda yorum servisleri kapanır (403 / 404).
            return TypedResults.Ok(new RemoteList<ReviewResponse>(false, [], "Yorum servisi bu restoran için kullanılamıyor (Uber Eats geçişi)."));
        }
    }

    private static ReviewResponse ParseReview(JsonElement r)
    {
        var rating = TrendyolParser.Prop(r, "rating") ?? default;
        var comment = TrendyolParser.Prop(r, "comment") ?? default;
        var answer = TrendyolParser.Prop(comment, "restaurantAnswer") ?? default;
        return new ReviewResponse(
            TrendyolParser.Str(r, "reviewId") ?? "",
            TrendyolParser.Long(r, "createdDate") is { } ms ? DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime : null,
            TrendyolParser.Dec(rating, "average"), TrendyolParser.Dec(rating, "flavorScore"),
            TrendyolParser.Dec(rating, "serviceScore"), TrendyolParser.Dec(rating, "deliveryScore"),
            TrendyolParser.Array(r, "products").Select(p => TrendyolParser.Str(p, "name")).OfType<string>().ToList(),
            TrendyolParser.Str(comment, "text"),
            TrendyolParser.Str(answer, "text"),
            TrendyolParser.Str(answer, "status"),
            TrendyolParser.Prop(answer, "rejectedReason") is { } rr ? TrendyolParser.Str(rr, "reason") : null);
    }

    private static async Task<NoContent> AnswerReview(string reviewId, ReviewAnswerRequest request, AppDbContext db, ITrendyolApiFactory factory, CancellationToken ct) =>
        await Act(db, factory, ct, (api, cfg) => api.AnswerReviewAsync(RequireStore(cfg), reviewId, request.Text.Trim(), ct));
}
