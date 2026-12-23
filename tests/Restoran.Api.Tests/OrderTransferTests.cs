using System.Net;
using System.Net.Http.Json;
using Restoran.Api.Domain;
using Restoran.Api.Features.Menu;
using Restoran.Api.Features.Orders;
using Restoran.Api.Features.Tables;

namespace Restoran.Api.Tests;

public class OrderTransferTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Some_items_move_to_a_free_table_and_a_new_order_opens_there()
    {
        var admin = await factory.LoginAsync(UserRole.Admin);
        var waiter = await factory.LoginAsync(UserRole.Waiter);
        var (a, b) = (await TableAsync(admin), await TableAsync(admin));
        var kebab = await ProductAsync(admin, 300m);
        var ayran = await ProductAsync(admin, 40m);

        var order = await Post<OrderResponse>(waiter, "/api/orders", new { channel = "DineIn", tableId = a.Id });
        await Post<OrderResponse>(waiter, $"/api/orders/{order.Id}/items", new { productId = kebab.Id, quantity = 2 });
        await Post<OrderResponse>(waiter, $"/api/orders/{order.Id}/items", new { productId = ayran.Id, quantity = 3 });
        order = await Get(waiter, order.Id);
        var kebabItem = order.Items.Single(i => i.ProductId == kebab.Id);
        var ayranItem = order.Items.Single(i => i.ProductId == ayran.Id);

        var result = await Post<TransferResponse>(waiter, $"/api/orders/{order.Id}/transfer", new
        {
            targetTableId = b.Id,
            items = new[] { new { itemId = kebabItem.Id, quantity = 1 }, new { itemId = ayranItem.Id, quantity = 3 } },
        });

        Assert.Equal(b.Id, result.Target.TableId);
        Assert.Equal(420m, result.Target.Total);
        Assert.NotNull(result.Source);
        Assert.Equal(300m, result.Source!.Total);
        Assert.Single(result.Source.Items);
        Assert.Equal(1, result.Source.Items[0].Quantity);
    }

    [Fact]
    public async Task Items_already_sent_to_the_kitchen_are_not_printed_again_after_a_move()
    {
        var admin = await factory.LoginAsync(UserRole.Admin);
        var (a, b) = (await TableAsync(admin), await TableAsync(admin));
        var product = await ProductAsync(admin, 50m);

        // Kapalı modda eklenen ürünler "mutfağa gitmiş" sayılır.
        (await admin.PutAsJsonAsync("/api/settings/kitchen", new { mode = "Off" })).EnsureSuccessStatusCode();
        var order = await Post<OrderResponse>(admin, "/api/orders", new { channel = "DineIn", tableId = a.Id });
        order = await Post<OrderResponse>(admin, $"/api/orders/{order.Id}/items", new { productId = product.Id, quantity = 2 });
        (await admin.PutAsJsonAsync("/api/settings/kitchen", new { mode = "Manual" })).EnsureSuccessStatusCode();

        var result = await Post<TransferResponse>(admin, $"/api/orders/{order.Id}/transfer",
            new { targetTableId = b.Id, items = new[] { new { itemId = order.Items[0].Id, quantity = 1 } } });

        Assert.False(result.Target.HasKitchenChanges);
        Assert.False(result.Source!.HasKitchenChanges);
    }

    [Fact]
    public async Task Merge_moves_everything_and_removes_the_empty_order()
    {
        var admin = await factory.LoginAsync(UserRole.Admin);
        var (a, b) = (await TableAsync(admin), await TableAsync(admin));
        var product = await ProductAsync(admin, 100m);

        var first = await Post<OrderResponse>(admin, "/api/orders", new { channel = "DineIn", tableId = a.Id });
        await Post<OrderResponse>(admin, $"/api/orders/{first.Id}/items", new { productId = product.Id, quantity = 2 });
        var second = await Post<OrderResponse>(admin, "/api/orders", new { channel = "DineIn", tableId = b.Id });
        await Post<OrderResponse>(admin, $"/api/orders/{second.Id}/items", new { productId = product.Id });

        var result = await Post<TransferResponse>(admin, $"/api/orders/{first.Id}/merge", new { targetTableId = b.Id });

        Assert.Null(result.Source);
        Assert.Equal(second.Id, result.Target.Id);
        Assert.Equal(300m, result.Target.Total);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/orders/{first.Id}")).StatusCode);
        var tables = await admin.GetFromJsonAsync<List<TableResponse>>("/api/tables", OrderFlowTests.Json);
        Assert.Null(tables!.Single(t => t.Id == a.Id).OpenOrderId);
    }

    [Fact]
    public async Task Paid_orders_cannot_be_merged_and_paid_amount_is_protected()
    {
        var admin = await factory.LoginAsync(UserRole.Admin);
        var (a, b) = (await TableAsync(admin), await TableAsync(admin));
        var product = await ProductAsync(admin, 100m);

        var first = await Post<OrderResponse>(admin, "/api/orders", new { channel = "DineIn", tableId = a.Id });
        first = await Post<OrderResponse>(admin, $"/api/orders/{first.Id}/items", new { productId = product.Id, quantity = 2 });
        await Post<OrderResponse>(admin, $"/api/orders/{first.Id}/payments", new { amount = 150m, method = "Cash" });
        var second = await Post<OrderResponse>(admin, "/api/orders", new { channel = "DineIn", tableId = b.Id });

        var merge = await admin.PostAsJsonAsync($"/api/orders/{first.Id}/merge", new { targetTableId = b.Id });
        Assert.Equal(HttpStatusCode.BadRequest, merge.StatusCode);

        // 150 alınmış; 1 ürün (100) taşınırsa toplam 100'e düşer → engellenir.
        var item = first.Items.Single();
        var transfer = await admin.PostAsJsonAsync($"/api/orders/{first.Id}/transfer", new { targetTableId = b.Id, items = new[] { new { itemId = item.Id, quantity = 1 } } });
        Assert.Equal(HttpStatusCode.BadRequest, transfer.StatusCode);
        Assert.Equal(200m, (await Get(admin, first.Id)).Total);
        Assert.Empty((await Get(admin, second.Id)).Items);
    }

    private static async Task<TableResponse> TableAsync(HttpClient admin) =>
        await Post<TableResponse>(admin, "/api/tables", new { name = $"M{Guid.NewGuid():N}"[..10], area = "Salon" });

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
