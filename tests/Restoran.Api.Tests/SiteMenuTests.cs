using System.Net;
using System.Net.Http.Json;
using Restoran.Api.Domain;
using Restoran.Api.Features.Menu;
using Restoran.Api.Features.SiteMenu;

namespace Restoran.Api.Tests;

public class SiteMenuTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Preview_expands_portion_options_into_rows_like_the_website()
    {
        var admin = await factory.LoginAsync(UserRole.Admin);
        var category = await Post<CategoryResponse>(admin, "/api/categories", new { name = $"Kebaplar {Guid.NewGuid():N}"[..16] });
        var groups = new object[]
        {
            new { name = "Porsiyon", isRequired = true, allowMultiple = false, options = new[] { new { name = "Dürüm", priceDelta = -250m }, new { name = "Porsiyon", priceDelta = 0m } } },
            new { name = "Ekstra", isRequired = false, allowMultiple = true, options = new[] { new { name = "Acı", priceDelta = 0m } } },
        };
        await Post<ProductResponse>(admin, "/api/products", new { name = "Adana Kebap", price = 500m, categoryId = category.Id, optionGroups = groups });
        var ayran = await Post<ProductResponse>(admin, "/api/products", new { name = "Ayran", price = 40m, categoryId = category.Id });
        (await admin.PutAsJsonAsync($"/api/products/{ayran.Id}/availability", new { isAvailable = false })).EnsureSuccessStatusCode();

        var preview = await admin.GetFromJsonAsync<SiteMenuPayload>("/api/settings/site-menu/preview", OrderFlowTests.Json);
        var items = preview!.Categories.Single(c => c.Category == category.Name).Items;
        Assert.Equal(
            [new SiteMenuItem("Adana Kebap - Dürüm", 250m, true), new SiteMenuItem("Adana Kebap - Porsiyon", 500m, true), new SiteMenuItem("Ayran", 40m, false)],
            items);
    }

    [Fact]
    public async Task Php_file_carries_a_secret_that_is_kept_until_renewed()
    {
        var admin = await factory.LoginAsync(UserRole.Admin);
        var first = await admin.GetStringAsync("/api/settings/site-menu/files/guncelle.php");
        var again = await admin.GetStringAsync("/api/settings/site-menu/files/guncelle.php");
        Assert.StartsWith("<?php", first);
        Assert.Matches("const MENU_KEY = '[0-9a-f]{48}';", first);
        Assert.Equal(first, again);
        var key = (await admin.GetFromJsonAsync<SiteMenuKey>("/api/settings/site-menu/key", OrderFlowTests.Json))!.Key;
        Assert.Contains($"'{key}'", first);

        // Yenilenince eski dosya geçersiz olur ve durum "yeni dosyayı yükleyin" der.
        var renewedStatus = await (await admin.PostAsync("/api/settings/site-menu/renew-key", null)).Content.ReadFromJsonAsync<SiteMenuStatus>(OrderFlowTests.Json);
        Assert.Contains("Anahtar yenilendi", renewedStatus!.LastError);
        var renewed = await admin.GetStringAsync("/api/settings/site-menu/files/guncelle.php");
        Assert.NotEqual(first, renewed);
        Assert.DoesNotContain(key, renewed);

        var page = await admin.GetStringAsync("/api/settings/site-menu/files/index.html");
        Assert.Contains("menu.json", page);

        var js = await admin.GetStringAsync("/api/settings/site-menu/files/menu.js");
        Assert.Contains("var menuData", js);

        var status = await admin.GetFromJsonAsync<SiteMenuStatus>("/api/settings/site-menu", OrderFlowTests.Json);
        Assert.True(status!.HasKey);
        var bad = await admin.PutAsJsonAsync("/api/settings/site-menu", new { url = "ftp://x" });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        var cashier = await factory.LoginAsync(UserRole.Cashier);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync("/api/settings/site-menu/files/guncelle.php")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync("/api/settings/site-menu/key")).StatusCode);
    }

    private static async Task<T> Post<T>(HttpClient client, string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"{url}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(OrderFlowTests.Json))!;
    }
}
