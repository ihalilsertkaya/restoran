using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Cash;

public record OpenCashRequest([Range(typeof(decimal), "0", "1000000", ParseLimitsInInvariantCulture = true)] decimal OpeningCash, [MaxLength(300)] string? Note);

public record CashMovementRequest(
    CashMovementKind Kind,
    [Range(typeof(decimal), "0.01", "1000000", ParseLimitsInInvariantCulture = true)] decimal Amount,
    [Required, MinLength(2), MaxLength(200)] string Reason);

public record CloseCashRequest([Range(typeof(decimal), "0", "1000000", ParseLimitsInInvariantCulture = true)] decimal CountedCash, [MaxLength(300)] string? Note);

/// <summary>Olması gereken nakdin kalemleri.</summary>
public record CashBreakdown(
    decimal OpeningCash,
    decimal CashSales,
    decimal CustomerCollections,
    decimal SupplierPayments,
    decimal Expenses,
    decimal MovementsIn,
    decimal MovementsOut,
    decimal ExpectedCash);

public record CashMovementResponse(int Id, CashMovementKind Kind, decimal Amount, string Reason, DateTime At, string? User);

public record CashSessionResponse(
    int Id,
    DateTime OpenedAt,
    string? OpenedBy,
    string? OpeningNote,
    DateTime? ClosedAt,
    string? ClosedBy,
    string? ClosingNote,
    decimal? CountedCash,
    decimal? Difference,
    CashBreakdown Breakdown,
    IReadOnlyList<CashMovementResponse> Movements);

public record CurrentCashResponse(CashSessionResponse? Session, decimal? LastCountedCash);

public static class CashEndpoints
{
    public static void MapCashEndpoints(this IEndpointRouteBuilder api)
    {
        var cash = api.MapGroup("/cash").WithTags("Kasa").RequireAuthorization(Policies.Cashier);
        cash.MapGet("/current", GetCurrent);
        cash.MapPost("/open", Open);
        cash.MapPost("/movements", AddMovement);
        cash.MapPost("/close", Close);
        cash.MapGet("/sessions", GetSessions);
        cash.MapGet("/sessions/{id:int}", GetSession);
    }

    private static async Task<Ok<CurrentCashResponse>> GetCurrent(AppDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var open = await OpenSessionAsync(db, ct);
        // Açık kasa yoksa önceki kapanışta sayılan para, yeni günün başlangıcı için öneri olur.
        var last = await db.CashSessions.AsNoTracking().Where(s => s.ClosedAt != null)
            .OrderByDescending(s => s.ClosedAt).Select(s => s.CountedCash).FirstOrDefaultAsync(ct);
        return TypedResults.Ok(new CurrentCashResponse(open is null ? null : await ToResponseAsync(db, open, Now(clock), ct), last));
    }

    private static async Task<Ok<CashSessionResponse>> Open(OpenCashRequest request, AppDbContext db, ClaimsPrincipal user, TimeProvider clock, CancellationToken ct)
    {
        if (await OpenSessionAsync(db, ct) is not null)
            throw new DomainException("Kasa zaten açık. Önce mevcut kasayı kapatın.");
        var session = new CashSession
        {
            OpenedAt = Now(clock),
            OpenedBy = user.Identity?.Name,
            OpeningCash = request.OpeningCash,
            OpeningNote = Clean(request.Note),
        };
        db.CashSessions.Add(session);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(await ToResponseAsync(db, session, Now(clock), ct));
    }

    private static async Task<Ok<CashSessionResponse>> AddMovement(CashMovementRequest request, AppDbContext db, ClaimsPrincipal user, TimeProvider clock, CancellationToken ct)
    {
        var session = await OpenSessionAsync(db, ct) ?? throw new DomainException("Önce kasayı açın.");
        session.Movements.Add(new CashMovement
        {
            Kind = request.Kind,
            Amount = request.Amount,
            Reason = request.Reason.Trim(),
            At = Now(clock),
            User = user.Identity?.Name,
        });
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(await ToResponseAsync(db, session, Now(clock), ct));
    }

    private static async Task<Ok<CashSessionResponse>> Close(CloseCashRequest request, AppDbContext db, ClaimsPrincipal user, TimeProvider clock, CancellationToken ct)
    {
        var session = await OpenSessionAsync(db, ct) ?? throw new DomainException("Açık kasa yok.");
        var now = Now(clock);
        var breakdown = await BreakdownAsync(db, session, now, ct);
        session.ClosedAt = now;
        session.ClosedBy = user.Identity?.Name;
        session.CountedCash = request.CountedCash;
        session.ExpectedCash = breakdown.ExpectedCash;
        session.ClosingNote = Clean(request.Note);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(await ToResponseAsync(db, session, now, ct));
    }

