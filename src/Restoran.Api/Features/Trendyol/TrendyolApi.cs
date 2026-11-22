using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Trendyol;

// ---------------------------------------------------------------------------------------------
// Trendyol Go (Uber Eats) Yemek entegrasyon API'si. Doküman: developers.tgoapps.com
// Yanıtlar JsonElement ile okunur: platform alan ekleyip değiştirebildiği için (Uber Eats geçişi) eksik/yeni
// alanlar uygulamayı bozmaz.
// ---------------------------------------------------------------------------------------------

public record TrendyolLine(string Name, int Quantity, decimal UnitPrice, string? Options, long? ProductId, IReadOnlyList<string> ItemIds);

public record TrendyolPackage(
    string Id, string? OrderNumber, string? OrderCode, string Status, decimal TotalPrice,
    string? CustomerName, string? Phone, string? Address, string? Note,
    string? PaymentType, string? PaymentDetail, bool StorePickup, bool OwnCourier, int? PrepMinutes,
    DateTimeOffset? Created, DateTimeOffset? Modified, bool HasCancelledItems,
    IReadOnlyList<TrendyolLine> Lines, IReadOnlyList<string> AllItemIds, string Raw)
{
    /// <summary>Platformda ödenmiş mi (online kart); değilse kapıda ödeme.</summary>
    public bool IsPrepaid => PaymentType is null || !PaymentType.Contains("ON_DELIVERY", StringComparison.OrdinalIgnoreCase);
}

public record TrendyolPage(IReadOnlyList<TrendyolPackage> Packages, int TotalPages);

public record TrendyolWorkingHour(string DayOfWeek, string OpeningTime, string ClosingTime);

public record TrendyolStore(
    long Id, string Name, string WorkingStatus, string? DeliveryType, int? PrepMinutes,
    string? Phone, string? Address, IReadOnlyList<TrendyolWorkingHour> WorkingHours);

public record TrendyolMenuProduct(long Id, string Name, decimal Price, bool Active);

public record TrendyolSection(long Id, string Name, bool Active, IReadOnlyList<long> ProductIds);

public record TrendyolMenu(IReadOnlyList<TrendyolMenuProduct> Products, IReadOnlyList<TrendyolSection> Sections);

public record TrendyolPriceChange(long ProductId, decimal SellingPrice);

/// <summary>İade ve yorum yanıtları platformdan olduğu gibi (JSON) geçirilir; arayüz savunmacı okur.</summary>
public interface ITrendyolApi
{
    Task<IReadOnlyList<TrendyolStore>> GetStoresAsync(CancellationToken ct);
    Task<TrendyolPage> GetPackagesAsync(long? storeId, IReadOnlyList<string>? statuses, long? modifiedFromMs, long? modifiedToMs, int page, int size, CancellationToken ct);

    Task AcceptAsync(string packageId, int preparationMinutes, CancellationToken ct);
    Task ReadyAsync(string packageId, long actualMs, CancellationToken ct);
    Task ShipAsync(string packageId, long actualMs, CancellationToken ct);
    Task DeliverAsync(string packageId, long actualMs, CancellationToken ct);
    Task RejectAsync(string packageId, IReadOnlyList<string> itemIds, int reasonId, CancellationToken ct);

    Task SetStoreOpenAsync(long storeId, bool open, CancellationToken ct);
    Task SetWorkingHoursAsync(long storeId, IReadOnlyList<TrendyolWorkingHour> hours, CancellationToken ct);
    Task SetDeliveryTimeAsync(long storeId, int min, int max, CancellationToken ct);

    Task<TrendyolMenu> GetMenuAsync(long storeId, CancellationToken ct);
    Task SetProductActiveAsync(long storeId, long productId, bool active, CancellationToken ct);
    Task SetSectionActiveAsync(long storeId, long sectionId, bool active, CancellationToken ct);
    Task<string?> UpdatePricesAsync(long? storeId, IReadOnlyList<TrendyolPriceChange> changes, CancellationToken ct);
    Task<JsonElement> GetBatchResultAsync(string batchRequestId, CancellationToken ct);

    Task<JsonElement> GetClaimsAsync(long? storeId, IReadOnlyList<string>? statuses, int page, int size, CancellationToken ct);
    Task AcceptClaimAsync(string claimId, IReadOnlyList<string> claimItemIds, CancellationToken ct);
    Task RejectClaimAsync(string claimId, IReadOnlyList<string> claimItemIds, int reasonId, string? note, CancellationToken ct);

