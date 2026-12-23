using System.Net.Http.Json;
using Restoran.Api.Domain;
using Restoran.Api.Features.Kitchen;
using Restoran.Api.Features.Menu;
using Restoran.Api.Features.Orders;

namespace Restoran.Api.Tests;

public class KitchenDisplayTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Screen_output_creates_tickets_without_a_printer_and_ready_can_be_undone()
    {
        var admin = await factory.LoginAsync(UserRole.Admin);
        var waiter = await factory.LoginAsync(UserRole.Waiter);
        (await admin.PutAsJsonAsync("/api/settings/kitchen", new { mode = "Manual", output = "Screen" })).EnsureSuccessStatusCode();
        var category = await Post<CategoryResponse>(admin, "/api/categories", new { name = $"Kategori {Guid.NewGuid():N}" });
        var product = await Post<ProductResponse>(admin, "/api/products", new { name = $"Lahmacun {Guid.NewGuid():N}"[..16], price = 90m, categoryId = category.Id });

        var order = await Post<OrderResponse>(waiter, "/api/orders", new { channel = "Takeaway", note = "Acısız" });
        order = await Post<OrderResponse>(waiter, $"/api/orders/{order.Id}/items", new { productId = product.Id, quantity = 2, note = "bol limon" });
        var sent = await Post<OrderResponse>(waiter, $"/api/orders/{order.Id}/send-to-kitchen", new { });
        Assert.False(sent.HasKitchenChanges);

        var ticket = (await Tickets(waiter)).Single(t => t.OrderId == order.Id);
        Assert.Equal($"PAKET #{order.Id}", ticket.Title);
        Assert.Equal("Garson", ticket.Waiter);
        Assert.Equal("Acısız", ticket.Note);
        var line = Assert.Single(ticket.Lines);
        Assert.Equal((2, product.Name, "bol limon"), (line.Quantity, line.ProductName, line.Note));

        // Gönderilen ürün iptal edilince ekrana eksi satırlı bir fiş daha düşer.
        (await waiter.DeleteAsync($"/api/orders/{order.Id}/items/{sent.Items[0].Id}")).EnsureSuccessStatusCode();
        await Post<OrderResponse>(waiter, $"/api/orders/{order.Id}/send-to-kitchen", new { });
        var tickets = (await Tickets(waiter)).Where(t => t.OrderId == order.Id).ToList();
        Assert.Equal(2, tickets.Count);
        Assert.Equal(-2, tickets[1].Lines.Single().Quantity);

        var ready = await Post<KitchenTicketResponse>(waiter, $"/api/kitchen/tickets/{ticket.Id}/ready", new { });
        Assert.NotNull(ready.ReadyAt);
        Assert.NotNull((await Tickets(waiter)).Single(t => t.Id == ticket.Id).ReadyAt); // son hazırlananlarda kalır
        var recalled = await Post<KitchenTicketResponse>(waiter, $"/api/kitchen/tickets/{ticket.Id}/recall", new { });
        Assert.Null(recalled.ReadyAt);

        (await admin.PutAsJsonAsync("/api/settings/kitchen", new { mode = "Manual", output = "Printer" })).EnsureSuccessStatusCode();
    }

    private static async Task<List<KitchenTicketResponse>> Tickets(HttpClient client) =>
        (await client.GetFromJsonAsync<List<KitchenTicketResponse>>("/api/kitchen/tickets", OrderFlowTests.Json))!;

    private static async Task<T> Post<T>(HttpClient client, string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"{url}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(OrderFlowTests.Json))!;
    }
}
