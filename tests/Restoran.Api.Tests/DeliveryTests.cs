using System.Net;
using System.Net.Http.Json;
using Restoran.Api.Domain;
using Restoran.Api.Features.Delivery;
using Restoran.Api.Features.Orders;

namespace Restoran.Api.Tests;

public class DeliveryTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("0532 111 22 33", "5321112233")]
    [InlineData("+90 (532) 111-22-33", "5321112233")]
    [InlineData("5321112233", "5321112233")]
    public void Phone_is_normalized(string input, string expected) => Assert.Equal(expected, Customer.NormalizePhone(input));

    [Fact]
    public async Task Phone_order_with_customer_and_courier()
    {
        var waiter = await factory.LoginAsync(UserRole.Waiter);
        var phone = $"0533{Random.Shared.Next(1000000, 9999999)}";
        var lookup = await waiter.GetFromJsonAsync<CustomerLookupResponse>($"/api/customers/lookup?phone={phone}", OrderFlowTests.Json);
        Assert.Null(lookup!.Customer);

        var customer = await Post<CustomerResponse>(waiter, "/api/customers", new { phone, name = "Ayşe Yılmaz", address = "Atatürk Cad. 5", directions = "Eczane üstü" });
        Assert.Equal(Customer.NormalizePhone(phone), customer.Phone);
        var duplicate = await waiter.PostAsJsonAsync("/api/customers", new { phone, name = "Başka" });
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);

        var order = await Post<OrderResponse>(waiter, "/api/orders", new { channel = "Takeaway", customerId = customer.Id });
        Assert.Equal("Ayşe Yılmaz", order.CustomerName);
        Assert.Equal("Atatürk Cad. 5 — Eczane üstü", order.DeliveryAddress);

        var courier = await Post<CourierResponse>(waiter, "/api/couriers", new { name = "Mehmet" });
        order = await Post<OrderResponse>(waiter, $"/api/orders/{order.Id}/courier", new { courierId = courier.Id });
        Assert.Equal("Mehmet", order.CourierName);
        Assert.NotNull(order.DispatchedAt);
        order = await Post<OrderResponse>(waiter, $"/api/orders/{order.Id}/courier", new { courierId = (int?)null });
        Assert.Null(order.DispatchedAt);

        lookup = await waiter.GetFromJsonAsync<CustomerLookupResponse>($"/api/customers/lookup?phone={Uri.EscapeDataString("+90 " + phone[1..])}", OrderFlowTests.Json);
        Assert.Equal(customer.Id, lookup!.Customer!.Id);
        Assert.Contains(lookup.RecentOrders, o => o.Id == order.Id);
    }

    [Fact]
    public async Task Customer_cannot_be_added_to_table_order()
    {
        var admin = await factory.LoginAsync(UserRole.Admin);
        var table = await Post<TableIdOnly>(admin, "/api/tables", new { name = $"M{Guid.NewGuid():N}"[..8] });
        var order = await Post<OrderResponse>(admin, "/api/orders", new { channel = "DineIn", tableId = table.Id });
        var customer = await Post<CustomerResponse>(admin, "/api/customers", new { phone = $"0544{Random.Shared.Next(1000000, 9999999)}", name = "Ali" });
        var response = await admin.PostAsJsonAsync($"/api/orders/{order.Id}/customer", new { customerId = customer.Id });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private record TableIdOnly(int Id);

    private static async Task<T> Post<T>(HttpClient client, string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"{url}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(OrderFlowTests.Json))!;
    }
}