    Task<JsonElement> GetReviewsAsync(long storeId, int page, int size, bool? hasAnswer, CancellationToken ct);
    Task AnswerReviewAsync(long storeId, string reviewId, string text, CancellationToken ct);
}

/// <summary>Ayarlara göre hazırlanmış bir API istemcisi verir (testlerde sahtesiyle değiştirilir).</summary>
public interface ITrendyolApiFactory
{
    Task<(ITrendyolApi Api, TrendyolSettings Settings)> CreateAsync(Restoran.Api.Data.AppDbContext db, CancellationToken ct);
}

/// <summary>Trendyol hatası: HTTP durumu ve kullanıcıya gösterilecek açıklama.</summary>
public class TrendyolException(int status, string message, bool endpointUnavailable = false) : DomainException(message)
{
    public int Status { get; } = status;

    /// <summary>Uber Eats'e geçmiş restoranlarda kapanan servisler (403 / 404) için.</summary>
    public bool EndpointUnavailable { get; } = endpointUnavailable;
}

/// <summary>BaseUrl: yapılandırmada "Trendyol:BaseUrl" tanımlıysa (yalnızca deneme / sahte sunucu için) Trendyol adresi yerine o kullanılır.</summary>
public class TrendyolApiFactory(IHttpClientFactory httpFactory, IConfiguration configuration) : ITrendyolApiFactory
{
    public async Task<(ITrendyolApi Api, TrendyolSettings Settings)> CreateAsync(Restoran.Api.Data.AppDbContext db, CancellationToken ct)
    {
        var settings = await TrendyolSettings.LoadAsync(db, ct);
        if (!settings.IsConfigured)
            throw new DomainException("Trendyol ayarları eksik. Ayarlar → Trendyol bölümünden satıcı numarası, API anahtarları ve e-posta girin.");
        return (new TrendyolApi(httpFactory.CreateClient("trendyol"), settings, configuration["Trendyol:BaseUrl"]), settings);
    }
}

public class TrendyolApi : ITrendyolApi
{
    public const string AgentName = "SelfIntegration";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(25);
    private readonly HttpClient _http;
    private readonly TrendyolSettings _s;
    private readonly string _supplier;

    public TrendyolApi(HttpClient http, TrendyolSettings settings, string? baseUrlOverride = null)
    {
        _http = http;
        _s = settings;
        _supplier = settings.SupplierId!.Value.ToString();
        _http.BaseAddress = new Uri(string.IsNullOrWhiteSpace(baseUrlOverride) ? settings.BaseUrl : baseUrlOverride);
        _http.Timeout = Timeout;
    }

    // ----- Restoran
    public async Task<IReadOnlyList<TrendyolStore>> GetStoresAsync(CancellationToken ct)
    {
        var stores = new List<TrendyolStore>();
        for (var page = 0; page < 20; page++)
        {
            var json = await SendAsync(HttpMethod.Get, $"store/meal/suppliers/{_supplier}/stores?page={page}&size=50", null, ct);
            stores.AddRange(TrendyolParser.Array(json, "restaurants").Select(TrendyolParser.ParseStore));
            if (page + 1 >= TrendyolParser.Int(json, "totalPages").GetValueOrDefault(1))
                break;
        }
        return stores;
    }

    public Task SetStoreOpenAsync(long storeId, bool open, CancellationToken ct) =>
        SendAsync(HttpMethod.Put, $"store/meal/suppliers/{_supplier}/stores/{storeId}/status", new { status = open ? "OPEN" : "CLOSED" }, ct);

    public Task SetWorkingHoursAsync(long storeId, IReadOnlyList<TrendyolWorkingHour> hours, CancellationToken ct) =>
        SendAsync(HttpMethod.Put, $"store/meal/suppliers/{_supplier}/stores/{storeId}/working-hours",
            new { workingHours = hours.Select(h => new { dayOfWeek = h.DayOfWeek, openingTime = h.OpeningTime, closingTime = h.ClosingTime }) }, ct);

    public Task SetDeliveryTimeAsync(long storeId, int min, int max, CancellationToken ct) =>
        SendAsync(HttpMethod.Put, $"store/meal/suppliers/{_supplier}/stores/{storeId}/average-delivery-time", new { min, max }, ct);

