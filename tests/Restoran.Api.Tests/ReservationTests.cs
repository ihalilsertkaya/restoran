using System.Net;
using System.Net.Http.Json;
using Restoran.Api.Common;
using Restoran.Api.Domain;
using Restoran.Api.Features.Reservations;

namespace Restoran.Api.Tests;

public class ReservationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private record TableIdOnly(int Id);

    [Fact]
    public async Task Waiter_books_table_and_overlapping_booking_is_refused()
    {
        var admin = await factory.LoginAsync(UserRole.Admin);
        var waiter = await factory.LoginAsync(UserRole.Waiter);
        var table = await Post<TableIdOnly>(admin, "/api/tables", new { name = $"R{Guid.NewGuid():N}"[..8] });
        var day = DateOnly.FromDateTime(LocalTime.FromUtc(DateTime.UtcNow)).AddDays(3);

        var booked = await Post<ReservationResponse>(waiter, "/api/reservations",
            new { date = day, time = "20:00", partySize = 4, name = "Kaya ailesi", phone = "0532 000 00 00", tableId = table.Id, note = "Doğum günü" });
        Assert.Equal(ReservationStatus.Booked, booked.Status);
        Assert.Equal(new TimeOnly(20, 0), TimeOnly.FromDateTime(LocalTime.FromUtc(booked.At)));
        Assert.Equal("Garson", booked.CreatedBy);

        var clash = await waiter.PostAsJsonAsync("/api/reservations", new { date = day, time = "21:30", partySize = 2, name = "Başka", tableId = table.Id });
        Assert.Equal(HttpStatusCode.BadRequest, clash.StatusCode);
        Assert.Contains("Kaya ailesi", await clash.Content.ReadAsStringAsync());

        // İptal edilince masa yeniden alınabilir; tekrar "rezerve" yapılırsa çakışma kontrol edilir.
        await Post<ReservationResponse>(waiter, $"/api/reservations/{booked.Id}/status", new { status = "Cancelled" });
        var second = await Post<ReservationResponse>(waiter, "/api/reservations", new { date = day, time = "21:30", partySize = 2, name = "Başka", tableId = table.Id });
        var revive = await waiter.PostAsJsonAsync($"/api/reservations/{booked.Id}/status", new { status = "Booked" });
        Assert.Equal(HttpStatusCode.BadRequest, revive.StatusCode);

        var list = await waiter.GetFromJsonAsync<List<ReservationResponse>>($"/api/reservations?from={day:yyyy-MM-dd}", OrderFlowTests.Json);
        Assert.Equal([booked.Id, second.Id], list!.Select(r => r.Id));
        Assert.Empty((await waiter.GetFromJsonAsync<List<ReservationResponse>>($"/api/reservations?from={day.AddDays(1):yyyy-MM-dd}", OrderFlowTests.Json))!);
    }

    private static async Task<T> Post<T>(HttpClient client, string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"{url}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(OrderFlowTests.Json))!;
    }
}
