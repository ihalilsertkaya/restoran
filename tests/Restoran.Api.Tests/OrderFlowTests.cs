using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Restoran.Api.Domain;
using Restoran.Api.Features.Menu;
using Restoran.Api.Features.Orders;
using Restoran.Api.Features.Reports;
using Restoran.Api.Features.Tables;

namespace Restoran.Api.Tests;

public class OrderFlowTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private HttpClient _client = null!;

    public async Task InitializeAsync() => _client = await factory.LoginAsync(UserRole.Admin);

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Table_order_from_open_to_paid()
    {
        var category = await PostAsync<CategoryResponse>("/api/categories", new { name = "Ana Yemekler" });
        var kebap = await PostAsync<ProductResponse>("/api/products", new { name = "Adana", price = 380m, categoryId = category.Id });
        var ayran = await PostAsync<ProductResponse>("/api/products", new { name = "Ayran", price = 40m, categoryId = category.Id });
        var table = await PostAsync<TableResponse>("/api/tables", new { name = "Masa 1", area = "Salon" });

        var order = await PostAsync<OrderResponse>("/api/orders", new { channel = "DineIn", tableId = table.Id });
        await PostAsync<OrderResponse>($"/api/orders/{order.Id}/items", new { productId = kebap.Id, quantity = 2 });
        order = await PostAsync<OrderResponse>($"/api/orders/{order.Id}/items", new { productId = ayran.Id, quantity = 2, note = "soğuk" });
        Assert.Equal(840m, order.Total);

        var tables = await _client.GetFromJsonAsync<List<TableResponse>>("/api/tables", Json);
        Assert.Equal(order.Id, tables!.Single(t => t.Id == table.Id).OpenOrderId);

        var secondOrder = await _client.PostAsJsonAsync("/api/orders", new { channel = "DineIn", tableId = table.Id });
        Assert.Equal(HttpStatusCode.BadRequest, secondOrder.StatusCode);

        await PostAsync<OrderResponse>($"/api/orders/{order.Id}/payments", new { amount = 500m, method = "Cash" });
        order = await PostAsync<OrderResponse>($"/api/orders/{order.Id}/payments", new { amount = 340m, method = "Card" });
        Assert.Equal("Paid", order.Status.ToString());
        Assert.Equal(0m, order.Remaining);

        tables = await _client.GetFromJsonAsync<List<TableResponse>>("/api/tables", Json);
        Assert.Null(tables!.Single(t => t.Id == table.Id).OpenOrderId);

        var report = await _client.GetFromJsonAsync<DailyReport>("/api/reports/daily", Json);
        Assert.Equal(500m, report!.CashTotal);
        Assert.Equal(340m, report.CardTotal);
        Assert.Equal(2, report.TopProducts.Single(p => p.ProductName == "Adana").Quantity);
    }

    [Fact]
    public async Task Business_rule_violation_returns_problem_details()
    {
        var category = await PostAsync<CategoryResponse>("/api/categories", new { name = "İçecekler" });
        var cola = await PostAsync<ProductResponse>("/api/products", new { name = "Kola", price = 60m, categoryId = category.Id });
        var order = await PostAsync<OrderResponse>("/api/orders", new { channel = "Takeaway" });
        await PostAsync<OrderResponse>($"/api/orders/{order.Id}/items", new { productId = cola.Id });

        var response = await _client.PostAsJsonAsync($"/api/orders/{order.Id}/payments", new { amount = 100m, method = "Cash" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("kalan tutardan", problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Invalid_request_is_rejected_by_validation()
    {
        var response = await _client.PostAsJsonAsync("/api/categories", new { name = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private async Task<T> PostAsync<T>(string url, object body)
    {
        var response = await _client.PostAsJsonAsync(url, body);
        Assert.True(response.IsSuccessStatusCode, $"{url} → {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }
}
