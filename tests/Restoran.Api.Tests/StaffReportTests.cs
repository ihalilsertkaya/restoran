using System.Net.Http.Json;
using Restoran.Api.Common;
using Restoran.Api.Domain;
using Restoran.Api.Features.Menu;
using Restoran.Api.Features.Orders;
using Restoran.Api.Features.Reports;

namespace Restoran.Api.Tests;

public class StaffReportTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Staff_report_shows_who_added_removed_cancelled_and_collected()
    {
        var admin = await factory.LoginAsync(UserRole.Admin);
        var waiter = await factory.LoginAsync(UserRole.Waiter);
        var cashier = await factory.LoginAsync(UserRole.Cashier);
        var category = await Post<CategoryResponse>(admin, "/api/categories", new { name = $"Kategori {Guid.NewGuid():N}" });
        var product = await Post<ProductResponse>(admin, "/api/products", new { name = $"Ürün {Guid.NewGuid():N}", price = 100m, categoryId = category.Id });
        var today = DateOnly.FromDateTime(LocalTime.FromUtc(DateTime.UtcNow));
        var url = $"/api/reports/staff?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}";
        var before = await Rows(cashier, url);

        var order = await Post<OrderResponse>(waiter, "/api/orders", new { channel = "Takeaway" });
        order = await Post<OrderResponse>(waiter, $"/api/orders/{order.Id}/items", new { productId = product.Id, quantity = 3 });
        await Post<OrderResponse>(waiter, $"/api/orders/{order.Id}/products/{product.Id}/remove-one", new { });
        await Post<OrderResponse>(cashier, $"/api/orders/{order.Id}/payments", new { amount = 200m, method = "Cash" });

        var other = await Post<OrderResponse>(waiter, "/api/orders", new { channel = "Takeaway" });
        await Post<OrderResponse>(waiter, $"/api/orders/{other.Id}/items", new { productId = product.Id });
        await Post<OrderResponse>(cashier, $"/api/orders/{other.Id}/cancel", new { });

        var after = await Rows(cashier, url);
        var w = Delta(before, after, "Garson");
        Assert.Equal(2, w.OrdersOpened);
        Assert.Equal(4, w.ItemsAdded);
        Assert.Equal(400m, w.AddedAmount);
        Assert.Equal(1, w.ItemsRemoved);

        var c = Delta(before, after, "Kasa");
        Assert.Equal(1, c.PaymentCount);
        Assert.Equal(200m, c.PaymentTotal);
        Assert.Equal(1, c.OrdersCancelled);
        Assert.Equal(100m, c.OrdersCancelledAmount);
    }

    private static StaffRow Delta(List<StaffRow> before, List<StaffRow> after, string user)
    {
        var a = after.Single(r => r.User == user);
        var b = before.SingleOrDefault(r => r.User == user) ?? new StaffRow(user, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        return new StaffRow(user, a.OrdersOpened - b.OrdersOpened, a.ItemsAdded - b.ItemsAdded, a.AddedAmount - b.AddedAmount,
            a.ItemsRemoved - b.ItemsRemoved, a.RemovedAmount - b.RemovedAmount, a.ItemsCancelled - b.ItemsCancelled, a.CancelledAmount - b.CancelledAmount,
            a.ComplimentaryAmount - b.ComplimentaryAmount, a.OrdersCancelled - b.OrdersCancelled, a.OrdersCancelledAmount - b.OrdersCancelledAmount,
            a.PaymentCount - b.PaymentCount, a.PaymentTotal - b.PaymentTotal, a.Corrections - b.Corrections);
    }

    private static async Task<List<StaffRow>> Rows(HttpClient client, string url) =>
        (await client.GetFromJsonAsync<List<StaffRow>>(url, OrderFlowTests.Json))!;

    private static async Task<T> Post<T>(HttpClient client, string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"{url}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(OrderFlowTests.Json))!;
    }
}
