using System.Net;
using System.Net.Http.Json;
using Restoran.Api.Domain;
using Restoran.Api.Features.Menu;
using Restoran.Api.Features.Orders;
using Restoran.Api.Features.Tables;

namespace Restoran.Api.Tests;

public class ProductOptionsDomainTests
{
    private static readonly DateTime Now = new(2026, 11, 22, 12, 0, 0, DateTimeKind.Utc);

    private static Product Pide() => new()
    {
        Id = 7, Name = "Kıymalı Pide", Price = 200m,
        OptionGroups =
        [
            new OptionGroup
            {
                Id = 1, Name = "Porsiyon", IsRequired = true, AllowMultiple = false, SortOrder = 0,
                Options = [new ProductOption { Id = 10, Name = "Tam", PriceDelta = 0 }, new ProductOption { Id = 11, Name = "Yarım", PriceDelta = -60m, SortOrder = 1 }],
            },
            new OptionGroup
            {
                Id = 2, Name = "Ekstra", IsRequired = false, AllowMultiple = true, SortOrder = 1,
                Options = [new ProductOption { Id = 20, Name = "Peynir", PriceDelta = 25m }, new ProductOption { Id = 21, Name = "Yumurta", PriceDelta = 15m, SortOrder = 1 }],
            },
        ],
    };

    [Fact]
    public void Chosen_options_come_back_in_group_order()
    {
        var chosen = Pide().ChooseOptions([21, 11, 20]);

        Assert.Equal(["Yarım", "Peynir", "Yumurta"], chosen.Select(c => c.Name));
    }

    [Fact]
    public void Required_group_must_be_chosen_and_single_group_allows_one()
    {
        var pide = Pide();

        Assert.Throws<DomainException>(() => pide.ChooseOptions([]));            // Porsiyon zorunlu
        Assert.Throws<DomainException>(() => pide.ChooseOptions([20]));          // yine Porsiyon yok
        Assert.Throws<DomainException>(() => pide.ChooseOptions([10, 11]));      // tekli grupta iki seçim
        Assert.Throws<DomainException>(() => pide.ChooseOptions([10, 999]));     // başka üründen / olmayan seçenek
        Assert.Single(pide.ChooseOptions([10]));
    }

    [Fact]
    public void Option_price_differences_are_added_and_snapshotted_on_the_item()
    {
        var pide = Pide();
        var order = Order.Open(OrderChannel.Takeaway, null, null, Now);

        var item = order.AddItem(pide, 2, null, pide.ChooseOptions([11, 20, 21]));

        Assert.Equal(180m, item.UnitPrice);                 // 200 − 60 + 25 + 15
        Assert.Equal("Yarım, Peynir, Yumurta", item.Options);
        Assert.Equal(360m, order.Total);

        pide.Price = 250m;                                  // menü fiyatı değişse de adisyon bozulmaz
        Assert.Equal(180m, item.UnitPrice);
    }

    [Fact]
    public void Same_choices_merge_and_different_choices_stay_separate_lines()
    {
        var pide = Pide();
        var order = Order.Open(OrderChannel.Takeaway, null, null, Now);

        var a = order.AddItem(pide, 1, null, pide.ChooseOptions([10]));
        var b = order.AddItem(pide, 1, null, pide.ChooseOptions([10]));
        var c = order.AddItem(pide, 1, null, pide.ChooseOptions([11]));
        var d = order.AddItem(pide, 1, null, pide.ChooseOptions([10, 20]));

        Assert.Same(a, b);
        Assert.Equal(2, a.Quantity);
        Assert.NotSame(a, c);
        Assert.NotSame(a, d);
        Assert.Equal(3, order.Items.Count);
    }

    [Fact]
    public void Price_never_goes_below_zero()
    {
        var product = new Product { Id = 1, Name = "Çay", Price = 10m };
        var order = Order.Open(OrderChannel.Takeaway, null, null, Now);

        var item = order.AddItem(product, 1, null, [new ChosenOption("Bedava", -50m)]);

        Assert.Equal(0m, item.UnitPrice);
    }
}

