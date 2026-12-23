using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Reservations;

/// <summary>Date ve Time restoranın yerel saatidir.</summary>
public record ReservationRequest(
    DateOnly Date,
    TimeOnly Time,
    [Range(1, 200)] int PartySize,
    [Required, MaxLength(100)] string Name,
    [MaxLength(30)] string? Phone,
    int? TableId,
    [MaxLength(300)] string? Note);

public record ReservationStatusRequest(ReservationStatus Status);

public record ReservationResponse(
    int Id, DateTime At, int PartySize, string Name, string? Phone, int? TableId, string? TableName, string? Note,
    ReservationStatus Status, string? CreatedBy);

/// <summary>Rezervasyonlar: her rol görür ve ekler (telefonu kim açarsa).</summary>
public static class ReservationEndpoints
{
    /// <summary>Aynı masaya bu süreden yakın iki rezervasyon alınmaz.</summary>
    private static readonly TimeSpan TableGap = TimeSpan.FromHours(2);

    public static void MapReservationEndpoints(this IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/reservations").WithTags("Rezervasyon").RequireAuthorization();
        group.MapGet("/", List);
        group.MapPost("/", Create);
        group.MapPut("/{id:int}", Update);
        group.MapPost("/{id:int}/status", SetStatus);
    }

    /// <summary>from–to arasındaki (yerel tarih) rezervasyonlar; verilmezse bugün.</summary>
    private static async Task<Ok<List<ReservationResponse>>> List(AppDbContext db, TimeProvider clock, CancellationToken ct, DateOnly? from = null, DateOnly? to = null)
    {
        var today = DateOnly.FromDateTime(LocalTime.Now(clock));
        var start = Utc(from ?? today, TimeOnly.MinValue);
        var end = Utc((to ?? from ?? today).AddDays(1), TimeOnly.MinValue);
        var list = await db.Reservations.AsNoTracking().Include(r => r.Table)
            .Where(r => r.At >= start && r.At < end)
            .OrderBy(r => r.At).ThenBy(r => r.Id)
            .ToListAsync(ct);
        return TypedResults.Ok(list.Select(ToResponse).ToList());
    }

    private static async Task<Ok<ReservationResponse>> Create(ReservationRequest request, AppDbContext db, ClaimsPrincipal user, TimeProvider clock, CancellationToken ct)
    {
        var reservation = new Reservation { Name = "", CreatedAt = clock.GetUtcNow().UtcDateTime, CreatedBy = user.Identity?.Name, Status = ReservationStatus.Booked };
        await ApplyAsync(db, reservation, request, ct);
        db.Reservations.Add(reservation);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(ToResponse(reservation));
    }

    private static async Task<Results<Ok<ReservationResponse>, NotFound>> Update(int id, ReservationRequest request, AppDbContext db, CancellationToken ct)
    {
        var reservation = await db.Reservations.FindAsync([id], ct);
        if (reservation is null)
            return TypedResults.NotFound();
        await ApplyAsync(db, reservation, request, ct);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(ToResponse(reservation));
    }

    private static async Task<Results<Ok<ReservationResponse>, NotFound>> SetStatus(int id, ReservationStatusRequest request, AppDbContext db, CancellationToken ct)
    {
        if (!Enum.IsDefined(request.Status))
            throw new DomainException("Geçersiz durum.");
        var reservation = await db.Reservations.Include(r => r.Table).FirstOrDefaultAsync(r => r.Id == id, ct);
        if (reservation is null)
            return TypedResults.NotFound();
        if (request.Status == ReservationStatus.Booked && reservation.TableId is int tableId)
            await EnsureTableFreeAsync(db, tableId, reservation.At, reservation.Id, ct);
        reservation.Status = request.Status;
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(ToResponse(reservation));
    }

    private static async Task ApplyAsync(AppDbContext db, Reservation r, ReservationRequest request, CancellationToken ct)
    {
        var at = Utc(request.Date, request.Time);
        DiningTable? table = null;
        if (request.TableId is int tableId)
        {
            table = await db.Tables.FindAsync([tableId], ct) ?? throw new DomainException("Masa bulunamadı.");
            if (r.Status == ReservationStatus.Booked)
                await EnsureTableFreeAsync(db, tableId, at, r.Id, ct);
        }
        r.At = at;
        r.PartySize = request.PartySize;
        r.Name = request.Name.Trim();
        r.Phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim();
        r.TableId = table?.Id;
        r.Table = table;
        r.Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
    }

    private static async Task EnsureTableFreeAsync(AppDbContext db, int tableId, DateTime at, int exceptId, CancellationToken ct)
    {
        var clash = await db.Reservations.AsNoTracking()
            .Where(x => x.TableId == tableId && x.Id != exceptId && x.Status == ReservationStatus.Booked && x.At > at - TableGap && x.At < at + TableGap)
            .OrderBy(x => x.At)
            .FirstOrDefaultAsync(ct);
        if (clash is not null)
            throw new DomainException($"Bu masada {LocalTime.FromUtc(clash.At):dd.MM HH:mm} için {clash.Name} adına rezervasyon var.");
    }

    private static DateTime Utc(DateOnly date, TimeOnly time) =>
        TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(time), LocalTime.Zone);

    private static ReservationResponse ToResponse(Reservation r) =>
        new(r.Id, r.At, r.PartySize, r.Name, r.Phone, r.TableId, r.Table?.Name, r.Note, r.Status, r.CreatedBy);
}