    // ----- Sipariş
    public async Task<TrendyolPage> GetPackagesAsync(
        long? storeId, IReadOnlyList<string>? statuses, long? modifiedFromMs, long? modifiedToMs, int page, int size, CancellationToken ct)
    {
        var query = new List<string> { $"page={page}", $"size={Math.Clamp(size, 1, 50)}" };
        if (storeId is not null) query.Add($"storeId={storeId}");
        if (statuses is { Count: > 0 }) query.Add($"packageStatuses={string.Join(',', statuses)}");
        if (modifiedFromMs is not null) query.Add($"packageModificationStartDate={modifiedFromMs}");
        if (modifiedToMs is not null) query.Add($"packageModificationEndDate={modifiedToMs}");

        var json = await SendAsync(HttpMethod.Get, $"order/meal/suppliers/{_supplier}/packages?{string.Join('&', query)}", null, ct);
        var packages = TrendyolParser.Array(json, "content").Select(TrendyolParser.ParsePackage).ToList();
        return new TrendyolPage(packages, TrendyolParser.Int(json, "totalPages") ?? 1);
    }

    public Task AcceptAsync(string packageId, int preparationMinutes, CancellationToken ct) =>
        SendAsync(HttpMethod.Put, $"order/meal/suppliers/{_supplier}/packages/picked", new { packageId, preparationTime = preparationMinutes }, ct);

    public Task ReadyAsync(string packageId, long actualMs, CancellationToken ct) =>
        SendAsync(HttpMethod.Put, $"order/meal/suppliers/{_supplier}/packages/invoiced", new { packageId, actualDate = actualMs }, ct);

    public Task ShipAsync(string packageId, long actualMs, CancellationToken ct) =>
        SendAsync(HttpMethod.Put, $"order/meal/suppliers/{_supplier}/packages/{packageId}/manual-shipped", new { actualDate = actualMs }, ct);

    public Task DeliverAsync(string packageId, long actualMs, CancellationToken ct) =>
        SendAsync(HttpMethod.Put, $"order/meal/suppliers/{_supplier}/packages/{packageId}/manual-delivered", new { actualDate = actualMs }, ct);

    public Task RejectAsync(string packageId, IReadOnlyList<string> itemIds, int reasonId, CancellationToken ct) =>
        SendAsync(HttpMethod.Put, $"order/meal/suppliers/{_supplier}/packages/unsupplied", new { packageId, itemIdList = itemIds, reasonId }, ct);

    // ----- Menü
    public async Task<TrendyolMenu> GetMenuAsync(long storeId, CancellationToken ct) =>
        TrendyolParser.ParseMenu(await SendAsync(HttpMethod.Get, $"product/meal/suppliers/{_supplier}/stores/{storeId}/products", null, ct));

    public Task SetProductActiveAsync(long storeId, long productId, bool active, CancellationToken ct) =>
        SendAsync(HttpMethod.Put, $"product/meal/suppliers/{_supplier}/stores/{storeId}/products/{productId}/status", new { status = active ? "ACTIVE" : "PASSIVE" }, ct);

    public Task SetSectionActiveAsync(long storeId, long sectionId, bool active, CancellationToken ct) =>
        SendAsync(HttpMethod.Put, $"product/meal/suppliers/{_supplier}/stores/{storeId}/sections/{sectionId}/status", new { status = active ? "ACTIVE" : "PASSIVE" }, ct);

    public async Task<string?> UpdatePricesAsync(long? storeId, IReadOnlyList<TrendyolPriceChange> changes, CancellationToken ct)
    {
        if (changes.Count is < 1 or > 1000)
            throw new DomainException("Fiyat güncellemesi bir istekte en az 1, en fazla 1000 ürün içerebilir.");
        var items = changes.Select(c => storeId is null
            ? (object)new { productId = c.ProductId, sellingPrice = c.SellingPrice }
            : new { restaurantId = storeId, productId = c.ProductId, sellingPrice = c.SellingPrice });
        var json = await SendAsync(HttpMethod.Post, $"product/meal/suppliers/{_supplier}/products/price", new { items }, ct);
        return TrendyolParser.Str(json, "batchRequestId");
    }

    public Task<JsonElement> GetBatchResultAsync(string batchRequestId, CancellationToken ct) =>
        SendAsync(HttpMethod.Get, $"product/meal/suppliers/{_supplier}/batch-requests/{Uri.EscapeDataString(batchRequestId)}", null, ct);

