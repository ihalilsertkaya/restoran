using System.Net;
using System.Net.Http.Json;
using Restoran.Api.Domain;
using Restoran.Api.Features.Accounts;
using Restoran.Api.Features.Menu;
using Restoran.Api.Features.Orders;
using Restoran.Api.Features.Reports;

namespace Restoran.Api.Tests;

public class RoleAndFinanceTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Anonymous_request_is_rejected()
    {
        var response = await factory.CreateClient().GetAsync("/api/tables");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Wrong_pin_is_rejected()
    {
        await factory.LoginAsync(UserRole.Admin); // kurulum yapılsın
        var screen = await factory.CreateClient().GetFromJsonAsync<LoginScreen>("/api/auth/users", OrderFlowTests.Json);

        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { userId = screen!.Users[0].Id, pin = "0000" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Waiter_takes_payment_but_cannot_discount_or_see_finance()
    {
        var waiter = await factory.LoginAsync(UserRole.Waiter);
        var order = await OpenOrderWithItemAsync(waiter, price: 100m);

        var discount = await waiter.PutAsJsonAsync($"/api/orders/{order.Id}/discount", new { kind = "Percent", value = 10 });
        Assert.Equal(HttpStatusCode.Forbidden, discount.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await waiter.GetAsync("/api/accounts?kind=Customer")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await waiter.GetAsync("/api/reports/daily")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await waiter.PostAsJsonAsync("/api/categories", new { name = "X" })).StatusCode);

        var payment = await waiter.PostAsJsonAsync($"/api/orders/{order.Id}/payments", new { amount = 100m, method = "Iban" });
        Assert.Equal(HttpStatusCode.OK, payment.StatusCode);
    }

    [Fact]
    public async Task Debt_goes_to_customer_account_and_collection_clears_it()
    {
        var cashier = await factory.LoginAsync(UserRole.Cashier);
        var order = await OpenOrderWithItemAsync(cashier, price: 250m);
        var customer = await Post<AccountSummary>(cashier, "/api/accounts", new { kind = "Customer", name = "Ahmet Usta" });

        await Post<OrderResponse>(cashier, $"/api/orders/{order.Id}/payments", new { amount = 250m, method = "Debt", accountId = customer.Id });
        var detail = await cashier.GetFromJsonAsync<AccountDetail>($"/api/accounts/{customer.Id}", OrderFlowTests.Json);
        Assert.Equal(250m, detail!.Account.Balance);

        detail = await Post<AccountDetail>(cashier, $"/api/accounts/{customer.Id}/entries", new { kind = "Payment", amount = 250m, method = "Cash" });
        Assert.Equal(0m, detail.Account.Balance);

        var report = await cashier.GetFromJsonAsync<DailyReport>("/api/reports/daily", OrderFlowTests.Json);
        Assert.Equal(250m, report!.DebtTotal);
        Assert.Equal(250m, report.CustomerCollections);
    }

    [Fact]
    public async Task Supplier_purchase_and_payment_update_balance()
    {
        var cashier = await factory.LoginAsync(UserRole.Cashier);
        var supplier = await Post<AccountSummary>(cashier, "/api/accounts", new { kind = "Supplier", name = "Kasap Mehmet" });

        await Post<AccountDetail>(cashier, $"/api/accounts/{supplier.Id}/entries", new { kind = "Charge", amount = 5000m, description = "20 kg kuzu eti" });
        var detail = await Post<AccountDetail>(cashier, $"/api/accounts/{supplier.Id}/entries", new { kind = "Payment", amount = 3000m, method = "Iban" });

        Assert.Equal(2000m, detail.Account.Balance);
        Assert.Equal(2, detail.Entries.Count);
    }

    private async Task<OrderResponse> OpenOrderWithItemAsync(HttpClient client, decimal price)
    {
        var admin = await factory.LoginAsync(UserRole.Admin);
        var category = await Post<CategoryResponse>(admin, "/api/categories", new { name = $"Kategori {Guid.NewGuid():N}" });
        var product = await Post<ProductResponse>(admin, "/api/products", new { name = "Ürün", price, categoryId = category.Id });

        var order = await Post<OrderResponse>(client, "/api/orders", new { channel = "Takeaway" });
        return await Post<OrderResponse>(client, $"/api/orders/{order.Id}/items", new { productId = product.Id });
    }

    private static async Task<T> Post<T>(HttpClient client, string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body);
        Assert.True(response.IsSuccessStatusCode, $"{url} → {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(OrderFlowTests.Json))!;
    }

    private record LoginScreen(bool NeedsSetup, List<UserRow> Users);

    private record UserRow(int Id, string Name);
}