    private static async Task<Ok<List<CashSessionResponse>>> GetSessions(AppDbContext db, TimeProvider clock, CancellationToken ct, int take = 60)
    {
        var sessions = await db.CashSessions.AsNoTracking().Include(s => s.Movements)
            .OrderByDescending(s => s.OpenedAt).Take(Math.Clamp(take, 1, 400)).ToListAsync(ct);
        var list = new List<CashSessionResponse>();
        foreach (var s in sessions)
            list.Add(await ToResponseAsync(db, s, Now(clock), ct));
        return TypedResults.Ok(list);
    }

    private static async Task<Results<Ok<CashSessionResponse>, NotFound>> GetSession(int id, AppDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var session = await db.CashSessions.AsNoTracking().Include(s => s.Movements).FirstOrDefaultAsync(s => s.Id == id, ct);
        return session is null ? TypedResults.NotFound() : TypedResults.Ok(await ToResponseAsync(db, session, Now(clock), ct));
    }

    private static Task<CashSession?> OpenSessionAsync(AppDbContext db, CancellationToken ct) =>
        db.CashSessions.Include(s => s.Movements).Where(s => s.ClosedAt == null).OrderByDescending(s => s.OpenedAt).FirstOrDefaultAsync(ct);

    /// <summary>
    /// Kasa açıldığından beri (kapandıysa kapanışa kadar) olması gereken nakit:
    /// başlangıç + nakit satış + nakit veresiye tahsilatı − tedarikçiye nakit ödeme − nakit gider + giriş − çıkış.
    /// </summary>
    public static async Task<CashBreakdown> BreakdownAsync(AppDbContext db, CashSession session, DateTime now, CancellationToken ct)
    {
        var from = session.OpenedAt;
        var to = session.ClosedAt ?? now.AddSeconds(1);

        var cashSales = (await db.Payments.AsNoTracking()
            .Where(p => p.Method == PaymentMethod.Cash && p.PaidAt >= from && p.PaidAt < to)
            .Select(p => p.Amount).ToListAsync(ct)).Sum();

        var accountPayments = await db.AccountEntries.AsNoTracking()
            .Where(e => e.Kind == EntryKind.Payment && e.Method == PaymentMethod.Cash && e.Date >= from && e.Date < to)
            .Join(db.Accounts, e => e.AccountId, a => a.Id, (e, a) => new { e.Amount, a.Kind })
            .ToListAsync(ct);
        var collections = accountPayments.Where(e => e.Kind == AccountKind.Customer).Sum(e => e.Amount);
        var supplierPayments = accountPayments.Where(e => e.Kind == AccountKind.Supplier).Sum(e => e.Amount);

        var expenses = (await db.Expenses.AsNoTracking()
            .Where(e => e.Method == PaymentMethod.Cash && e.CreatedAt >= from && e.CreatedAt < to)
            .Select(e => e.Amount).ToListAsync(ct)).Sum();

        var movementsIn = session.Movements.Where(m => m.Kind == CashMovementKind.In).Sum(m => m.Amount);
        var movementsOut = session.Movements.Where(m => m.Kind == CashMovementKind.Out).Sum(m => m.Amount);

        var expected = session.OpeningCash + cashSales + collections - supplierPayments - expenses + movementsIn - movementsOut;
        return new CashBreakdown(session.OpeningCash, cashSales, collections, supplierPayments, expenses, movementsIn, movementsOut, expected);
    }

    private static async Task<CashSessionResponse> ToResponseAsync(AppDbContext db, CashSession s, DateTime now, CancellationToken ct)
    {
        var breakdown = await BreakdownAsync(db, s, now, ct);
        // Kapanmış kasada fark, kapanış anındaki hesaba göre sabittir.
        if (s.ExpectedCash is { } stored)
            breakdown = breakdown with { ExpectedCash = stored };
        return new CashSessionResponse(
            s.Id, s.OpenedAt, s.OpenedBy, s.OpeningNote, s.ClosedAt, s.ClosedBy, s.ClosingNote, s.CountedCash, s.Difference, breakdown,
            s.Movements.OrderBy(m => m.At).Select(m => new CashMovementResponse(m.Id, m.Kind, m.Amount, m.Reason, m.At, m.User)).ToList());
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static DateTime Now(TimeProvider clock) => clock.GetUtcNow().UtcDateTime;
}
