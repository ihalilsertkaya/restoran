using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Restoran.Api.Domain;
using Restoran.Api.Features.Menu;
using Restoran.Api.Features.Orders;
using Restoran.Api.Features.Reports;
using Restoran.Api.Features.Trendyol;

namespace Restoran.Api.Tests;

/// <summary>Trendyol API istemcisi: dokümandaki örnek paket, başlıklar, adresler ve hata mesajları (ağa çıkmadan).</summary>
public class TrendyolClientTests
{
    private const string SamplePackage = """
    {
      "id": "4dc2e9573983ce9fb97aa905df33f06fc3717b775a1d8391de1ca3750a9de6a4",
      "supplierId": 107385, "storeId": 153, "orderCode": "1E1", "storePickupSelected": false, "deliveryType": "STORE",
      "packageCreationDate": 1783520347138, "packageModificationDate": 1783520347146, "preparationTime": 0,
      "orderId": "1001199521762", "orderNumber": "1199521762", "totalPrice": 602.7,
      "customer": { "id": 35018440, "firstName": "Oms", "lastName": "M", "email": "x@trendyolmail.com" },
      "payment": { "paymentType": "PAY_WITH_CARD", "mealCard": null, "onDelivery": null },
      "address": { "firstName": "Oms", "lastName": "Meal", "address1": "Gündoğdu Koleji Yanı", "city": "İstanbul", "district": "Kadıköy",
                   "neighborhood": "Caferağa", "apartmentNumber": "TGO Yemek", "floor": "2TGO Yemek", "phone": "5554443322", "pinCode": "673985557" },
      "packageStatus": "Created",
      "lines": [ {
          "price": 145, "unitSellingPrice": 145,
          "items": [ { "packageItemId": "1000008723596", "lineItemId": 1000008181985, "isCancelled": false },
                     { "packageItemId": "1000008723597", "lineItemId": 1000008181986, "isCancelled": false } ],
          "productId": 203695, "name": "Big King Menü",
          "modifierProducts": [
            { "name": "Big King", "price": 0, "productId": 319239, "modifierProducts": [], "extraIngredients": [], "removedIngredients": [] },
            { "name": "Patates Kızartması (Kova)", "price": 30, "productId": 318489, "modifierProducts": [],
              "extraIngredients": [ { "name": "Peynir Sos" } ], "removedIngredients": [ { "name": "Tuz" } ] } ] } ]
    }
    """;

    [Fact]
    public void Documented_package_sample_is_read_correctly()
    {
        var p = TrendyolParser.ParsePackage(FakeTrendyolApi.Parse(SamplePackage));

        Assert.Equal("4dc2e9573983ce9fb97aa905df33f06fc3717b775a1d8391de1ca3750a9de6a4", p.Id);
        Assert.Equal("1E1", p.OrderCode);
        Assert.Equal("Created", p.Status);
        Assert.Equal(602.7m, p.TotalPrice);
        Assert.True(p.OwnCourier);
        Assert.True(p.IsPrepaid);
        Assert.Equal("Oms Meal", p.CustomerName);
        Assert.Equal("Gündoğdu Koleji Yanı, Caferağa, Kadıköy, İstanbul", p.Address); // "TGO Yemek" yer tutucuları gösterilmez
        var line = Assert.Single(p.Lines);
        Assert.Equal(2, line.Quantity);
        Assert.Equal(145m, line.UnitPrice);
        Assert.Equal("Big King, Patates Kızartması (Kova), +Peynir Sos, Tuz çıkar", line.Options);
        Assert.Equal(["1000008723596", "1000008723597"], p.AllItemIds);
    }

    [Fact]
    public void Unknown_or_missing_fields_do_not_break_parsing()
    {
        var p = TrendyolParser.ParsePackage(FakeTrendyolApi.Parse("""{"id":"abc","lines":[{"name":"Çay"}],"yeniAlan":{"x":1}}"""));

        Assert.Equal("Created", p.Status);
        var line = Assert.Single(p.Lines);
        Assert.Equal(1, line.Quantity);
        Assert.Equal(0m, line.UnitPrice);
        Assert.Throws<DomainException>(() => TrendyolParser.ParsePackage(FakeTrendyolApi.Parse("""{"lines":[]}""")));
    }

    private sealed class StubHandler(HttpStatusCode status, string body = "{}") : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        public string? RequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            RequestBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private static TrendyolSettings Settings(bool stage = false) =>
        new(true, 1234, "key", "secret", 77, "restoran@example.com", stage, false, 25, false);

    [Fact]
    public async Task Requests_carry_basic_auth_user_agent_and_required_headers_and_correct_urls()
    {
        var handler = new StubHandler(HttpStatusCode.OK, """{"content":[],"totalPages":1}""");
        var api = new TrendyolApi(new HttpClient(handler), Settings());

        await api.GetPackagesAsync(77, ["Created", "Picking"], 1000, 2000, 2, 50, CancellationToken.None);

        var request = handler.Request!;
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.tgoapis.com/integrator/order/meal/suppliers/1234/packages?page=2&size=50&storeId=77&packageStatuses=Created,Picking&packageModificationStartDate=1000&packageModificationEndDate=2000",
            request.RequestUri!.ToString());
        Assert.Equal("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("key:secret")), request.Headers.Authorization!.ToString());
        Assert.Equal("1234 - SelfIntegration", string.Join(' ', request.Headers.GetValues("User-Agent")));
        Assert.Equal("SelfIntegration", request.Headers.GetValues("x-agentname").Single());
        Assert.Equal("restoran@example.com", request.Headers.GetValues("x-executor-user").Single());
    }

