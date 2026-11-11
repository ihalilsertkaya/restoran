using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Accounts;

public record AccountRequest(AccountKind Kind, [Required, MaxLength(100)] string Name, [MaxLength(30)] string? Phone, [MaxLength(300)] string? Note);

public record AccountUpdateRequest([Required, MaxLength(100)] string Name, [MaxLength(30)] string? Phone, [MaxLength(300)] string? Note, bool IsActive = true);

/// <summary>Tarih verilmezse şimdi. Method sadece ödemelerde (nakit / kart / IBAN).</summary>
public record EntryRequest(
    EntryKind Kind,
    [Range(typeof(decimal), "0.01", "10000000", ParseLimitsInInvariantCulture = true)] decimal Amount,
    PaymentMethod? Method,
    [MaxLength(300)] string? Description,
    DateTime? Date);

public record AccountSummary(int Id, AccountKind Kind, string Name, string? Phone, string? Note, bool IsActive, decimal Balance, DateTime? LastEntryAt)
{
    public static AccountSummary From(Account a) => new(
        a.Id, a.Kind, a.Name, a.Phone, a.Note, a.IsActive, a.Balance, a.Entries.MaxBy(e => e.Date)?.Date);
}

public record EntryResponse(int Id, EntryKind Kind, decimal Amount, PaymentMethod? Method, string? Description, int? OrderId, DateTime Date, string? CreatedBy);

public record AccountDetail(AccountSummary Account, decimal TotalCharges, decimal TotalPayments, IReadOnlyList<EntryResponse> Entries);

public static class AccountEndpoints
{
    public static void MapAccountEndpoints(this IEndpointRouteBuilder api)
    {
        // Müşteri listesi borca yazarken garsona değil kasaya açık; finansın tamamı kasa + yönetici.
        var accounts = api.MapGroup("/accounts").WithTags("Finans").RequireAuthorization(Policies.Cashier);
        accounts.MapGet("/", GetAccounts);
        accounts.MapGet("/{id:int}", GetAccount);
        accounts.MapPost("/", CreateAccount);
        accounts.MapPut("/{id:int}", UpdateAccount);
        accounts.MapPost("/{id:int}/entries", AddEntry);
        accounts.MapDelete("/{id:int}/entries/{entryId:int}", DeleteEntry);
    }

    private static async Task<Ok<List<AccountSummary>>> GetAccounts(AppDbContext db, AccountKind kind, CancellationToken ct, bool includeInactive = false)
    {
        var accounts = await db.Accounts
            .AsNoTracking()
            .Include(a => a.Entries)
            .Where(a => a.Kind == kind && (includeInactive || a.IsActive))
            .ToListAsync(ct);

        // Borcu en yüksek olan üstte.
        return TypedResults.Ok(accounts.Select(AccountSummary.From).OrderByDescending(a => a.Balance).ThenBy(a => a.Name).ToList());
    }

    private static async Task<Results<Ok<AccountDetail>, NotFound>> GetAccount(int id, AppDbContext db, CancellationToken ct)
    {
        var account = await db.Accounts.AsNoTracking().Include(a => a.Entries).FirstOrDefaultAsync(a => a.Id == id, ct);
        if (account is null)
            return TypedResults.NotFound();

        var entries = account.Entries
            .OrderByDescending(e => e.Date).ThenByDescending(e => e.Id)
            .Select(e => new EntryResponse(e.Id, e.Kind, e.Amount, e.Method, e.Description, e.OrderId, e.Date, e.CreatedBy))
            .ToList();

        return TypedResults.Ok(new AccountDetail(AccountSummary.From(account), account.TotalCharges, account.TotalPayments, entries));
    }

    private static async Task<Created<AccountSummary>> CreateAccount(AccountRequest request, AppDbContext db, CancellationToken ct)
    {
        var name = request.Name.Trim();
        if (await db.Accounts.AnyAsync(a => a.Kind == request.Kind && a.Name == name, ct))
            throw new DomainException($"'{name}' adında bir hesap zaten var.");

        var account = new Account { Kind = request.Kind, Name = name, Phone = Clean(request.Phone), Note = Clean(request.Note) };
        db.Accounts.Add(account);
        await db.SaveChangesAsync(ct);

        return TypedResults.Created($"/api/accounts/{account.Id}", AccountSummary.From(account));
    }

    private static async Task<Results<NoContent, NotFound>> UpdateAccount(int id, AccountUpdateRequest request, AppDbContext db, CancellationToken ct)
    {
        var account = await db.Accounts.FindAsync([id], ct);
        if (account is null)
            return TypedResults.NotFound();

        account.Name = request.Name.Trim();
        account.Phone = Clean(request.Phone);
        account.Note = Clean(request.Note);
        account.IsActive = request.IsActive;
        await db.SaveChangesAsync(ct);

        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<AccountDetail>, NotFound>> AddEntry(
        int id, EntryRequest request, AppDbContext db, ClaimsPrincipal user, TimeProvider clock, CancellationToken ct)
    {
        if (!await db.Accounts.AnyAsync(a => a.Id == id, ct))
            return TypedResults.NotFound();
        if (request.Kind == EntryKind.Payment && request.Method is null or PaymentMethod.Debt)
            throw new DomainException("Ödeme yöntemi nakit, kart ya da IBAN olmalıdır.");

        db.AccountEntries.Add(new AccountEntry
        {
            AccountId = id,
            Kind = request.Kind,
            Amount = request.Amount,
            Method = request.Kind == EntryKind.Payment ? request.Method : null,
            Description = Clean(request.Description),
            Date = request.Date?.ToUniversalTime() ?? clock.GetUtcNow().UtcDateTime,
            CreatedBy = user.Identity?.Name,
        });
        await db.SaveChangesAsync(ct);

        return await GetAccount(id, db, ct);
    }

    private static async Task<Results<Ok<AccountDetail>, NotFound>> DeleteEntry(int id, int entryId, AppDbContext db, CancellationToken ct)
    {
        var entry = await db.AccountEntries.FirstOrDefaultAsync(e => e.Id == entryId && e.AccountId == id, ct);
        if (entry is null)
            return TypedResults.NotFound();
        if (entry.OrderId is not null)
            throw new DomainException("Adisyondan gelen borç kaydı silinemez.");

        db.AccountEntries.Remove(entry);
        await db.SaveChangesAsync(ct);

        return await GetAccount(id, db, ct);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
