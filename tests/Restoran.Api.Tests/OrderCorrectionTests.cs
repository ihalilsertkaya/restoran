using System.Net;
using System.Net.Http.Json;
using Restoran.Api.Domain;
using Restoran.Api.Features.Accounts;
using Restoran.Api.Features.Menu;
using Restoran.Api.Features.Orders;
using Restoran.Api.Features.Reports;
using Restoran.Api.Features.Tables;

namespace Restoran.Api.Tests;

public class OrderCorrectionTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Reason = "Yanlış girildi";

    [Fact]
    public async Task Removing_a_payment_reopens_the_order_and_is_audited()
    {
        var cashier = await factory.LoginAsync(UserRole.Cashier);
        var order = await PaidOrderAsync(cashier, 200m, ("Cash", 120m), ("Card", 80m));
        var cash = order.Payments.Single(p => p.Method == PaymentMethod.Cash);

        var updated = await Post<OrderResponse>(cashier, $"/api/orders/{order.Id}/payments/{cash.Id}/remove", new { reason = Reason });

        Assert.Equal(OrderStatus.Open, updated.Status);
        Assert.Null(updated.ClosedAt);
        Assert.Equal(120m, updated.Remaining);
        Assert.Single(updated.Payments);

        var audit = await cashier.GetFromJsonAsync<List<OrderAuditResponse>>($"/api/orders/{order.Id}/audit", OrderFlowTests.Json);
        var entry = Assert.Single(audit!);
        Assert.Equal(AuditAction.PaymentRemoved, entry.Action);
        Assert.Contains("Nakit", entry.Detail);
        Assert.Contains("yeniden açıldı", entry.Detail);
        Assert.Equal(Reason, entry.Reason);
        Assert.NotNull(entry.User);

        // Kalan tutar yeniden tahsil edilince adisyon tekrar kapanır.
        var paid = await Post<OrderResponse>(cashier, $"/api/orders/{order.Id}/payments", new { amount = 120m, method = "Card" });
        Assert.Equal(OrderStatus.Paid, paid.Status);
    }

    [Fact]
    public async Task Payment_method_can_be_corrected_and_reports_follow()
    {
        var cashier = await factory.LoginAsync(UserRole.Cashier);
        var before = (await cashier.GetFromJsonAsync<DailyReport>("/api/reports/daily", OrderFlowTests.Json))!;
        var order = await PaidOrderAsync(cashier, 75m, ("Cash", 75m));
        var payment = order.Payments.Single();

        var updated = await Post<OrderResponse>(cashier, $"/api/orders/{order.Id}/payments/{payment.Id}/method", new { method = "Card", reason = Reason });

        Assert.Equal(PaymentMethod.Card, updated.Payments.Single().Method);
        Assert.Equal(OrderStatus.Paid, updated.Status);
        var after = (await cashier.GetFromJsonAsync<DailyReport>("/api/reports/daily", OrderFlowTests.Json))!;
        Assert.Equal(before.CardTotal + 75m, after.CardTotal);
        Assert.Equal(before.CashTotal, after.CashTotal);

        var toDebt = await cashier.PostAsJsonAsync($"/api/orders/{order.Id}/payments/{payment.Id}/method", new { method = "Debt", reason = Reason });
        Assert.Equal(HttpStatusCode.BadRequest, toDebt.StatusCode);
    }

    [Fact]
    public async Task Paid_order_can_be_reopened_and_changed()
    {
        var cashier = await factory.LoginAsync(UserRole.Cashier);
        var order = await PaidOrderAsync(cashier, 50m, ("Cash", 50m));

        var reopened = await Post<OrderResponse>(cashier, $"/api/orders/{order.Id}/reopen", new { reason = Reason });
        Assert.Equal(OrderStatus.Open, reopened.Status);
        Assert.Equal(50m, reopened.PaidAmount);

        // Yeniden açılan adisyona ürün eklenebilir.
        var product = reopened.Items.First();
        var changed = await Post<OrderResponse>(cashier, $"/api/orders/{order.Id}/items", new { productId = product.ProductId, quantity = 1 });
        Assert.Equal(50m, changed.Remaining);
    }

    [Fact]
    public async Task Reopening_a_table_order_is_refused_when_the_table_is_taken()
    {
        var admin = await factory.LoginAsync(UserRole.Admin);
        var table = await Post<TableResponse>(admin, "/api/tables", new { name = $"Masa {Guid.NewGuid():N}"[..12], area = "Salon" });
        var product = await ProductAsync(admin, 40m);

        var first = await Post<OrderResponse>(admin, "/api/orders", new { channel = "DineIn", tableId = table.Id });
        await Post<OrderResponse>(admin, $"/api/orders/{first.Id}/items", new { productId = product.Id });
        await Post<OrderResponse>(admin, $"/api/orders/{first.Id}/payments", new { amount = 40m, method = "Cash" });

        var second = await Post<OrderResponse>(admin, "/api/orders", new { channel = "DineIn", tableId = table.Id });

        var reopen = await admin.PostAsJsonAsync($"/api/orders/{first.Id}/reopen", new { reason = Reason });
        Assert.Equal(HttpStatusCode.BadRequest, reopen.StatusCode);
        var remove = await admin.PostAsJsonAsync($"/api/orders/{first.Id}/payments/{(await Get(admin, first.Id)).Payments[0].Id}/remove", new { reason = Reason });
        Assert.Equal(HttpStatusCode.BadRequest, remove.StatusCode);
        Assert.Equal(OrderStatus.Paid, (await Get(admin, first.Id)).Status);
        Assert.Equal(OrderStatus.Open, (await Get(admin, second.Id)).Status);
    }

    [Fact]
    public async Task Refund_cancel_removes_payments_and_debt_and_skips_the_kitchen()
    {
        var cashier = await factory.LoginAsync(UserRole.Cashier);
        var customer = await Post<AccountSummary>(cashier, "/api/accounts", new { kind = "Customer", name = $"Müşteri {Guid.NewGuid():N}"[..16] });
        var admin = await factory.LoginAsync(UserRole.Admin);
        var product = await ProductAsync(admin, 100m);
        var order = await Post<OrderResponse>(cashier, "/api/orders", new { channel = "Takeaway" });
        await Post<OrderResponse>(cashier, $"/api/orders/{order.Id}/items", new { productId = product.Id });
        await Post<OrderResponse>(cashier, $"/api/orders/{order.Id}/payments", new { amount = 30m, method = "Cash" });
        await Post<OrderResponse>(cashier, $"/api/orders/{order.Id}/payments", new { amount = 70m, method = "Debt", accountId = customer.Id });

        var account = await cashier.GetFromJsonAsync<AccountDetail>($"/api/accounts/{customer.Id}", OrderFlowTests.Json);
        Assert.Equal(70m, account!.Account.Balance);

        var cancelled = await Post<OrderResponse>(cashier, $"/api/orders/{order.Id}/refund-cancel", new { reason = "Müşteri iade istedi" });

        Assert.Equal(OrderStatus.Cancelled, cancelled.Status);
        Assert.Empty(cancelled.Payments);
        Assert.All(cancelled.Items, i => Assert.True(i.IsCancelled));
        Assert.False(cancelled.HasKitchenChanges);
        account = await cashier.GetFromJsonAsync<AccountDetail>($"/api/accounts/{customer.Id}", OrderFlowTests.Json);
        Assert.Equal(0m, account!.Account.Balance);

        var audit = await cashier.GetFromJsonAsync<List<OrderAuditResponse>>($"/api/orders/{order.Id}/audit", OrderFlowTests.Json);
        Assert.Contains("Veresiye", Assert.Single(audit!).Detail);

        var again = await cashier.PostAsJsonAsync($"/api/orders/{order.Id}/reopen", new { reason = Reason });
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
    }

    [Fact]
    public async Task Corrections_need_a_reason_and_a_cashier()
    {
        var cashier = await factory.LoginAsync(UserRole.Cashier);
        var order = await PaidOrderAsync(cashier, 20m, ("Cash", 20m));

        var noReason = await cashier.PostAsJsonAsync($"/api/orders/{order.Id}/reopen", new { reason = " " });
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);

        var waiter = await factory.LoginAsync(UserRole.Waiter);
        var forbidden = await waiter.PostAsJsonAsync($"/api/orders/{order.Id}/reopen", new { reason = Reason });
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(OrderStatus.Paid, (await Get(cashier, order.Id)).Status);
    }

    private async Task<OrderResponse> PaidOrderAsync(HttpClient client, decimal price, params (string Method, decimal Amount)[] payments)
    {
        var admin = await factory.LoginAsync(UserRole.Admin);
        var product = await ProductAsync(admin, price);
        var order = await Post<OrderResponse>(client, "/api/orders", new { channel = "Takeaway" });
        await Post<OrderResponse>(client, $"/api/orders/{order.Id}/items", new { productId = product.Id });
        foreach (var (method, amount) in payments)
            order = await Post<OrderResponse>(client, $"/api/orders/{order.Id}/payments", new { amount, method });
        Assert.Equal(OrderStatus.Paid, order.Status);
        return order;
    }

    private static async Task<ProductResponse> ProductAsync(HttpClient admin, decimal price)
    {
        var category = await Post<CategoryResponse>(admin, "/api/categories", new { name = $"Kategori {Guid.NewGuid():N}" });
        return await Post<ProductResponse>(admin, "/api/products", new { name = $"Ürün {Guid.NewGuid():N}", price, categoryId = category.Id });
    }

    private static async Task<OrderResponse> Get(HttpClient client, int id) =>
        (await client.GetFromJsonAsync<OrderResponse>($"/api/orders/{id}", OrderFlowTests.Json))!;

    private static async Task<T> Post<T>(HttpClient client, string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"{url}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(OrderFlowTests.Json))!;
    }
}