    [Fact]
    public async Task Order_actions_use_the_documented_endpoints_and_bodies()
    {
        async Task<(HttpRequestMessage Request, string Body)> Call(bool stage, Func<TrendyolApi, Task> action)
        {
            var handler = new StubHandler(HttpStatusCode.OK, "{}");
            await action(new TrendyolApi(new HttpClient(handler), Settings(stage)));
            return (handler.Request!, handler.RequestBody ?? "");
        }

        var accept = await Call(false, a => a.AcceptAsync("pkg1", 30, default));
        Assert.Equal(HttpMethod.Put, accept.Request.Method);
        Assert.EndsWith("order/meal/suppliers/1234/packages/picked", accept.Request.RequestUri!.AbsolutePath);
        Assert.Equal("""{"packageId":"pkg1","preparationTime":30}""", accept.Body);

        var ready = await Call(false, a => a.ReadyAsync("pkg1", 123, default));
        Assert.EndsWith("/packages/invoiced", ready.Request.RequestUri!.AbsolutePath);

        var ship = await Call(false, a => a.ShipAsync("pkg1", 123, default));
        Assert.EndsWith("/packages/pkg1/manual-shipped", ship.Request.RequestUri!.AbsolutePath);
        var deliver = await Call(false, a => a.DeliverAsync("pkg1", 123, default));
        Assert.EndsWith("/packages/pkg1/manual-delivered", deliver.Request.RequestUri!.AbsolutePath);

        var reject = await Call(true, a => a.RejectAsync("pkg1", ["i1", "i2"], 621, default));
        Assert.Equal("stageapi.tgoapis.com", reject.Request.RequestUri!.Host); // test ortamı ayrı adres
        Assert.EndsWith("/packages/unsupplied", reject.Request.RequestUri!.AbsolutePath);
        Assert.Equal("""{"packageId":"pkg1","itemIdList":["i1","i2"],"reasonId":621}""", reject.Body);

        var open = await Call(false, a => a.SetStoreOpenAsync(77, false, default));
        Assert.EndsWith("/store/meal/suppliers/1234/stores/77/status", open.Request.RequestUri!.AbsolutePath);
        Assert.Equal("""{"status":"CLOSED"}""", open.Body);

        var product = await Call(false, a => a.SetProductActiveAsync(77, 5, true, default));
        Assert.EndsWith("/product/meal/suppliers/1234/stores/77/products/5/status", product.Request.RequestUri!.AbsolutePath);
        Assert.Equal("""{"status":"ACTIVE"}""", product.Body);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "API bilgileri", false)]
    [InlineData(HttpStatusCode.Forbidden, "reddetti", true)]
    [InlineData(HttpStatusCode.NotFound, "bulunamadı", true)]
    [InlineData(HttpStatusCode.TooManyRequests, "istek sınırı", false)]
    [InlineData(HttpStatusCode.BadGateway, "yanıt vermiyor", false)]
    public async Task Errors_are_explained_in_turkish(HttpStatusCode status, string expected, bool unavailable)
    {
        var api = new TrendyolApi(new HttpClient(new StubHandler(status, "{}")), Settings());

        var e = await Assert.ThrowsAsync<TrendyolException>(() => api.GetStoresAsync(CancellationToken.None));

        Assert.Contains(expected, e.Message);
        Assert.Equal((int)status, e.Status);
        Assert.Equal(unavailable, e.EndpointUnavailable);
    }

    [Fact]
    public void Delivery_time_and_working_hours_follow_the_documented_rules()
    {
        TrendyolStores.ValidateDeliveryTime(40, 50);
        Assert.Throws<DomainException>(() => TrendyolStores.ValidateDeliveryTime(32, 45)); // 5'in katı değil
        Assert.Throws<DomainException>(() => TrendyolStores.ValidateDeliveryTime(30, 95)); // en çok 90
        Assert.Throws<DomainException>(() => TrendyolStores.ValidateDeliveryTime(10, 40)); // en az 15
        Assert.Throws<DomainException>(() => TrendyolStores.ValidateDeliveryTime(50, 40));

        var hours = TrendyolStores.NormalizeHours([new TrendyolWorkingHour("saturday", "11:00", "02:30"), new TrendyolWorkingHour("MONDAY", "08:00", "22:00")]);
        Assert.Equal(
            ["SATURDAY 11:00:00-23:59:00", "SUNDAY 00:00:00-02:30:00", "MONDAY 08:00:00-22:00:00"],
            hours.Select(h => $"{h.DayOfWeek} {h.OpeningTime}-{h.ClosingTime}"));
        Assert.Throws<DomainException>(() => TrendyolStores.NormalizeHours([new TrendyolWorkingHour("FUNDAY", "08:00", "09:00")]));
        Assert.Throws<DomainException>(() => TrendyolStores.NormalizeHours([new TrendyolWorkingHour("MONDAY", "sabah", "09:00")]));
    }
}

