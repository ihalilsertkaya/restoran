using System.Net;
using System.Net.Http.Json;
using Restoran.Api.Domain;
using Restoran.Api.Features.Menu;
using Restoran.Api.Features.Orders;
using Restoran.Api.Features.Stock;

namespace Restoran.Api.Tests;

public class StockTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Paid_order_consumes_recipe_and_refund_cancel_returns_it()
    {
        var admin = await factory.LoginAsync(UserRole.Admin);
        var meat = await Post<StockItemResponse>(admin, "/api/stock", new { name = $"Kıyma {Guid.NewGuid():N}"[..14], unit = "kg", minQuantity = 1m });
        var bread = await Post<StockItemResponse>(admin, "/api/stock", new { name = $"Lavaş {Guid.NewGuid():N}"[..14], unit = "adet", minQuantity = 0m });
        await Post<StockItemResponse>(admin, $"/api/stock/{meat.Id}/movements", new { kind = "Purchase", quantity = 2m });
        await Post<StockItemResponse>(admin, $"/api/stock/{bread.Id}/movements", new { kind = "Purchase", quantity = 50m });

        var category = await Post<CategoryResponse>(admin, "/api/categories", new { name = $"Kategori {Guid.NewGuid():N}" });
        var product = await Post<ProductResponse>(admin, "/api/products", new { name = $"Adana {Guid.NewGuid():N}"[..14], price = 300m, categoryId = category.Id });
        var recipe = await Put<List<RecipeLineResponse>>(admin, $"/api/products/{product.Id}/recipe",
            new { lines = new[] { new { stockItemId = meat.Id, quantity = 0.2m }, new { stockItemId = bread.Id, quantity = 1m } } });
        Assert.Equal(2, recipe.Count);

        var order = await Post<OrderResponse>(admin, "/api/orders", new { channel = "Takeaway" });
        await Post<OrderResponse>(admin, $"/api/orders/{order.Id}/items", new { productId = product.Id, quantity = 3 });
        Assert.Equal(2m, (await Item(admin, meat.Id)).Quantity); // açık adisyon henüz düşmez
        await Post<OrderResponse>(admin, $"/api/orders/{order.Id}/payments", new { amount = 900m, method = "Cash" });

        Assert.Equal(1.4m, (await Item(admin, meat.Id)).Quantity);
        Assert.Equal(47m, (await Item(admin, bread.Id)).Quantity);
        Assert.False((await Item(admin, meat.Id)).IsLow);

        await Post<OrderResponse>(admin, $"/api/orders/{order.Id}/refund-cancel", new { reason = "Müşteri iade etti" });
        Assert.Equal(2m, (await Item(admin, meat.Id)).Quantity);
        Assert.Equal(50m, (await Item(admin, bread.Id)).Quantity);

        var movements = await admin.GetFromJsonAsync<List<StockMovementResponse>>($"/api/stock/{meat.Id}/movements", OrderFlowTests.Json);
        Assert.Equal(0m, movements!.Where(m => m.Kind == StockMovementKind.Sale).Sum(m => m.Quantity));
    }

    [Fact]
    public async Task Waste_and_count_adjust_quantity_and_low_flag()
    {
        var admin = await factory.LoginAsync(UserRole.Admin);
        var cashier = await factory.LoginAsync(UserRole.Cashier);
        var cola = await Post<StockItemResponse>(admin, "/api/stock", new { name = $"Kola {Guid.NewGuid():N}"[..12], unit = "adet", minQuantity = 10m });
        await Post<StockItemResponse>(cashier, $"/api/stock/{cola.Id}/movements", new { kind = "Purchase", quantity = 24m });
        var afterWaste = await Post<StockItemResponse>(cashier, $"/api/stock/{cola.Id}/movements", new { kind = "Waste", quantity = 2m, note = "patladı" });
        Assert.Equal(22m, afterWaste.Quantity);
        var counted = await Post<StockItemResponse>(cashier, $"/api/stock/{cola.Id}/movements", new { kind = "Count", quantity = 9m });
        Assert.Equal(9m, counted.Quantity);
        Assert.True(counted.IsLow);

        var movements = await cashier.GetFromJsonAsync<List<StockMovementResponse>>($"/api/stock/{cola.Id}/movements", OrderFlowTests.Json);
        Assert.Equal(-13m, movements![0].Quantity);
        Assert.Equal("Kasa", movements[0].User);

        var sale = await cashier.PostAsJsonAsync($"/api/stock/{cola.Id}/movements", new { kind = "Sale", quantity = 1m });
        Assert.Equal(HttpStatusCode.BadRequest, sale.StatusCode);
        var waiter = await factory.LoginAsync(UserRole.Waiter);
        Assert.Equal(HttpStatusCode.Forbidden, (await waiter.GetAsync("/api/stock")).StatusCode);
    }

    private static async Task<StockItemResponse> Item(HttpClient client, int id) =>
        (await client.GetFromJsonAsync<List<StockItemResponse>>("/api/stock", OrderFlowTests.Json))!.Single(s => s.Id == id);

    private static async Task<T> Post<T>(HttpClient client, string url, object body) =>
        await Read<T>(await client.PostAsJsonAsync(url, body), url);

    private static async Task<T> Put<T>(HttpClient client, string url, object body) =>
        await Read<T>(await client.PutAsJsonAsync(url, body), url);

    private static async Task<T> Read<T>(HttpResponseMessage response, string url)
    {
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"{url}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(OrderFlowTests.Json))!;
    }
}
