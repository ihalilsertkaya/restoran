using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;
using Restoran.Api.Features.Reports;

namespace Restoran.Api.Features.Expenses;

public record ExpenseRequest(
    DateOnly Date,
    ExpenseCategory Category,
    [Range(typeof(decimal), "0.01", "10000000", ParseLimitsInInvariantCulture = true)] decimal Amount,
    PaymentMethod Method,
    [MaxLength(300)] string? Description);

public record ExpenseResponse(int Id, DateOnly Date, ExpenseCategory Category, decimal Amount, PaymentMethod Method, string? Description, DateTime CreatedAt, string? CreatedBy)
{
    public static ExpenseResponse From(Expense e) => new(e.Id, e.Date, e.Category, e.Amount, e.Method, e.Description, e.CreatedAt, e.CreatedBy);
}

public record ExpenseListResponse(IReadOnlyList<ExpenseResponse> Expenses, decimal Total, IReadOnlyList<ExpenseCategoryTotal> ByCategory);

/// <summary>Giderler: kasa girer, yönetici düzeltir / siler.</summary>
public static class ExpenseEndpoints
{
    public static void MapExpenseEndpoints(this IEndpointRouteBuilder api)
    {
        var g = api.MapGroup("/expenses").WithTags("Giderler").RequireAuthorization(Policies.Cashier);
        g.MapGet("/", List);
        g.MapPost("/", Create);
        g.MapPut("/{id:int}", Update).RequireAuthorization(Policies.Admin);
        g.MapDelete("/{id:int}", Delete).RequireAuthorization(Policies.Admin);
    }

    private static async Task<Results<Ok<ExpenseListResponse>, ValidationProblem>> List(DateOnly from, DateOnly to, AppDbContext db, CancellationToken ct)
    {
        if (to < from || to.DayNumber - from.DayNumber > 366)
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["to"] = ["Tarih aralığı geçersiz (en fazla 1 yıl)."] });
        var list = await db.Expenses.AsNoTracking().Where(e => e.Date >= from && e.Date <= to)
            .OrderByDescending(e => e.Date).ThenByDescending(e => e.Id).ToListAsync(ct);
        var byCategory = list.GroupBy(e => e.Category).Select(g => new ExpenseCategoryTotal(g.Key, g.Sum(e => e.Amount)))
            .OrderByDescending(c => c.Total).ToList();
        return TypedResults.Ok(new ExpenseListResponse(list.Select(ExpenseResponse.From).ToList(), list.Sum(e => e.Amount), byCategory));
    }

    private static async Task<Ok<ExpenseResponse>> Create(ExpenseRequest request, AppDbContext db, ClaimsPrincipal user, TimeProvider clock, CancellationToken ct)
    {
        Validate(request);
        var expense = new Expense { CreatedAt = clock.GetUtcNow().UtcDateTime, CreatedBy = user.Identity?.Name };
        Apply(expense, request);
        db.Expenses.Add(expense);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(ExpenseResponse.From(expense));
    }

    private static async Task<Results<Ok<ExpenseResponse>, NotFound>> Update(int id, ExpenseRequest request, AppDbContext db, CancellationToken ct)
    {
        Validate(request);
        var expense = await db.Expenses.FindAsync([id], ct);
        if (expense is null)
            return TypedResults.NotFound();
        Apply(expense, request);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(ExpenseResponse.From(expense));
    }

    private static async Task<Results<NoContent, NotFound>> Delete(int id, AppDbContext db, CancellationToken ct)
    {
        var expense = await db.Expenses.FindAsync([id], ct);
        if (expense is null)
            return TypedResults.NotFound();
        db.Expenses.Remove(expense);
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static void Validate(ExpenseRequest r)
    {
        if (r.Method is not (PaymentMethod.Cash or PaymentMethod.Card or PaymentMethod.Iban))
            throw new DomainException("Gider nakit, kart veya IBAN ile ödenmiş olmalı.");
        if (!Enum.IsDefined(r.Category))
            throw new DomainException("Geçersiz gider türü.");
    }

    private static void Apply(Expense e, ExpenseRequest r)
    {
        e.Date = r.Date;
        e.Category = r.Category;
        e.Amount = r.Amount;
        e.Method = r.Method;
        e.Description = string.IsNullOrWhiteSpace(r.Description) ? null : r.Description.Trim();
    }
}