public class TrendyolFlowTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime, IDisposable
{
    private readonly FakePrinter _printer = new();
    private HttpClient _cashier = null!;
    private HttpClient _admin = null!;
    private FakeTrendyolApi Fake => factory.Trendyol;

    public async Task InitializeAsync()
    {
        Fake.Reset();
        // Önceki testin bıraktığı "son hata" kaydı bu testi etkilemesin.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Restoran.Api.Data.AppDbContext>();
            await Restoran.Api.Common.SettingsStore.SetAsync(db, TrendyolWorker.LastErrorKey, null, CancellationToken.None);
            await db.SaveChangesAsync();
        }
        _cashier = await factory.LoginAsync(UserRole.Cashier);
        _admin = await factory.LoginAsync(UserRole.Admin);
        await EnableAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose() => _printer.Dispose();

    private async Task EnableAsync(bool enabled = true, bool autoAccept = false, bool syncMenu = false)
    {
        var response = await _admin.PutAsJsonAsync("/api/settings/trendyol", new
        {
            enabled, supplierId = 1234, apiKey = "key", apiSecret = "secret", storeId = 77, agentEmail = "restoran@example.com",
            useStage = false, autoAccept, defaultPrepMinutes = 25, syncMenu,
        });
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }

    private async Task ConfigurePrinterAsync(int? port = null) =>
        (await _admin.PutAsJsonAsync("/api/settings/printing", new
        {
            receiptHost = "127.0.0.1", receiptPort = port ?? _printer.Port, kitchenHost = (string?)null, kitchenPort = 9100,
            paperWidth = 80, restaurantName = "Test", receiptFooter = (string?)null, receiptSignature = (string?)null,
        })).EnsureSuccessStatusCode();

    private static string NewId() => Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");

    private async Task<TrendyolOrderResponse> ImportAsync(TrendyolPackage package)
    {
        Fake.Packages.Add(package);
        (await _cashier.PostAsync("/api/trendyol/sync", null)).EnsureSuccessStatusCode();
        return await FindOrderAsync(package.Id);
    }

    private async Task<TrendyolOrderResponse> FindOrderAsync(string packageId) =>
        (await _cashier.GetFromJsonAsync<List<TrendyolOrderResponse>>("/api/trendyol/orders", OrderFlowTests.Json))!.Single(o => o.PackageId == packageId);

    private async Task<HttpResponseMessage> PostAsync(string url, object? body = null) => await _cashier.PostAsJsonAsync(url, body ?? new { });

