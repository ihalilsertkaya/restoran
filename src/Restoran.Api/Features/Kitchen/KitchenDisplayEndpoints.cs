using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Kitchen;

public record KitchenTicketLineResponse(int Quantity, string ProductName, string? Options, string? Note);

public record KitchenTicketResponse(int Id, int OrderId, string Title, DateTime CreatedAt, string? Waiter, string? Note, DateTime? ReadyAt, IReadOnlyList<KitchenTicketLineResponse> Lines);

/// <summary>Mutfak ekranı: bekleyen fişler, "Hazır" ve geri alma. Mutfaktaki tablet herhangi bir kullanıcıyla açılabilir.</summary>
public static class KitchenDisplayEndpoints
{
    /// <summary>Hazır denen fiş bu süre boyunca "son hazırlananlar"da görünür (yanlışlıkla basılırsa geri alınabilsin).</summary>
    private static readonly TimeSpan RecentlyReady = TimeSpan.FromMinutes(15);

    public static void MapKitchenDisplayEndpoints(this IEndpointRouteBuilder api)
    {
        var kitchen = api.MapGroup("/kitchen/tickets").WithTags("Mutfak ekranı").RequireAuthorization();
        kitchen.MapGet("/", List);
        kitchen.MapPost("/{id:int}/ready", (int id, AppDbContext db, TimeProvider clock, CancellationToken ct) =>
            SetReadyAsync(db, id, clock.GetUtcNow().UtcDateTime, ct));
        kitchen.MapPost("/{id:int}/recall", (int id, AppDbContext db, CancellationToken ct) => SetReadyAsync(db, id, null, ct));
    }

    private static async Task<Ok<List<KitchenTicketResponse>>> List(AppDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var since = clock.GetUtcNow().UtcDateTime - RecentlyReady;
        var tickets = await db.KitchenTickets.AsNoTracking().Include(t => t.Lines)
            .Where(t => t.ReadyAt == null || t.ReadyAt >= since)
            .OrderBy(t => t.CreatedAt).ThenBy(t => t.Id)
            .Take(200)
            .ToListAsync(ct);
        return TypedResults.Ok(tickets.Select(ToResponse).ToList());
    }

    private static async Task<Results<Ok<KitchenTicketResponse>, NotFound>> SetReadyAsync(AppDbContext db, int id, DateTime? readyAt, CancellationToken ct)
    {
        var ticket = await db.KitchenTickets.Include(t => t.Lines).FirstOrDefaultAsync(t => t.Id == id, ct);
        if (ticket is null)
            return TypedResults.NotFound();
        ticket.ReadyAt = readyAt;
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(ToResponse(ticket));
    }

    private static KitchenTicketResponse ToResponse(KitchenTicket t) => new(
        t.Id, t.OrderId, t.Title, t.CreatedAt, t.Waiter, t.Note, t.ReadyAt,
        t.Lines.OrderByDescending(l => l.Quantity).ThenBy(l => l.Id).Select(l => new KitchenTicketLineResponse(l.Quantity, l.ProductName, l.Options, l.Note)).ToList());
}
