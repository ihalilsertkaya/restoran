using System.Net;
using System.Net.Http.Json;
using ClosedXML.Excel;
using Restoran.Api.Common;
using Restoran.Api.Domain;
using Restoran.Api.Features.Menu;
using Restoran.Api.Features.Orders;

namespace Restoran.Api.Tests;

public class ExportTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Excel_has_summary_sales_payments_products_and_expenses()
    {
        var admin = await factory.LoginAsync(UserRole.Admin);
        var cashier = await factory.LoginAsync(UserRole.Cashier);
        var today = DateOnly.FromDateTime(LocalTime.FromUtc(DateTime.UtcNow));
        var category = await Post<CategoryResponse>(admin, "/api/categories", new { name = $"Kategori {Guid.NewGuid():N}" });
        var name = $"Lahmacun {Guid.NewGuid():N}"[..20];
        var product = await Post<ProductResponse>(admin, "/api/products", new { name, price = 90m, categoryId = category.Id });
        var order = await Post<OrderResponse>(cashier, "/api/orders", new { channel = "Takeaway" });
        await Post<OrderResponse>(cashier, $"/api/orders/{order.Id}/items", new { productId = product.Id, quantity = 2 });
        await Post<OrderResponse>(cashier, $"/api/orders/{order.Id}/payments", new { amount = 180m, method = "Card" });
        await Post<object>(cashier, "/api/expenses", new { date = today, category = "Water", amount = 250m, method = "Iban", description = "su faturası" });

        var response = await cashier.GetAsync($"/api/export/report.xlsx?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", response.Content.Headers.ContentType!.MediaType);

        using var book = new XLWorkbook(await response.Content.ReadAsStreamAsync());
        Assert.Equal(["Özet", "Günlük", "Satışlar", "Ödemeler", "Ürünler", "Giderler"], book.Worksheets.Select(w => w.Name));
        var products = book.Worksheet("Ürünler");
        var row = products.RowsUsed().Single(r => r.Cell(1).GetString() == product.Name);
        Assert.Equal(2, row.Cell(2).GetValue<int>());
        Assert.Equal(180m, row.Cell(3).GetValue<decimal>());
        Assert.Contains(book.Worksheet("Satışlar").RowsUsed().Skip(1), r => r.Cell(1).GetValue<int>() == order.Id && r.Cell(10).GetString() == "Kredi kartı");
        Assert.Contains(book.Worksheet("Giderler").RowsUsed(), r => r.Cell(5).GetString() == "su faturası" && r.Cell(2).GetString() == "Su");

        var waiter = await factory.LoginAsync(UserRole.Waiter);
        Assert.Equal(HttpStatusCode.Forbidden, (await waiter.GetAsync($"/api/export/report.xlsx?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}")).StatusCode);
    }

    private static async Task<T> Post<T>(HttpClient client, string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"{url}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(OrderFlowTests.Json))!;
    }
}