    // ------------------------------------------------------------------ ayarlar
    [Fact]
    public async Task Settings_hide_the_secret_validate_and_are_admin_only()
    {
        var saved = await _admin.GetStringAsync("/api/settings/trendyol");
        Assert.DoesNotContain("secret", saved.Replace("hasApiSecret", ""));
        Assert.Contains("\"hasApiSecret\":true", saved);
        Assert.Contains("\"isConfigured\":true", saved);

        // Gizli anahtar boş gönderilirse eskisi kalır.
        (await _admin.PutAsJsonAsync("/api/settings/trendyol", new
        {
            enabled = true, supplierId = 1234, apiKey = "key", apiSecret = (string?)null, storeId = 77, agentEmail = "restoran@example.com",
            useStage = false, autoAccept = false, defaultPrepMinutes = 25, syncMenu = false,
        })).EnsureSuccessStatusCode();
        Assert.Contains("\"hasApiSecret\":true", await _admin.GetStringAsync("/api/settings/trendyol"));

        var incomplete = await _admin.PutAsJsonAsync("/api/settings/trendyol", new
        {
            enabled = true, supplierId = (long?)null, apiKey = "", apiSecret = "", storeId = (long?)null, agentEmail = "",
            useStage = false, autoAccept = false, defaultPrepMinutes = 25, syncMenu = false,
        });
        Assert.Equal(HttpStatusCode.BadRequest, incomplete.StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await _cashier.GetAsync("/api/settings/trendyol")).StatusCode);
        var waiter = await factory.LoginAsync(UserRole.Waiter);
        Assert.Equal(HttpStatusCode.Forbidden, (await waiter.GetAsync("/api/trendyol/status")).StatusCode);
    }

    [Fact]
    public async Task Connection_test_lists_the_restaurants()
    {
        Fake.Stores.Add(new TrendyolStore(77, "Lezzet Lokantası", "OPEN", "STORE", 20, null, null, []));

        var stores = await _admin.PostAsync("/api/settings/trendyol/test", null);

        stores.EnsureSuccessStatusCode();
        Assert.Contains("Lezzet Lokantası", await stores.Content.ReadAsStringAsync());

        Fake.Fail = new TrendyolException(401, "Trendyol API bilgileri hatalı.");
        var wrong = await _admin.PostAsync("/api/settings/trendyol/test", null);
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Contains("API bilgileri", await wrong.Content.ReadAsStringAsync());
    }

    // ------------------------------------------------------------------ çekme
    [Fact]
    public async Task Sync_opens_one_order_per_package_and_never_duplicates()
    {
        var package = FakeTrendyolApi.Pack(NewId(), lines: [("Adana Kebap", 2, 380m, "Yarım, +Peynir"), ("Ayran", 1, 40m, null)]);
        var order = await ImportAsync(package);

        Assert.Equal("Created", order.Status);
        Assert.Equal(800m, order.Total);
        Assert.Equal(["Adana Kebap", "Ayran"], order.Items.Select(i => i.Name));
        Assert.Equal("Yarım, +Peynir", order.Items[0].Options);
        Assert.Equal("zil bozuk", order.Note);
        Assert.True(order.IsPrepaid);

        // Aynı paket tekrar çekilse (veya iki kez eşitlense) ikinci adisyon açılmaz.
        (await _cashier.PostAsync("/api/trendyol/sync", null)).EnsureSuccessStatusCode();
        (await _cashier.PostAsync("/api/trendyol/sync", null)).EnsureSuccessStatusCode();
        var all = await _cashier.GetFromJsonAsync<List<TrendyolOrderResponse>>("/api/trendyol/orders", OrderFlowTests.Json);
        Assert.Single(all!, o => o.PackageId == package.Id);

        var status = await _cashier.GetFromJsonAsync<TrendyolStatusResponse>("/api/trendyol/status", OrderFlowTests.Json);
        Assert.True(status!.PendingCount >= 1);
        Assert.Null(status.LastError);
    }

    [Fact]
    public async Task Packages_that_were_already_finished_are_not_imported()
    {
        var old = FakeTrendyolApi.Pack(NewId(), status: "Delivered");
        Fake.Packages.Add(old);

        (await _cashier.PostAsync("/api/trendyol/sync", null)).EnsureSuccessStatusCode();

        var all = await _cashier.GetFromJsonAsync<List<TrendyolOrderResponse>>("/api/trendyol/orders", OrderFlowTests.Json);
        Assert.DoesNotContain(all!, o => o.PackageId == old.Id);
    }

    [Fact]
    public async Task Total_mismatch_with_the_platform_is_flagged()
    {
        var package = FakeTrendyolApi.Pack(NewId(), lines: [("Çorba", 1, 100m, null)]) with { TotalPrice = 109.5m }; // teslimat ücreti vb.

        var order = await ImportAsync(package);

        Assert.True(order.TotalMismatch);
        Assert.Equal(109.5m, order.ExternalTotal);
        Assert.Equal(100m, order.Total);
    }

    // ------------------------------------------------------------------ sipariş akışı
    [Fact]
    public async Task Accept_tells_trendyol_prints_the_kitchen_ticket_and_blocks_a_second_accept()
    {
        await ConfigurePrinterAsync();
        var order = await ImportAsync(FakeTrendyolApi.Pack(NewId()));

        var accepted = await PostAsync($"/api/trendyol/orders/{order.OrderId}/accept", new { preparationMinutes = 35 });

        accepted.EnsureSuccessStatusCode();
        Assert.Contains($"accept:{order.PackageId}:35", Fake.Calls);
        var ticket = await _printer.NextTicketAsync();
        Assert.Contains("2 x Adana Kebap", ticket);
        Assert.Contains("+ Yarım, +Peynir", ticket);
        Assert.Contains("Trendyol sipariş 1E1", ticket);
        Assert.Contains("zil bozuk", ticket);

        var now = await FindOrderAsync(order.PackageId);
        Assert.Equal("Picking", now.Status);
        Assert.Equal(35, now.PreparationMinutes);
        Assert.NotNull(now.DueAt);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync($"/api/trendyol/orders/{order.OrderId}/accept")).StatusCode);
    }

    [Fact]
    public async Task History_lists_orders_of_the_chosen_days_including_finished_ones()
    {
        var order = await ImportAsync(FakeTrendyolApi.Pack(NewId()));
        var today = DateOnly.FromDateTime(Restoran.Api.Common.LocalTime.FromUtc(DateTime.UtcNow));

        var history = await _cashier.GetFromJsonAsync<TrendyolHistoryResponse>(
            $"/api/trendyol/orders/history?from={today.AddDays(-2):yyyy-MM-dd}&to={today:yyyy-MM-dd}", OrderFlowTests.Json);
        var row = Assert.Single(history!.Orders, o => o.PackageId == order.PackageId);
        Assert.Equal(order.Total, row.Total);
        Assert.False(history.Truncated);

        var yesterday = await _cashier.GetFromJsonAsync<TrendyolHistoryResponse>(
            $"/api/trendyol/orders/history?from={today.AddDays(-1):yyyy-MM-dd}&to={today.AddDays(-1):yyyy-MM-dd}", OrderFlowTests.Json);
        Assert.DoesNotContain(yesterday!.Orders, o => o.PackageId == order.PackageId);

        var bad = await _cashier.GetAsync($"/api/trendyol/orders/history?from={today:yyyy-MM-dd}&to={today.AddDays(-1):yyyy-MM-dd}");
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
    }

    [Fact]
    public async Task Accept_prints_nothing_when_the_kitchen_ticket_is_off()
    {
        await ConfigurePrinterAsync();
        (await _admin.PutAsJsonAsync("/api/settings/kitchen", new { mode = "Off" })).EnsureSuccessStatusCode();
        try
        {
            var order = await ImportAsync(FakeTrendyolApi.Pack(NewId()));
            (await PostAsync($"/api/trendyol/orders/{order.OrderId}/accept")).EnsureSuccessStatusCode();
            await Task.Delay(300);
            Assert.False(_printer.HasPendingTickets);
            Assert.Equal("Picking", (await FindOrderAsync(order.PackageId)).Status);
        }
        finally
        {
            (await _admin.PutAsJsonAsync("/api/settings/kitchen", new { mode = "Manual" })).EnsureSuccessStatusCode();
        }
    }

    [Fact]
    public async Task Accept_still_succeeds_when_the_printer_is_unreachable_and_says_so()
    {
        var closedPort = _printer.Port;
        _printer.Dispose();
        await ConfigurePrinterAsync(closedPort);
        var order = await ImportAsync(FakeTrendyolApi.Pack(NewId()));

        var response = await PostAsync($"/api/trendyol/orders/{order.OrderId}/accept");

        response.EnsureSuccessStatusCode();
        Assert.Contains("bağlanılamadı", await response.Content.ReadAsStringAsync());
        Assert.Equal("Picking", (await FindOrderAsync(order.PackageId)).Status);
    }

    [Fact]
    public async Task Steps_must_follow_the_order_and_failures_do_not_change_state()
    {
        var order = await ImportAsync(FakeTrendyolApi.Pack(NewId()));

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync($"/api/trendyol/orders/{order.OrderId}/ready")).StatusCode); // önce kabul
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync($"/api/trendyol/orders/{order.OrderId}/ship")).StatusCode);

        Fake.Fail = new TrendyolException(503, "Trendyol şu an yanıt vermiyor.");
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync($"/api/trendyol/orders/{order.OrderId}/accept")).StatusCode);
        Fake.Fail = null;
        Assert.Equal("Created", (await FindOrderAsync(order.PackageId)).Status); // Trendyol kabul etmediyse biz de etmiş sayılmayız
    }

    [Fact]
    public async Task Own_courier_order_goes_through_ready_shipped_delivered_and_closes_with_an_online_payment()
    {
        var before = (await _cashier.GetFromJsonAsync<DailyReport>("/api/reports/daily", OrderFlowTests.Json))!.OnlineTotal;
        var order = await ImportAsync(FakeTrendyolApi.Pack(NewId(), lines: [("Köfte", 2, 250m, null)]));

        (await PostAsync($"/api/trendyol/orders/{order.OrderId}/accept")).EnsureSuccessStatusCode();
        (await PostAsync($"/api/trendyol/orders/{order.OrderId}/ready")).EnsureSuccessStatusCode();
        Assert.Equal("Invoiced", (await FindOrderAsync(order.PackageId)).Status);
        (await PostAsync($"/api/trendyol/orders/{order.OrderId}/ship")).EnsureSuccessStatusCode();
        Assert.Equal("Shipped", (await FindOrderAsync(order.PackageId)).Status);
        (await PostAsync($"/api/trendyol/orders/{order.OrderId}/deliver")).EnsureSuccessStatusCode();

        Assert.Contains($"ready:{order.PackageId}", Fake.Calls);
        Assert.Contains($"ship:{order.PackageId}", Fake.Calls);
        Assert.Contains($"deliver:{order.PackageId}", Fake.Calls);
        var local = await _cashier.GetFromJsonAsync<OrderResponse>($"/api/orders/{order.OrderId}", OrderFlowTests.Json);
        Assert.Equal(OrderStatus.Paid, local!.Status);
        var payment = Assert.Single(local.Payments);
        Assert.Equal(PaymentMethod.Online, payment.Method);
        Assert.Equal(500m, payment.Amount);
        var after = (await _cashier.GetFromJsonAsync<DailyReport>("/api/reports/daily", OrderFlowTests.Json))!.OnlineTotal;
        Assert.Equal(before + 500m, after);
    }

    [Theory]
    [InlineData("CASH", PaymentMethod.Cash)]
    [InlineData("CARD", PaymentMethod.Card)]
    [InlineData("SODEXO_CARD", PaymentMethod.Card)]
    public async Task Cash_on_delivery_is_recorded_with_the_chosen_method(string detail, PaymentMethod expected)
    {
        var order = await ImportAsync(FakeTrendyolApi.Pack(NewId(), prepaid: false, paymentDetail: detail, lines: [("Pide", 1, 200m, null)]));
        await PostAsync($"/api/trendyol/orders/{order.OrderId}/accept");

        (await PostAsync($"/api/trendyol/orders/{order.OrderId}/deliver")).EnsureSuccessStatusCode();

        var local = await _cashier.GetFromJsonAsync<OrderResponse>($"/api/orders/{order.OrderId}", OrderFlowTests.Json);
        Assert.Equal(expected, Assert.Single(local!.Payments).Method);
    }

    [Fact]
    public async Task Trendyol_courier_orders_cannot_be_shipped_or_delivered_by_us()
    {
        var order = await ImportAsync(FakeTrendyolApi.Pack(NewId(), ownCourier: false));
        await PostAsync($"/api/trendyol/orders/{order.OrderId}/accept");

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync($"/api/trendyol/orders/{order.OrderId}/ship")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync($"/api/trendyol/orders/{order.OrderId}/deliver")).StatusCode);
    }

    [Fact]
    public async Task Rejecting_sends_every_item_cancels_the_order_and_prints_a_kitchen_cancellation_if_it_was_accepted()
    {
        await ConfigurePrinterAsync();
        var order = await ImportAsync(FakeTrendyolApi.Pack(NewId()));
        var package = Fake.Packages.Single(p => p.Id == order.PackageId);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync($"/api/trendyol/orders/{order.OrderId}/reject", new { reasonId = 604 })).StatusCode); // müşteri nedeni, restoran kullanamaz

        await PostAsync($"/api/trendyol/orders/{order.OrderId}/accept");
        await _printer.NextTicketAsync(); // kabul fişi
        var rejected = await PostAsync($"/api/trendyol/orders/{order.OrderId}/reject", new { reasonId = 623 });

        rejected.EnsureSuccessStatusCode();
        Assert.Contains($"reject:{order.PackageId}:623:{string.Join('+', package.AllItemIds)}", Fake.Calls);
        Assert.Contains("İPTAL 2 x Adana Kebap", await _printer.NextTicketAsync());
        var local = await _cashier.GetFromJsonAsync<OrderResponse>($"/api/orders/{order.OrderId}", OrderFlowTests.Json);
        Assert.Equal(OrderStatus.Cancelled, local!.Status);
        Assert.Equal("UnSupplied", (await FindOrderAsync(order.PackageId)).Status);
    }

    [Fact]
    public async Task A_cancellation_made_on_the_platform_cancels_the_local_order()
    {
        var order = await ImportAsync(FakeTrendyolApi.Pack(NewId()));
        var index = Fake.Packages.FindIndex(p => p.Id == order.PackageId);
        Fake.Packages[index] = Fake.Packages[index] with { Status = "Cancelled", Modified = DateTimeOffset.UtcNow };

        (await _cashier.PostAsync("/api/trendyol/sync", null)).EnsureSuccessStatusCode();

        var local = await _cashier.GetFromJsonAsync<OrderResponse>($"/api/orders/{order.OrderId}", OrderFlowTests.Json);
        Assert.Equal(OrderStatus.Cancelled, local!.Status);
        Assert.Equal("Cancelled", (await FindOrderAsync(order.PackageId)).Status);
    }

    // ------------------------------------------------------------------ arka plan çalışanı
    private TrendyolWorker NewWorker() => new(
        factory.Services.GetRequiredService<IServiceScopeFactory>(), factory.Services.GetRequiredService<ITrendyolApiFactory>(),
        TimeProvider.System, NullLogger<TrendyolWorker>.Instance);

    [Fact]
    public async Task Worker_imports_orders_and_auto_accepts_with_the_default_preparation_time()
    {
        await EnableAsync(autoAccept: true);
        var package = FakeTrendyolApi.Pack(NewId());
        Fake.Packages.Add(package);

        await NewWorker().RunOnceAsync(syncMenu: false, CancellationToken.None);

        Assert.Contains($"accept:{package.Id}:25", Fake.Calls);
        Assert.Equal("Picking", (await FindOrderAsync(package.Id)).Status);
        var status = await _cashier.GetFromJsonAsync<TrendyolStatusResponse>("/api/trendyol/status", OrderFlowTests.Json);
        Assert.NotNull(status!.LastOkAt);
    }

    [Fact]
    public async Task Worker_records_the_error_when_trendyol_is_unreachable_and_does_nothing_when_disabled()
    {
        Fake.Fail = new TrendyolException(401, "Trendyol API bilgileri hatalı.");
        await NewWorker().RunOnceAsync(syncMenu: false, CancellationToken.None);
        var failed = await _cashier.GetFromJsonAsync<TrendyolStatusResponse>("/api/trendyol/status", OrderFlowTests.Json);
        Assert.Contains("API bilgileri hatalı", failed!.LastError);

        Fake.Fail = null;
        await EnableAsync(enabled: false);
        var package = FakeTrendyolApi.Pack(NewId());
        Fake.Packages.Add(package);
        await NewWorker().RunOnceAsync(syncMenu: false, CancellationToken.None);
        Assert.Empty(Fake.Calls);
        var all = await _cashier.GetFromJsonAsync<List<TrendyolOrderResponse>>("/api/trendyol/orders", OrderFlowTests.Json);
        Assert.DoesNotContain(all!, o => o.PackageId == package.Id);
    }

    // ------------------------------------------------------------------ restoran
    [Fact]
    public async Task Restaurant_can_be_opened_closed_and_delivery_time_and_hours_are_validated()
    {
        (await _cashier.PutAsJsonAsync("/api/trendyol/restaurant/status", new { open = false })).EnsureSuccessStatusCode();
        Assert.Contains("open:77:False", Fake.Calls);

        Assert.Equal(HttpStatusCode.BadRequest, (await _cashier.PutAsJsonAsync("/api/trendyol/restaurant/delivery-time", new { min = 32, max = 45 })).StatusCode);
        (await _cashier.PutAsJsonAsync("/api/trendyol/restaurant/delivery-time", new { min = 40, max = 50 })).EnsureSuccessStatusCode();
        Assert.Contains("delivery:77:40-50", Fake.Calls);

        var hours = new { hours = new[] { new { dayOfWeek = "SATURDAY", openingTime = "11:00", closingTime = "02:30" } } };
        Assert.Equal(HttpStatusCode.Forbidden, (await _cashier.PutAsJsonAsync("/api/trendyol/restaurant/working-hours", hours)).StatusCode);
        (await _admin.PutAsJsonAsync("/api/trendyol/restaurant/working-hours", hours)).EnsureSuccessStatusCode();
        Assert.Contains("hours:77:SATURDAY 11:00:00-23:59:00;SUNDAY 00:00:00-02:30:00", Fake.Calls);
    }

    // ------------------------------------------------------------------ menü
    [Fact]
    public async Task Menu_is_matched_by_name_and_only_differences_are_sent()
    {
        var category = await Create<CategoryResponse>("/api/categories", new { name = $"Trendyol {Guid.NewGuid():N}" });
        var adana = await Create<ProductResponse>("/api/products", new { name = $"Adana {Guid.NewGuid():N}", price = 380m, categoryId = category.Id });
        var ayran = await Create<ProductResponse>("/api/products", new { name = $"Ayran {Guid.NewGuid():N}", price = 40m, categoryId = category.Id });
        long adanaId = 9100 + adana.Id, ayranId = 9200 + ayran.Id;
        Fake.Menu = new TrendyolMenu(
            [new(adanaId, adana.Name.ToUpperInvariant(), 350m, true), new(ayranId, ayran.Name, 40m, true), new(9999, "Bizde olmayan", 10m, true)], []);

        var matched = await _admin.PostAsync("/api/trendyol/menu/auto-match", null);
        matched.EnsureSuccessStatusCode();
        var menu = (await matched.Content.ReadFromJsonAsync<TrendyolEndpoints.MenuResponse>(OrderFlowTests.Json))!;
        Assert.Equal(adanaId, menu.Matches.Single(m => m.ProductId == adana.Id).TrendyolProductId);
        Assert.Equal(ayranId, menu.Matches.Single(m => m.ProductId == ayran.Id).TrendyolProductId);

        // Her şey aynıyken göndermeye gerek yok.
        var none = await _admin.PostAsync("/api/trendyol/menu/sync-availability", null);
        Assert.Equal(0, (await none.Content.ReadFromJsonAsync<MenuSyncResult>())!.Changed);

        // Ayran tükendi → Trendyol'da sadece o ürün kapanır.
        (await _admin.PutAsJsonAsync($"/api/products/{ayran.Id}/availability", new { isAvailable = false })).EnsureSuccessStatusCode();
        var sync = await _admin.PostAsync("/api/trendyol/menu/sync-availability", null);
        Assert.Equal(1, (await sync.Content.ReadFromJsonAsync<MenuSyncResult>())!.Changed);
        Assert.Contains($"product:{ayranId}:PASSIVE", Fake.Calls);
        Assert.DoesNotContain(Fake.Calls, c => c.StartsWith($"product:{adanaId}"));

        // Fiyat: sadece farklı olan (Adana 350 → 380) gönderilir.
        var price = await _admin.PostAsync("/api/trendyol/menu/push-prices", null);
        var result = (await price.Content.ReadFromJsonAsync<TrendyolEndpoints.PriceResponse>(OrderFlowTests.Json))!;
        Assert.Equal(1, result.Count);
        Assert.Equal("batch-1", result.BatchId);
        Assert.Contains(Fake.Calls, c => c.StartsWith($"price:{adanaId}=380"));
        Fake.Menu = Fake.Menu with { Products = Fake.Menu.Products.Select(p => p.Id == adanaId ? p with { Price = 380m } : p).ToList() };
        var again = await _admin.PostAsync("/api/trendyol/menu/push-prices", null);
        Assert.Equal(0, (await again.Content.ReadFromJsonAsync<TrendyolEndpoints.PriceResponse>(OrderFlowTests.Json))!.Count);

        // Bir Trendyol ürünü tek ürüne bağlanır; eşleşme kaldırılabilir.
        var conflict = await _admin.PutAsJsonAsync("/api/trendyol/menu/map", new { productId = ayran.Id, trendyolProductId = adanaId });
        Assert.Equal(HttpStatusCode.BadRequest, conflict.StatusCode);
        (await _admin.PutAsJsonAsync("/api/trendyol/menu/map", new { productId = ayran.Id, trendyolProductId = (long?)null })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await _cashier.PostAsync("/api/trendyol/menu/push-prices", null)).StatusCode);
    }

    [Fact]
    public async Task Imported_lines_are_linked_to_matched_menu_products()
    {
        var category = await Create<CategoryResponse>("/api/categories", new { name = $"Eşleşme {Guid.NewGuid():N}" });
        var product = await Create<ProductResponse>("/api/products", new { name = "Mantı", price = 150m, categoryId = category.Id });
        (await _admin.PutAsJsonAsync("/api/trendyol/menu/map", new { productId = product.Id, trendyolProductId = 1000L })).EnsureSuccessStatusCode(); // Pack ilk satırın ProductId'si 1000

        var order = await ImportAsync(FakeTrendyolApi.Pack(NewId(), lines: [("Mantı", 1, 150m, null)]));

        var local = await _cashier.GetFromJsonAsync<OrderResponse>($"/api/orders/{order.OrderId}", OrderFlowTests.Json);
        Assert.Equal(product.Id, local!.Items.Single().ProductId);
    }

    // ------------------------------------------------------------------ iade ve yorum
    [Fact]
    public async Task Claims_are_listed_accepted_and_rejected_with_a_valid_reason()
    {
        Fake.Claims = FakeTrendyolApi.Parse("""
        {"content":[{"id":"c1","orderNumber":"123","createdDate":1724671900437,"type":"Standard","sellerRefundType":"PAY_BACK","totalPrice":43.6,
          "claimItems":[{"id":"ci1","status":"WaitingInAction","note":"soğuk geldi","price":43.6,
                         "customerClaimItemReason":{"id":4000,"name":"Ürün soğuk"},"imageUrls":["https://x/y.jpg"]}]}]}
        """);

        var list = await _cashier.GetFromJsonAsync<RemoteList<ClaimResponse>>("/api/trendyol/claims", OrderFlowTests.Json);
        var claim = Assert.Single(list!.Items);
        Assert.True(list.Available);
        Assert.Equal("Ürün soğuk", claim.Items[0].Reason);
        Assert.Equal(43.6m, claim.TotalPrice);

        (await PostAsync("/api/trendyol/claims/c1/accept", new { claimItemIds = new[] { "ci1" } })).EnsureSuccessStatusCode();
        Assert.Contains("claim-accept:c1:ci1", Fake.Calls);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync("/api/trendyol/claims/c1/reject", new { claimItemIds = new[] { "ci1" }, reasonId = 1 })).StatusCode);
        (await PostAsync("/api/trendyol/claims/c1/reject", new { claimItemIds = new[] { "ci1" }, reasonId = 5001, note = "kusur yok" })).EnsureSuccessStatusCode();
        Assert.Contains("claim-reject:c1:5001:ci1", Fake.Calls);
    }

    [Fact]
    public async Task Reviews_can_be_read_and_answered_and_a_closed_service_is_reported_not_failed()
    {
        Fake.Reviews = FakeTrendyolApi.Parse("""
        {"content":[{"reviewId":"r1","createdDate":1664949852851,"rating":{"flavorScore":5,"serviceScore":4,"deliveryScore":3,"average":4},
          "products":[{"name":"Chesee Burger Menü"}],"comment":{"text":"güzeldi","restaurantAnswer":{"text":"Teşekkürler","status":"APPROVED"}}}]}
        """);
        var reviews = await _cashier.GetFromJsonAsync<RemoteList<ReviewResponse>>("/api/trendyol/reviews", OrderFlowTests.Json);
        var review = Assert.Single(reviews!.Items);
        Assert.Equal("güzeldi", review.Comment);
        Assert.Equal("APPROVED", review.AnswerStatus);
        Assert.Equal(4m, review.Average);

        (await PostAsync("/api/trendyol/reviews/r1/answer", new { text = "Afiyet olsun" })).EnsureSuccessStatusCode();
        Assert.Contains("answer:r1:Afiyet olsun", Fake.Calls);

        Fake.ReviewsError = new TrendyolException(403, "kapalı", endpointUnavailable: true); // Uber Eats geçişi
        var closed = await _cashier.GetFromJsonAsync<RemoteList<ReviewResponse>>("/api/trendyol/reviews", OrderFlowTests.Json);
        Assert.False(closed!.Available);
        Assert.Contains("kullanılamıyor", closed.Message);

        Fake.Claims = default;
        Fake.Fail = new TrendyolException(404, "yok", endpointUnavailable: true);
        var claims = await _cashier.GetFromJsonAsync<RemoteList<ClaimResponse>>("/api/trendyol/claims", OrderFlowTests.Json);
        Assert.False(claims!.Available);
    }

    private async Task<T> Create<T>(string url, object body)
    {
        var response = await _admin.PostAsJsonAsync(url, body);
        Assert.True(response.IsSuccessStatusCode, $"{url}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(OrderFlowTests.Json))!;
    }
}
