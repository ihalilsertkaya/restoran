using System.Net;
using System.Net.Http.Json;
using Restoran.Api.Common;
using Restoran.Api.Domain;
using Restoran.Api.Features.Menu;
using Restoran.Api.Features.Orders;
using Restoran.Api.Features.Reports;

namespace Restoran.Api.Tests;

public class PeriodReportTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, LocalTime.Zone));

    [Fact]
    public async Task Period_report_breaks_down_days_channels_and_hours()
    {
        var cashier = await factory.LoginAsync(UserRole.Cashier);
        var admin = await factory.LoginAsync(UserRole.Admin);
        var from = Today.AddDays(-6);
        var url = $"/api/reports/period?from={from:yyyy-MM-dd}&to={Today:yyyy-MM-dd}";
        var before = (await cashier.GetFromJsonAsync<PeriodReportResponse>(url, OrderFlowTests.Json))!.Report;

        var category = await Post<CategoryResponse>(admin, "/api/categories", new { name = $"Kategori {Guid.NewGuid():N}" });
        var product = await Post<ProductResponse>(admin, "/api/products", new { name = $"Ürün {Guid.NewGuid():N}", price = 60m, categoryId = category.Id });

        var takeaway = await Post<OrderResponse>(cashier, "/api/orders", new { channel = "Takeaway" });
        await Post<OrderResponse>(cashier, $"/api/orders/{takeaway.Id}/items", new { productId = product.Id, quantity = 2 });
        await Post<OrderResponse>(cashier, $"/api/orders/{takeaway.Id}/payments", new { amount = 120m, method = "Card" });

        var response = (await cashier.GetFromJsonAsync<PeriodReportResponse>(url, OrderFlowTests.Json))!;
        var r = response.Report;

        Assert.Equal(7, r.Days.Count);
        Assert.Equal(from, r.Days[0].Date);
        Assert.Equal(before.Total + 120m, r.Total);
        Assert.Equal(before.CardTotal + 120m, r.CardTotal);
        Assert.Equal(before.PaidOrderCount + 1, r.PaidOrderCount);

        var today = r.Days.Single(d => d.Date == Today);
        Assert.Equal(before.Days.Single(d => d.Date == Today).Total + 120m, today.Total);

        var channel = r.ByChannel.Single(c => c.Channel == OrderChannel.Takeaway);
        var channelBefore = before.ByChannel.SingleOrDefault(c => c.Channel == OrderChannel.Takeaway);
        Assert.Equal((channelBefore?.Total ?? 0) + 120m, channel.Total);

        Assert.Equal(24, r.ByHour.Count);
        Assert.Equal(r.Total, r.ByHour.Sum(h => h.Total));

        var item = Assert.Single(r.TopProducts, p => p.ProductName == product.Name);
        Assert.Equal(2, item.Quantity);

        Assert.Equal(from.AddDays(-7), response.PreviousFrom);
        Assert.Equal(from.AddDays(-1), response.PreviousTo);
        Assert.Equal(0m, response.PreviousTotal);
    }

    [Fact]
    public async Task Period_report_rejects_bad_ranges()
    {
        var cashier = await factory.LoginAsync(UserRole.Cashier);
        var reversed = await cashier.GetAsync($"/api/reports/period?from={Today:yyyy-MM-dd}&to={Today.AddDays(-1):yyyy-MM-dd}");
        Assert.Equal(HttpStatusCode.BadRequest, reversed.StatusCode);
        var tooLong = await cashier.GetAsync($"/api/reports/period?from={Today.AddDays(-400):yyyy-MM-dd}&to={Today:yyyy-MM-dd}");
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);

        var waiter = await factory.LoginAsync(UserRole.Waiter);
        var forbidden = await waiter.GetAsync($"/api/reports/period?from={Today:yyyy-MM-dd}&to={Today:yyyy-MM-dd}");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    private static async Task<T> Post<T>(HttpClient client, string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"{url}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(OrderFlowTests.Json))!;
    }
}
