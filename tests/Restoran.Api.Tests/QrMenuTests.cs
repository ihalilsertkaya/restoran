using System.Net;
using System.Net.Http.Json;
using Restoran.Api.Domain;
using Restoran.Api.Features.Menu;
using Restoran.Api.Features.QrMenu;

namespace Restoran.Api.Tests;

public class QrMenuTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Public_menu_is_anonymous_and_can_be_turned_off()
    {
        var admin = await factory.LoginAsync(UserRole.Admin);
        var category = await Post<CategoryResponse>(admin, "/api/categories", new { name = $"Kategori {Guid.NewGuid():N}" });
        var product = await Post<ProductResponse>(admin, "/api/products", new { name = $"Ayran {Guid.NewGuid():N}"[..14], price = 30m, categoryId = category.Id });
        var anonymous = factory.CreateClient();

        var menu = await anonymous.GetFromJsonAsync<PublicMenu>("/api/public/menu", OrderFlowTests.Json);
        var listed = menu!.Categories.Single(c => c.Id == category.Id).Products.Single();
        Assert.Equal(product.Name, listed.Name);
        Assert.Equal(30m, listed.Price);

        // Ayarlar yalnızca yönetici içindir; menü kapatılınca herkese açık adres 404 döner.
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/settings/qr")).StatusCode);
        var saved = await admin.PutAsJsonAsync("/api/settings/qr", new { enabled = false, baseUrl = "http://192.168.1.20:5000/" });
        saved.EnsureSuccessStatusCode();
        Assert.Equal("http://192.168.1.20:5000", (await saved.Content.ReadFromJsonAsync<QrSettingsResponse>(OrderFlowTests.Json))!.BaseUrl);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync("/api/public/menu")).StatusCode);

        var bad = await admin.PutAsJsonAsync("/api/settings/qr", new { enabled = true, baseUrl = "ftp://x" });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        (await admin.PutAsJsonAsync("/api/settings/qr", new { enabled = true, baseUrl = (string?)null })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync("/api/public/menu")).StatusCode);
    }

    private static async Task<T> Post<T>(HttpClient client, string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"{url}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(OrderFlowTests.Json))!;
    }
}