    // ----- İade
    public Task<JsonElement> GetClaimsAsync(long? storeId, IReadOnlyList<string>? statuses, int page, int size, CancellationToken ct)
    {
        var query = new List<string> { $"page={page}", $"size={Math.Clamp(size, 1, 50)}" };
        if (storeId is not null) query.Add($"storeId={storeId}");
        if (statuses is { Count: > 0 }) query.Add($"itemStatuses={string.Join(',', statuses)}");
        return SendAsync(HttpMethod.Get, $"claim/meal/suppliers/{_supplier}/claims?{string.Join('&', query)}", null, ct);
    }

    public Task AcceptClaimAsync(string claimId, IReadOnlyList<string> claimItemIds, CancellationToken ct) =>
        SendAsync(HttpMethod.Put, $"claim/meal/suppliers/{_supplier}/claims/{claimId}/accept", new { claimItemIds }, ct);

    public Task RejectClaimAsync(string claimId, IReadOnlyList<string> claimItemIds, int reasonId, string? note, CancellationToken ct) =>
        SendAsync(HttpMethod.Put, $"claim/meal/suppliers/{_supplier}/claims/{claimId}/unresolve", new { claimItemIds, reasonId, note }, ct);

    // ----- Yorum
    public Task<JsonElement> GetReviewsAsync(long storeId, int page, int size, bool? hasAnswer, CancellationToken ct)
    {
        var query = $"page={page}&size={Math.Clamp(size, 1, 50)}" + (hasAnswer is null ? "" : $"&hasRestaurantAnswer={hasAnswer.ToString()!.ToLowerInvariant()}");
        return SendAsync(HttpMethod.Get, $"review/meal/suppliers/{_supplier}/stores/{storeId}/reviews/filter?{query}", null, ct);
    }

    public Task AnswerReviewAsync(long storeId, string reviewId, string text, CancellationToken ct) =>
        SendAsync(HttpMethod.Post, $"review/meal/suppliers/{_supplier}/stores/{storeId}/reviews/{Uri.EscapeDataString(reviewId)}/answer", new { text }, ct);

    // ----- Ortak istek
    private async Task<JsonElement> SendAsync(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_s.ApiKey}:{_s.ApiSecret}")));
        // User-Agent zorunlu (yoksa 403). Kendi yazılımımız için "{satıcıNo} - SelfIntegration".
        request.Headers.TryAddWithoutValidation("User-Agent", $"{_supplier} - {AgentName}");
        request.Headers.TryAddWithoutValidation("x-agentname", AgentName);
        request.Headers.TryAddWithoutValidation("x-executor-user", _s.AgentEmail);
        if (body is not null)
            request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, ct);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new TrendyolException(0, "Trendyol'a bağlanılamadı. İnternet bağlantısını kontrol edin.");
        }

        using (response)
        {
            var text = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
                throw Explain(response.StatusCode, text);
            if (string.IsNullOrWhiteSpace(text))
                return default;
            try
            {
                return JsonDocument.Parse(text).RootElement.Clone();
            }
            catch (JsonException)
            {
                return default; // gövde JSON değilse (ör. "OK") işlem yine de başarılıdır
            }
        }
    }

    private static TrendyolException Explain(HttpStatusCode status, string body)
    {
        var detail = TrendyolParser.ErrorText(body);
        var message = status switch
        {
            HttpStatusCode.Unauthorized => "Trendyol API bilgileri (satıcı numarası, anahtar veya gizli anahtar) hatalı.",
            HttpStatusCode.Forbidden => "Trendyol bu isteği reddetti (yetki yok veya bu servis bu restoran için kapalı).",
            HttpStatusCode.NotFound => "Trendyol'da kayıt bulunamadı (paket, ürün veya restoran numarasını kontrol edin).",
            HttpStatusCode.Conflict => "Trendyol: aynı anda başka bir değişiklik yapılmış, tekrar deneyin.",
            HttpStatusCode.TooManyRequests => "Trendyol istek sınırına ulaşıldı (10 sn'de 50 istek). Biraz bekleyin.",
            >= HttpStatusCode.InternalServerError => "Trendyol şu an yanıt vermiyor, birkaç dakika sonra tekrar deneyin.",
            _ => "Trendyol isteği kabul etmedi.",
        };
        return new TrendyolException((int)status, string.IsNullOrWhiteSpace(detail) ? message : $"{message} ({detail})",
            endpointUnavailable: status is HttpStatusCode.Forbidden or HttpStatusCode.NotFound);
    }
}