public class ProductOptionsApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static object Groups() => new[]
    {
        new
        {
            name = "Porsiyon", isRequired = true, allowMultiple = false,
            options = new[] { new { name = "Tam", priceDelta = 0m }, new { name = "Yarım", priceDelta = -60m } },
        },
        new
        {
            name = "Ekstra", isRequired = false, allowMultiple = true,
            options = new[] { new { name = "Peynir", priceDelta = 25m }, new { name = "Yumurta", priceDelta = 15m } },
        },
    };

    private async Task<(HttpClient Waiter, HttpClient Admin, ProductResponse Product, OrderResponse Order)> SetupAsync()
    {
        var admin = await factory.LoginAsync(UserRole.Admin);
        var category = await Post<CategoryResponse>(admin, "/api/categories", new { name = $"Pide {Guid.NewGuid():N}" });
        var product = await Post<ProductResponse>(admin, "/api/products",
            new { name = "Kıymalı Pide", price = 200m, categoryId = category.Id, optionGroups = Groups() });
        var waiter = await factory.LoginAsync(UserRole.Waiter);
        var order = await Post<OrderResponse>(waiter, "/api/orders", new { channel = "Takeaway" });
        return (waiter, admin, product, order);
    }

    private static int OptionId(ProductResponse p, string name) =>
        p.OptionGroups.SelectMany(g => g.Options).Single(o => o.Name == name).Id;

    [Fact]
    public async Task Menu_returns_option_groups_in_order()
    {
        var (_, admin, product, _) = await SetupAsync();

        var menu = await admin.GetFromJsonAsync<List<CategoryResponse>>("/api/menu", OrderFlowTests.Json);
        var loaded = menu!.SelectMany(c => c.Products).Single(p => p.Id == product.Id);

        Assert.Equal(["Porsiyon", "Ekstra"], loaded.OptionGroups.Select(g => g.Name));
        Assert.True(loaded.OptionGroups[0].IsRequired);
        Assert.True(loaded.OptionGroups[1].AllowMultiple);
        Assert.Equal(["Tam", "Yarım"], loaded.OptionGroups[0].Options.Select(o => o.Name));
        Assert.Equal(-60m, loaded.OptionGroups[0].Options[1].PriceDelta);
    }

    [Fact]
    public async Task Ordering_with_options_prices_and_describes_the_line()
    {
        var (waiter, _, product, order) = await SetupAsync();

        var updated = await Post<OrderResponse>(waiter, $"/api/orders/{order.Id}/items",
            new { productId = product.Id, quantity = 2, optionIds = new[] { OptionId(product, "Yarım"), OptionId(product, "Peynir") } });

        var item = Assert.Single(updated.Items);
        Assert.Equal(165m, item.UnitPrice);                 // 200 − 60 + 25
        Assert.Equal("Yarım, Peynir", item.Options);
        Assert.Equal(330m, updated.Total);

        // Aynı seçim tekrar eklenince satır birleşir, farklı seçim yeni satır olur.
        updated = await Post<OrderResponse>(waiter, $"/api/orders/{order.Id}/items",
            new { productId = product.Id, optionIds = new[] { OptionId(product, "Yarım"), OptionId(product, "Peynir") } });
        Assert.Single(updated.Items);
        Assert.Equal(3, updated.Items[0].Quantity);
        updated = await Post<OrderResponse>(waiter, $"/api/orders/{order.Id}/items",
            new { productId = product.Id, optionIds = new[] { OptionId(product, "Tam") } });
        Assert.Equal(2, updated.Items.Count);
    }

    [Fact]
    public async Task Missing_or_wrong_choices_are_rejected_with_a_clear_message()
    {
        var (waiter, _, product, order) = await SetupAsync();
        var url = $"/api/orders/{order.Id}/items";

        var none = await waiter.PostAsJsonAsync(url, new { productId = product.Id });
        Assert.Equal(HttpStatusCode.BadRequest, none.StatusCode);
        Assert.Contains("Porsiyon", await none.Content.ReadAsStringAsync());

        var two = await waiter.PostAsJsonAsync(url, new { productId = product.Id, optionIds = new[] { OptionId(product, "Tam"), OptionId(product, "Yarım") } });
        Assert.Equal(HttpStatusCode.BadRequest, two.StatusCode);

        var foreign = await waiter.PostAsJsonAsync(url, new { productId = product.Id, optionIds = new[] { OptionId(product, "Tam"), 99999 } });
        Assert.Equal(HttpStatusCode.BadRequest, foreign.StatusCode);
    }

    [Fact]
    public async Task Updating_a_product_keeps_replaces_or_clears_options()
    {
        var (_, admin, product, _) = await SetupAsync();
        var url = $"/api/products/{product.Id}";
        ProductResponse Find(List<CategoryResponse> menu) => menu.SelectMany(c => c.Products).Single(p => p.Id == product.Id);
        Task<List<CategoryResponse>?> Menu() => admin.GetFromJsonAsync<List<CategoryResponse>>("/api/menu", OrderFlowTests.Json);

        // optionGroups gönderilmezse dokunulmaz (eski istemciler / sadece fiyat güncelleme).
        (await admin.PutAsJsonAsync(url, new { name = "Kıymalı Pide", price = 210m, categoryId = product.CategoryId })).EnsureSuccessStatusCode();
        Assert.Equal(2, Find((await Menu())!).OptionGroups.Count);

        var one = new[] { new { name = "Sos", isRequired = false, allowMultiple = false, options = new[] { new { name = "Acı", priceDelta = 0m } } } };
        (await admin.PutAsJsonAsync(url, new { name = "Kıymalı Pide", price = 210m, categoryId = product.CategoryId, optionGroups = one })).EnsureSuccessStatusCode();
        Assert.Equal(["Sos"], Find((await Menu())!).OptionGroups.Select(g => g.Name));

        (await admin.PutAsJsonAsync(url, new { name = "Kıymalı Pide", price = 210m, categoryId = product.CategoryId, optionGroups = Array.Empty<object>() })).EnsureSuccessStatusCode();
        Assert.Empty(Find((await Menu())!).OptionGroups);
    }

    [Fact]
    public async Task Invalid_option_definitions_and_roles_are_rejected()
    {
        var (waiter, admin, product, _) = await SetupAsync();
        object Body(object groups) => new { name = "X", price = 1m, categoryId = product.CategoryId, optionGroups = groups };

        var empty = new[] { new { name = "Boş", isRequired = false, allowMultiple = false, options = Array.Empty<object>() } };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/products", Body(empty))).StatusCode);

        var duplicate = new[] { new { name = "G", isRequired = false, allowMultiple = false, options = new[] { new { name = "A", priceDelta = 0m }, new { name = "a", priceDelta = 5m } } } };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/products", Body(duplicate))).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await waiter.PostAsJsonAsync("/api/products", Body(Groups()))).StatusCode);
    }

    [Fact]
    public async Task Quick_notes_have_defaults_are_cleaned_up_and_only_admin_changes_them()
    {
        var waiter = await factory.LoginAsync(UserRole.Waiter);
        var admin = await factory.LoginAsync(UserRole.Admin);

        var defaults = await waiter.GetFromJsonAsync<List<string>>("/api/settings/quick-notes");
        Assert.Contains("Acılı", defaults!);
        Assert.Equal(HttpStatusCode.Forbidden, (await waiter.PutAsJsonAsync("/api/settings/quick-notes", new { notes = new[] { "x" } })).StatusCode);

        var saved = await admin.PutAsJsonAsync("/api/settings/quick-notes", new { notes = new[] { "  Soğansız ", "soğansız", "", "Bol limon" } });
        saved.EnsureSuccessStatusCode();
        Assert.Equal(["Soğansız", "Bol limon"], await waiter.GetFromJsonAsync<List<string>>("/api/settings/quick-notes"));

        var tooLong = await admin.PutAsJsonAsync("/api/settings/quick-notes", new { notes = new[] { new string('a', 41) } });
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);

        await admin.PutAsJsonAsync("/api/settings/quick-notes", new { notes = Array.Empty<string>() });
        Assert.Empty((await waiter.GetFromJsonAsync<List<string>>("/api/settings/quick-notes"))!);
    }

    private static async Task<T> Post<T>(HttpClient client, string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body);
        Assert.True(response.IsSuccessStatusCode, $"{url} → {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(OrderFlowTests.Json))!;
    }
}
