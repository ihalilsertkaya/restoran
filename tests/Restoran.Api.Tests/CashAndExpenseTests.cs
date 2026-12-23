using System.Net;
using System.Net.Http.Json;
using Restoran.Api.Common;
using Restoran.Api.Domain;
using Restoran.Api.Features.Cash;
using Restoran.Api.Features.Expenses;
using Restoran.Api.Features.Menu;
using Restoran.Api.Features.Orders;
using Restoran.Api.Features.Reports;

namespace Restoran.Api.Tests;

public class CashAndExpenseTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static DateOnly Today => DateOnly.FromDateTime(LocalTime.FromUtc(DateTime.UtcNow));

    [Fact]
    public async Task Cash_day_counts_sales_expenses_and_movements_and_records_the_difference()
    {
        var cashier = await factory.LoginAsync(UserRole.Cashier);
        var admin = await factory.LoginAsync(UserRole.Admin);

        var opened = await Post<CashSessionResponse>(cashier, "/api/cash/open", new { openingCash = 500m, note = "sabah" });
        Assert.Equal(500m, opened.Breakdown.ExpectedCash);
        var twice = await cashier.PostAsJsonAsync("/api/cash/open", new { openingCash = 0m });
        Assert.Equal(HttpStatusCode.BadRequest, twice.StatusCode);

        // 200 TL nakit + 100 TL kart satış: kasaya yalnızca nakit girer.
        var product = await ProductAsync(admin, 300m);
        var order = await Post<OrderResponse>(cashier, "/api/orders", new { channel = "Takeaway" });
        await Post<OrderResponse>(cashier, $"/api/orders/{order.Id}/items", new { productId = product.Id });
        await Post<OrderResponse>(cashier, $"/api/orders/{order.Id}/payments", new { amount = 200m, method = "Cash" });
        await Post<OrderResponse>(cashier, $"/api/orders/{order.Id}/payments", new { amount = 100m, method = "Card" });

        await Post<ExpenseResponse>(cashier, "/api/expenses", new { date = Today, category = "BottledGas", amount = 80m, method = "Cash", description = "2 tüp" });
        await Post<ExpenseResponse>(cashier, "/api/expenses", new { date = Today, category = "Electricity", amount = 1000m, method = "Iban" });
        await Post<CashSessionResponse>(cashier, "/api/cash/movements", new { kind = "In", amount = 50m, reason = "bozuk para" });
        var current = await Post<CashSessionResponse>(cashier, "/api/cash/movements", new { kind = "Out", amount = 300m, reason = "bankaya" });

        var b = current.Breakdown;
        Assert.Equal(200m, b.CashSales);
        Assert.Equal(80m, b.Expenses);
        Assert.Equal(500m + 200m - 80m + 50m - 300m, b.ExpectedCash);

        var closed = await Post<CashSessionResponse>(cashier, "/api/cash/close", new { countedCash = 360m, note = "10 TL eksik" });
        Assert.NotNull(closed.ClosedAt);
        Assert.Equal(370m, closed.Breakdown.ExpectedCash);
        Assert.Equal(-10m, closed.Difference);

        var now = await cashier.GetFromJsonAsync<CurrentCashResponse>("/api/cash/current", OrderFlowTests.Json);
        Assert.Null(now!.Session);
        Assert.Equal(360m, now.LastCountedCash);
        var movement = await cashier.PostAsJsonAsync("/api/cash/movements", new { kind = "In", amount = 1m, reason = "deneme" });
        Assert.Equal(HttpStatusCode.BadRequest, movement.StatusCode);

        var history = await cashier.GetFromJsonAsync<List<CashSessionResponse>>("/api/cash/sessions", OrderFlowTests.Json);
        Assert.Equal(-10m, history!.First(s => s.Id == closed.Id).Difference);

        // Gün sonu: giderler ve net kâr, kasada olması gereken nakit giderden düşer.
        var report = await cashier.GetFromJsonAsync<DailyReport>("/api/reports/daily", OrderFlowTests.Json);
        Assert.True(report!.ExpenseTotal >= 1080m);
        Assert.Equal(report.Total - report.ExpenseTotal - report.SupplierPurchases, report.NetProfit);
    }

    [Fact]
    public async Task Expenses_are_listed_by_period_and_only_admin_edits()
    {
        var cashier = await factory.LoginAsync(UserRole.Cashier);
        var admin = await factory.LoginAsync(UserRole.Admin);
        var day = Today.AddDays(-40);
        var rent = await Post<ExpenseResponse>(cashier, "/api/expenses", new { date = day, category = "Rent", amount = 15000m, method = "Iban", description = "Kira" });

        var list = await cashier.GetFromJsonAsync<ExpenseListResponse>($"/api/expenses?from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}", OrderFlowTests.Json);
        Assert.Equal(15000m, list!.Total);
        Assert.Equal(ExpenseCategory.Rent, Assert.Single(list.ByCategory).Category);

        var debt = await cashier.PostAsJsonAsync("/api/expenses", new { date = day, category = "Rent", amount = 1m, method = "Debt" });
        Assert.Equal(HttpStatusCode.BadRequest, debt.StatusCode);

        var forbidden = await cashier.DeleteAsync($"/api/expenses/{rent.Id}");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        var updated = await admin.PutAsJsonAsync($"/api/expenses/{rent.Id}", new { date = day, category = "Rent", amount = 16000m, method = "Iban" });
        updated.EnsureSuccessStatusCode();
        (await admin.DeleteAsync($"/api/expenses/{rent.Id}")).EnsureSuccessStatusCode();
        list = await cashier.GetFromJsonAsync<ExpenseListResponse>($"/api/expenses?from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}", OrderFlowTests.Json);
        Assert.Empty(list!.Expenses);

        var waiter = await factory.LoginAsync(UserRole.Waiter);
        Assert.Equal(HttpStatusCode.Forbidden, (await waiter.GetAsync("/api/cash/current")).StatusCode);
    }

    private static async Task<ProductResponse> ProductAsync(HttpClient admin, decimal price)
    {
        var category = await Post<CategoryResponse>(admin, "/api/categories", new { name = $"Kategori {Guid.NewGuid():N}" });
        return await Post<ProductResponse>(admin, "/api/products", new { name = $"Ürün {Guid.NewGuid():N}", price, categoryId = category.Id });
    }

    private static async Task<T> Post<T>(HttpClient client, string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"{url}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(OrderFlowTests.Json))!;
    }
}
