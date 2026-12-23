using System.Net;
using System.Net.Http.Json;
using Restoran.Api.Domain;
using Restoran.Api.Features.Menu;
using Restoran.Api.Features.Orders;
using Restoran.Api.Features.Sales;

namespace Restoran.Api.Tests;

public class SalesTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Todays_sales_list_paid_open_and_cancelled_orders_with_a_summary()
    {
        var admin = await factory.LoginAsync(UserRole.Admin);
        var product = await CreateProductAsync(admin, 100m);

        var paidCash = await OrderAsync(admin, product, 2);
        await PostAsync<OrderResponse>(admin, $"/api/orders/{paidCash.Id}/payments", new { amount = 200m, method = "Cash" });

        var split = await OrderAsync(admin, product, 3);
        await PostAsync<OrderResponse>(admin, $"/api/orders/{split.Id}/payments", new { amount = 100m, method = "Cash" });
        await PostAsync<OrderResponse>(admin, $"/api/orders/{split.Id}/payments", new { amount = 200m, method = "Card" });

        var open = await OrderAsync(admin, product, 1);
        var cancelled = await OrderAsync(admin, product, 1);
        (await admin.PostAsJsonAsync($"/api/orders/{cancelled.Id}/cancel", new { reason = "test" })).EnsureSuccessStatusCode();

        var sales = await GetSalesAsync(admin, "");
        var mine = sales.Sales.Where(s => s.Id == paidCash.Id || s.Id == split.Id || s.Id == open.Id || s.Id == cancelled.Id).ToList();

        Assert.Equal(4, mine.Count);
        Assert.Equal(OrderStatus.Paid, mine.Single(s => s.Id == paidCash.Id).Status);
        Assert.Equal(OrderStatus.Open, mine.Single(s => s.Id == open.Id).Status);
        Assert.Equal(OrderStatus.Cancelled, mine.Single(s => s.Id == cancelled.Id).Status);

        var splitRow = mine.Single(s => s.Id == split.Id);
        Assert.Equal(300m, splitRow.Total);
        Assert.Equal(3, splitRow.ItemCount);
        Assert.Equal([PaymentMethod.Cash, PaymentMethod.Card], splitRow.Methods.Order());

        // Özet listedeki her şeyi kapsar; bu sınıfın diğer testleri de aynı veritabanına yazar.
        Assert.True(sales.Summary.Total >= 500m);
        Assert.True(sales.Summary.ByMethod[PaymentMethod.Cash] >= 300m);
        Assert.True(sales.Summary.ByMethod[PaymentMethod.Card] >= 200m);
        Assert.True(sales.Summary.OpenCount >= 1);
        Assert.True(sales.Summary.CancelledCount >= 1);
    }

    [Fact]
    public async Task Sales_can_be_filtered_by_status_channel_and_payment_method()
    {
        var admin = await factory.LoginAsync(UserRole.Admin);
        var product = await CreateProductAsync(admin, 50m);
        var card = await OrderAsync(admin, product, 1);
        await PostAsync<OrderResponse>(admin, $"/api/orders/{card.Id}/payments", new { amount = 50m, method = "Card" });
        var open = await OrderAsync(admin, product, 1);

        var byCard = await GetSalesAsync(admin, "method=Card");
        Assert.Contains(byCard.Sales, s => s.Id == card.Id);
        Assert.All(byCard.Sales, s => Assert.Contains(PaymentMethod.Card, s.Methods));

        var onlyOpen = await GetSalesAsync(admin, "status=Open");
        Assert.Contains(onlyOpen.Sales, s => s.Id == open.Id);
        Assert.All(onlyOpen.Sales, s => Assert.Equal(OrderStatus.Open, s.Status));

        var trendyol = await GetSalesAsync(admin, "channel=Trendyol");
        Assert.DoesNotContain(trendyol.Sales, s => s.Id == card.Id || s.Id == open.Id);
    }

    [Fact]
    public async Task Past_ranges_do_not_include_todays_sales_and_long_ranges_are_rejected()
    {
        var admin = await factory.LoginAsync(UserRole.Admin);
        var product = await CreateProductAsync(admin, 10m);
        var order = await OrderAsync(admin, product, 1);
        await PostAsync<OrderResponse>(admin, $"/api/orders/{order.Id}/payments", new { amount = 10m, method = "Cash" });

        var lastYear = await GetSalesAsync(admin, "from=2020-01-01&to=2020-01-31");
        Assert.DoesNotContain(lastYear.Sales, s => s.Id == order.Id);
        Assert.Equal(new DateOnly(2020, 1, 1), lastYear.From);

        var tooLong = await admin.GetAsync("/api/sales?from=2020-01-01&to=2022-01-01");
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
    }

    [Fact]
    public async Task Waiters_cannot_see_sales()
    {
        var waiter = await factory.LoginAsync(UserRole.Waiter);
        var response = await waiter.GetAsync("/api/sales");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private static async Task<SalesResponse> GetSalesAsync(HttpClient client, string query) =>
        (await client.GetFromJsonAsync<SalesResponse>($"/api/sales?{query}", OrderFlowTests.Json))!;

    private static async Task<ProductResponse> CreateProductAsync(HttpClient admin, decimal price)
    {
        var category = await PostAsync<CategoryResponse>(admin, "/api/categories", new { name = $"Kategori {Guid.NewGuid():N}" });
        return await PostAsync<ProductResponse>(admin, "/api/products", new { name = $"Ürün {Guid.NewGuid():N}", price, categoryId = category.Id });
    }

    private static async Task<OrderResponse> OrderAsync(HttpClient client, ProductResponse product, int quantity)
    {
        var order = await PostAsync<OrderResponse>(client, "/api/orders", new { channel = "Takeaway" });
        return await PostAsync<OrderResponse>(client, $"/api/orders/{order.Id}/items", new { productId = product.Id, quantity });
    }

    private static async Task<T> PostAsync<T>(HttpClient client, string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>(OrderFlowTests.Json))!;
    }
}