/// <summary>Trendyol yanıtlarını tolerant okur (eksik veya yeni alanlar sorun çıkarmaz).</summary>
public static class TrendyolParser
{
    public static IEnumerable<JsonElement> Array(JsonElement el, string name) =>
        Prop(el, name) is { ValueKind: JsonValueKind.Array } a ? a.EnumerateArray() : [];

    public static JsonElement? Prop(JsonElement el, string name) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(name, out var p) && p.ValueKind != JsonValueKind.Null ? p : null;

    public static string? Str(JsonElement el, string name) => Prop(el, name) switch
    {
        { ValueKind: JsonValueKind.String } p => p.GetString(),
        { ValueKind: JsonValueKind.Number } p => p.GetRawText(),
        _ => null,
    };

    public static decimal? Dec(JsonElement el, string name) =>
        Prop(el, name) is { ValueKind: JsonValueKind.Number } p && p.TryGetDecimal(out var d) ? d : null;

    public static long? Long(JsonElement el, string name) =>
        Prop(el, name) switch
        {
            { ValueKind: JsonValueKind.Number } p when p.TryGetInt64(out var n) => n,
            { ValueKind: JsonValueKind.String } p when long.TryParse(p.GetString(), out var n) => n,
            _ => null,
        };

    public static int? Int(JsonElement el, string name) => Long(el, name) is { } n ? (int)n : null;

    public static bool Bool(JsonElement el, string name) => Prop(el, name) is { ValueKind: JsonValueKind.True };

    private static DateTimeOffset? Date(JsonElement el, string name) =>
        Long(el, name) is { } ms and > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : null;

    public static TrendyolPackage ParsePackage(JsonElement p)
    {
        var customer = Prop(p, "customer") ?? default;
        var address = Prop(p, "address") ?? default;
        var payment = Prop(p, "payment") ?? default;

        var name = string.Join(' ', new[] { Str(address, "firstName") ?? Str(customer, "firstName"), Str(address, "lastName") ?? Str(customer, "lastName") }
            .Where(x => !string.IsNullOrWhiteSpace(x)));
        var lines = Array(p, "lines").Select(ParseLine).ToList();
        var allItems = Array(p, "lines").SelectMany(l => Array(l, "items")).ToList();

        return new TrendyolPackage(
            Id: Str(p, "id") ?? throw new DomainException("Trendyol paketinde kimlik (id) yok."),
            OrderNumber: Str(p, "orderNumber"),
            OrderCode: Str(p, "orderCode"),
            Status: Str(p, "packageStatus") ?? "Created",
            TotalPrice: Dec(p, "totalPrice") ?? 0,
            CustomerName: string.IsNullOrWhiteSpace(name) ? null : name,
            Phone: Str(address, "phone"),
            Address: AddressText(address),
            Note: Str(customer, "note") ?? Str(p, "customerNote") ?? Str(p, "note"),
            PaymentType: Str(payment, "paymentType"),
            PaymentDetail: PaymentDetail(Prop(payment, "onDelivery")),
            StorePickup: Bool(p, "storePickupSelected"),
            OwnCourier: string.Equals(Str(p, "deliveryType"), "STORE", StringComparison.OrdinalIgnoreCase),
            PrepMinutes: Int(p, "preparationTime"),
            Created: Date(p, "packageCreationDate"),
            Modified: Date(p, "packageModificationDate"),
            HasCancelledItems: allItems.Any(i => Bool(i, "isCancelled")),
            Lines: lines,
            AllItemIds: allItems.Where(i => !Bool(i, "isCancelled")).Select(i => Str(i, "packageItemId")).OfType<string>().ToList(),
            Raw: p.GetRawText());
    }

    private static TrendyolLine ParseLine(JsonElement l)
    {
        var items = Array(l, "items").ToList();
        var active = items.Where(i => !Bool(i, "isCancelled")).ToList();
        var quantity = items.Count == 0 ? 1 : active.Count;
        var options = new List<string>();
        CollectOptions(l, options);
        return new TrendyolLine(
            Name: Str(l, "name") ?? "Ürün",
            Quantity: quantity,
            UnitPrice: Dec(l, "unitSellingPrice") ?? Dec(l, "price") ?? 0,
            Options: options.Count == 0 ? null : string.Join(", ", options),
            ProductId: Long(l, "productId"),
            ItemIds: active.Select(i => Str(i, "packageItemId")).OfType<string>().ToList());
    }

