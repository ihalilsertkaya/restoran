using System.Net;
using System.Net.Http.Json;
using Restoran.Api.Domain;
using Restoran.Api.Features.Menu;
using Restoran.Api.Features.Orders;
using Restoran.Api.Features.Printing;

namespace Restoran.Api.Tests;

public class KitchenModeTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Default_is_manual_and_only_admin_can_change_it()
    {
        var waiter = await factory.LoginAsync(UserRole.Waiter);
        var mode = await waiter.GetFromJsonAsync<KitchenSettings>("/api/settings/kitchen", OrderFlowTests.Json);
        Assert.Equal(KitchenMode.Manual, mode!.Mode);

        var forbidden = await waiter.PutAsJsonAsync("/api/settings/kitchen", new { mode = "Off" });
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task When_off_changes_never_wait_for_the_kitchen()
    {
        var admin = await factory.LoginAsync(UserRole.Admin);
        var waiter = await factory.LoginAsync(UserRole.Waiter);
        var product = await ProductAsync(admin);

        await SetModeAsync(admin, KitchenMode.Off);
        try
        {
            var order = await Post<OrderResponse>(waiter, "/api/orders", new { channel = "Takeaway" });
            var added = await Post<OrderResponse>(waiter, $"/api/orders/{order.Id}/items", new { productId = product.Id, quantity = 2 });
            Assert.False(added.HasKitchenChanges);
            Assert.All(added.Items, i => Assert.Equal(0, i.KitchenDelta));

            // Yazıcı ayarlı olmasa da "mutfağa gönder" hata vermez, fiş basılmaz.
            var sent = await Post<OrderResponse>(waiter, $"/api/orders/{order.Id}/send-to-kitchen", new { });
            Assert.False(sent.HasKitchenChanges);

            // Tekrar açılınca birikmiş eski ürünler mutfağa gitmez; sadece bundan sonrakiler.
            await SetModeAsync(admin, KitchenMode.Manual);
            var more = await Post<OrderResponse>(waiter, $"/api/orders/{order.Id}/items", new { productId = product.Id });
            Assert.True(more.HasKitchenChanges);
            Assert.Equal(1, more.UnsentCount);
        }
        finally
        {
            await SetModeAsync(admin, KitchenMode.Manual);
        }
    }

    [Fact]
    public async Task Manual_mode_keeps_unsent_items()
    {
        var admin = await factory.LoginAsync(UserRole.Admin);
        var product = await ProductAsync(admin);
        var order = await Post<OrderResponse>(admin, "/api/orders", new { channel = "Takeaway" });
        var added = await Post<OrderResponse>(admin, $"/api/orders/{order.Id}/items", new { productId = product.Id });
        Assert.True(added.HasKitchenChanges);
    }

    private static async Task SetModeAsync(HttpClient admin, KitchenMode mode) =>
        (await admin.PutAsJsonAsync("/api/settings/kitchen", new { mode = mode.ToString() })).EnsureSuccessStatusCode();

    private static async Task<ProductResponse> ProductAsync(HttpClient admin)
    {
        var category = await Post<CategoryResponse>(admin, "/api/categories", new { name = $"Kategori {Guid.NewGuid():N}" });
        return await Post<ProductResponse>(admin, "/api/products", new { name = $"Ürün {Guid.NewGuid():N}", price = 50m, categoryId = category.Id });
    }

    private static async Task<T> Post<T>(HttpClient client, string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"{url}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(OrderFlowTests.Json))!;
    }
}
