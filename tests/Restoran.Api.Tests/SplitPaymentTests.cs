using System.Net;
using System.Net.Http.Json;
using Restoran.Api.Domain;
using Restoran.Api.Features.Accounts;
using Restoran.Api.Features.Menu;
using Restoran.Api.Features.Orders;
using Restoran.Api.Features.Tables;

namespace Restoran.Api.Tests;

/// <summary>Ürüne göre öde (hesap bölme) uçtan uca.</summary>
public class SplitPaymentTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private record Setup(HttpClient Client, OrderResponse Order, int KebapItem, int AyranItem);

    /// <summary>Adana ×2 (380) + Ayran ×2 (40) = 840 ₺ bir masa adisyonu.</summary>
    private async Task<Setup> NewOrderAsync(UserRole role = UserRole.Cashier)
    {
        var client = await factory.LoginAsync(role);
        var admin = await factory.LoginAsync(UserRole.Admin);
        var category = await Post<CategoryResponse>(admin, "/api/categories", new { name = $"Yemek {Guid.NewGuid():N}" });
        var kebap = await Post<ProductResponse>(admin, "/api/products", new { name = "Adana", price = 380m, categoryId = category.Id });
        var ayran = await Post<ProductResponse>(admin, "/api/products", new { name = "Ayran", price = 40m, categoryId = category.Id });
        var table = await Post<TableResponse>(admin, "/api/tables", new { name = $"Masa {Guid.NewGuid():N}", area = "Salon" });

        var order = await Post<OrderResponse>(client, "/api/orders", new { channel = "DineIn", tableId = table.Id });
        await Post<OrderResponse>(client, $"/api/orders/{order.Id}/items", new { productId = kebap.Id, quantity = 2 });
        order = await Post<OrderResponse>(client, $"/api/orders/{order.Id}/items", new { productId = ayran.Id, quantity = 2 });
        return new Setup(client, order, order.Items.Single(i => i.ProductName == "Adana").Id, order.Items.Single(i => i.ProductName == "Ayran").Id);
    }

    private static object Items(params (int Id, int Quantity)[] items) => items.Select(i => new { itemId = i.Id, quantity = i.Quantity }).ToArray();

    [Fact]
    public async Task Each_guest_pays_for_their_own_items_until_the_table_closes()
    {
        var s = await NewOrderAsync();
        var url = $"/api/orders/{s.Order.Id}/payments/items";

        var order = await Post<OrderResponse>(s.Client, url, new { method = "Cash", items = Items((s.AyranItem, 2)) });
        Assert.Equal(80m, order.PaidAmount);
        Assert.Equal(2, order.Items.Single(i => i.Id == s.AyranItem).SettledQuantity);
        Assert.Equal(OrderStatus.Open, order.Status);

        order = await Post<OrderResponse>(s.Client, url, new { method = "Card", items = Items((s.KebapItem, 1)) });
        Assert.Equal(460m, order.PaidAmount);
        Assert.Equal(380m, order.Remaining);

        order = await Post<OrderResponse>(s.Client, url, new { method = "Iban", items = Items((s.KebapItem, 1)) });
        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Equal(0m, order.Remaining);
        Assert.Equal(3, order.Payments.Count);
    }

    [Fact]
    public async Task Item_payment_respects_the_discount()
    {
        var s = await NewOrderAsync();
        await s.Client.PutAsJsonAsync($"/api/orders/{s.Order.Id}/discount", new { kind = "Percent", value = 10 }); // 756

        var order = await Post<OrderResponse>(s.Client, $"/api/orders/{s.Order.Id}/payments/items",
            new { method = "Cash", items = Items((s.AyranItem, 2)) });

        Assert.Equal(72m, order.PaidAmount); // 80 ₺'nin %10 indirimlisi
    }

    [Fact]
    public async Task Paid_items_are_protected_and_bad_selections_are_explained()
    {
        var s = await NewOrderAsync();
        var url = $"/api/orders/{s.Order.Id}/payments/items";
        await Post<OrderResponse>(s.Client, url, new { method = "Cash", items = Items((s.AyranItem, 2)) });

        Assert.Equal(HttpStatusCode.BadRequest, (await s.Client.DeleteAsync($"/api/orders/{s.Order.Id}/items/{s.AyranItem}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Client.PostAsync($"/api/orders/{s.Order.Id}/products/{s.Order.Items.Single(i => i.Id == s.AyranItem).ProductId}/remove-one", null)).StatusCode);

        var tooMany = await s.Client.PostAsJsonAsync(url, new { method = "Cash", items = Items((s.AyranItem, 1)) });
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
        Assert.Contains("ödenmemiş", await tooMany.Content.ReadAsStringAsync());

        var empty = await s.Client.PostAsJsonAsync(url, new { method = "Cash", items = Array.Empty<object>() });
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);

        // Yeni ürün eklenince onun da ayrı ödenebilir: ödenmiş ürüne dokunmadan.
        var after = await s.Client.GetFromJsonAsync<OrderResponse>($"/api/orders/{s.Order.Id}", OrderFlowTests.Json);
        Assert.Equal(80m, after!.PaidAmount);
        Assert.Equal(760m, after.Remaining);
    }

    [Fact]
    public async Task Item_debt_goes_to_the_customer_and_waiters_cannot_use_it()
    {
        var s = await NewOrderAsync();
        var customer = await Post<AccountSummary>(s.Client, "/api/accounts", new { kind = "Customer", name = $"Veli {Guid.NewGuid():N}" });

        await Post<OrderResponse>(s.Client, $"/api/orders/{s.Order.Id}/payments/items",
            new { method = "Debt", accountId = customer.Id, items = Items((s.KebapItem, 1)) });
        var detail = await s.Client.GetFromJsonAsync<AccountDetail>($"/api/accounts/{customer.Id}", OrderFlowTests.Json);
        Assert.Equal(380m, detail!.Account.Balance);

        var waiter = await factory.LoginAsync(UserRole.Waiter);
        var denied = await waiter.PostAsJsonAsync($"/api/orders/{s.Order.Id}/payments/items",
            new { method = "Debt", accountId = customer.Id, items = Items((s.AyranItem, 1)) });
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        // Garson nakit/kart ile ürüne göre ödeme alabilir.
        var cash = await waiter.PostAsJsonAsync($"/api/orders/{s.Order.Id}/payments/items", new { method = "Cash", items = Items((s.AyranItem, 1)) });
        Assert.Equal(HttpStatusCode.OK, cash.StatusCode);
    }

    private static async Task<T> Post<T>(HttpClient client, string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body);
        Assert.True(response.IsSuccessStatusCode, $"{url}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(OrderFlowTests.Json))!;
    }
}