    /// <summary>Seçenek (modifier) adları, ekstra malzemeler (+) ve çıkarılanlar (−) iç içe de olsa toplanır.</summary>
    private static void CollectOptions(JsonElement el, List<string> into)
    {
        foreach (var m in Array(el, "modifierProducts"))
        {
            if (Str(m, "name") is { Length: > 0 } n) into.Add(n);
            CollectOptions(m, into);
        }
        foreach (var e in Array(el, "extraIngredients"))
            if (Str(e, "name") is { Length: > 0 } n) into.Add($"+{n}");
        foreach (var r in Array(el, "removedIngredients"))
            if (Str(r, "name") is { Length: > 0 } n) into.Add($"{n} çıkar");
    }

    private static string? AddressText(JsonElement a)
    {
        // Model 2'de alanlar "Uber Eats Trendyol Go - Yemek" gibi yer tutucudur; gerçek adres anlamlı olmadığı için gösterilmez.
        var parts = new[] { Str(a, "address1"), Str(a, "neighborhood"), Str(a, "district"), Str(a, "city") }
            .Where(x => !string.IsNullOrWhiteSpace(x) && !x!.Contains("Yemek", StringComparison.OrdinalIgnoreCase) && x != "TGO Yemek");
        var text = string.Join(", ", parts);
        return text.Length == 0 ? null : text;
    }

    /// <summary>Kapıda ödeme yöntemi (CASH, CARD, SODEXO_CARD…): şeması belirsiz olduğu için metin ya da nesne içindeki ilk anlamlı değer alınır.</summary>
    private static string? PaymentDetail(JsonElement? onDelivery)
    {
        if (onDelivery is not { } el) return null;
        if (el.ValueKind == JsonValueKind.String) return el.GetString();
        if (el.ValueKind != JsonValueKind.Object) return null;
        foreach (var key in new[] { "paymentType", "type", "method", "paymentMethod" })
            if (Str(el, key) is { Length: > 0 } v) return v;
        return el.EnumerateObject().Select(p => p.Value).FirstOrDefault(v => v.ValueKind == JsonValueKind.String).ToString() is { Length: > 0 } s ? s : null;
    }

    public static TrendyolStore ParseStore(JsonElement r) => new(
        Long(r, "id") ?? 0,
        Str(r, "name") ?? "Restoran",
        Str(r, "workingStatus") ?? "UNKNOWN",
        Str(r, "deliveryType"),
        Int(r, "averageOrderPreparationTimeInMin"),
        Str(r, "phoneNumber"),
        Str(r, "address"),
        Array(r, "workingHours").Select(h => new TrendyolWorkingHour(
            Str(h, "dayOfWeek") ?? "", Str(h, "openingTime") ?? "", Str(h, "closingTime") ?? "")).ToList());

    public static TrendyolMenu ParseMenu(JsonElement m) => new(
        Array(m, "products").Select(p => new TrendyolMenuProduct(
            Long(p, "id") ?? 0, Str(p, "name") ?? "", Dec(p, "sellingPrice") ?? 0,
            string.Equals(Str(p, "status"), "ACTIVE", StringComparison.OrdinalIgnoreCase))).ToList(),
        Array(m, "sections").Select(s => new TrendyolSection(
            Long(s, "id") ?? 0, Str(s, "name") ?? "",
            string.Equals(Str(s, "status"), "ACTIVE", StringComparison.OrdinalIgnoreCase),
            Array(s, "products").Select(p => Long(p, "id")).OfType<long>().ToList())).ToList());

    /// <summary>Hata gövdesinden okunabilir bir açıklama çıkarır (message / errorDescription / errors[]).</summary>
    public static string? ErrorText(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return null;
        try
        {
            var el = JsonDocument.Parse(body).RootElement;
            var text = Str(el, "errorDescription") ?? Str(el, "message") ?? Array(el, "errors").Select(e => Str(e, "message")).FirstOrDefault(x => x is not null);
            return text is { Length: > 0 } ? (text.Length > 160 ? text[..160] : text) : null;
        }
        catch (JsonException)
        {
            return body.Length > 120 ? body[..120] : body;
        }
    }
}
