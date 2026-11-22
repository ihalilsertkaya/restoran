using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Restoran.Api.Domain;
using Restoran.Api.Features.Menu;
using Restoran.Api.Features.Orders;

namespace Restoran.Api.Tests;

public class PrintingTests(ApiFactory factory) : IClassFixture<ApiFactory>, IDisposable
{
    private readonly FakePrinter _printer = new();

    [Fact]
    public async Task Kitchen_gets_only_new_items_and_cancellations()
    {
        var (client, order, kebap) = await SetupAsync();

        // İlk gönderim: 2 kebap (notlu).
        await Post(client, $"/api/orders/{order.Id}/items", new { productId = kebap.Id, quantity = 2, note = "acılı" });
        var sent = await Post(client, $"/api/orders/{order.Id}/send-to-kitchen");
        var first = await _printer.NextTicketAsync();
        Assert.Contains("2 x Adana Kebap", first);
        Assert.Contains("acılı", first);
        Assert.DoesNotContain("Örnek Yazılım", first);
        Assert.Equal(0, sent.UnsentCount);

        // Tekrar göndermek bir şey basmaz.
        await Post(client, $"/api/orders/{order.Id}/send-to-kitchen");
        await Task.Delay(200);
        Assert.False(_printer.HasPendingTickets);

        // Bir tane daha eklenip biri çıkarılırsa net fark mutfağa gider; burada bir tane iptal.
        await Post(client, $"/api/orders/{order.Id}/products/{kebap.Id}/remove-one");
        await Post(client, $"/api/orders/{order.Id}/send-to-kitchen");
        var second = await _printer.NextTicketAsync();
        Assert.Contains("İPTAL 1 x Adana Kebap", second);
        Assert.DoesNotContain("2 x", second);
    }

    [Fact]
    public async Task Items_stay_unsent_when_printer_is_unreachable()
    {
        var (client, order, kebap) = await SetupAsync();
        await Post(client, $"/api/orders/{order.Id}/items", new { productId = kebap.Id });
        _printer.Dispose();

        var response = await client.PostAsync($"/api/orders/{order.Id}/send-to-kitchen", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var detail = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString();
        Assert.Contains("bağlanılamadı", detail);
        var current = await client.GetFromJsonAsync<OrderResponse>($"/api/orders/{order.Id}", OrderFlowTests.Json);
        Assert.Equal(1, current!.UnsentCount);
    }

    [Fact]
    public async Task Bill_contains_items_discount_and_total()
    {
        var (client, order, kebap) = await SetupAsync();
        await Post(client, $"/api/orders/{order.Id}/items", new { productId = kebap.Id, quantity = 2 });
        var admin = await factory.LoginAsync(UserRole.Admin);
        (await admin.PutAsJsonAsync($"/api/orders/{order.Id}/discount", new { kind = "Percent", value = 10 })).EnsureSuccessStatusCode();

        var response = await client.PostAsync($"/api/orders/{order.Id}/print-bill", null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var bill = await _printer.NextTicketAsync();
        Assert.Contains("Test Lokantası", bill);
        Assert.Contains("Adana Kebap", bill);
        Assert.Contains("2 x 380,00", bill);
        Assert.Contains("İndirim (%10)", bill);
        Assert.Contains("684,00 TL", bill);
        Assert.Contains("Yazılım: Örnek Yazılım", bill);
    }

    [Fact]
    public async Task Kitchen_and_bill_show_the_chosen_options()
    {
        var (client, order, _) = await SetupAsync();
        var admin = await factory.LoginAsync(UserRole.Admin);
        var category = await Post<CategoryResponse>(admin, "/api/categories", new { name = $"P{Guid.NewGuid():N}" });
        var groups = new[]
        {
            new { name = "Porsiyon", isRequired = true, allowMultiple = false, options = new[] { new { name = "Yarım", priceDelta = -60m } } },
            new { name = "Ekstra", isRequired = false, allowMultiple = true, options = new[] { new { name = "Ekstra peynir", priceDelta = 25m } } },
        };
        var pide = await Post<ProductResponse>(admin, "/api/products", new { name = "Pide", price = 200m, categoryId = category.Id, optionGroups = groups });
        var optionIds = pide.OptionGroups.SelectMany(g => g.Options).Select(o => o.Id).ToArray();

        await Post(client, $"/api/orders/{order.Id}/items", new { productId = pide.Id, quantity = 2, note = "acılı", optionIds });
        await Post(client, $"/api/orders/{order.Id}/send-to-kitchen");
        var kitchen = await _printer.NextTicketAsync();
        Assert.Contains("2 x Pide", kitchen);
        Assert.Contains("+ Yarım, Ekstra peynir", kitchen);
        Assert.Contains("acılı", kitchen);

        await client.PostAsync($"/api/orders/{order.Id}/print-bill", null);
        var bill = await _printer.NextTicketAsync();
        Assert.Contains("Yarım, Ekstra peynir", bill);
        Assert.Contains("2 x 165,00", bill);     // 200 − 60 + 25
    }

    private async Task<(HttpClient Client, OrderResponse Order, ProductResponse Product)> SetupAsync()
    {
        var admin = await factory.LoginAsync(UserRole.Admin);
        var settings = new
        {
            receiptHost = "127.0.0.1", receiptPort = _printer.Port, kitchenHost = (string?)null, kitchenPort = 9100,
            paperWidth = 80, restaurantName = "Test Lokantası", receiptFooter = "Afiyet olsun",
            receiptSignature = "Yazılım: Örnek Yazılım",
        };
        (await admin.PutAsJsonAsync("/api/settings/printing", settings)).EnsureSuccessStatusCode();

        var category = await Post<CategoryResponse>(admin, "/api/categories", new { name = $"K{Guid.NewGuid():N}" });
        var kebap = await Post<ProductResponse>(admin, "/api/products", new { name = "Adana Kebap", price = 380m, categoryId = category.Id });

        var waiter = await factory.LoginAsync(UserRole.Waiter);
        var order = await Post(waiter, "/api/orders", new { channel = "Takeaway" });
        return (waiter, order, kebap);
    }

    private static Task<OrderResponse> Post(HttpClient client, string url, object? body = null) => Post<OrderResponse>(client, url, body);

    private static async Task<T> Post<T>(HttpClient client, string url, object? body = null)
    {
        var response = await client.PostAsJsonAsync(url, body ?? new { });
        Assert.True(response.IsSuccessStatusCode, $"{url} → {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(OrderFlowTests.Json))!;
    }

    public void Dispose() => _printer.Dispose();
}
