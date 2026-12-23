using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Reports;

/// <summary>Bir personelin dönem içindeki hareketleri.</summary>
public record StaffRow(
    string User,
    int OrdersOpened,
    int ItemsAdded,
    decimal AddedAmount,
    int ItemsRemoved,
    decimal RemovedAmount,
    int ItemsCancelled,
    decimal CancelledAmount,
    decimal ComplimentaryAmount,
    int OrdersCancelled,
    decimal OrdersCancelledAmount,
    int PaymentCount,
    decimal PaymentTotal,
    int Corrections);

public static class StaffReport
{
    public static void MapStaffReport(this IEndpointRouteBuilder api) =>
        api.MapGet("/reports/staff", Get).WithTags("Raporlar").RequireAuthorization(Policies.Cashier);

    /// <summary>Personel raporu: kim ne kadar ürün ekledi (satış), ne kadar tahsilat yaptı, kaç ürün çıkardı / iptal etti.</summary>
    private static async Task<Results<Ok<List<StaffRow>>, ValidationProblem>> Get(DateOnly from, DateOnly to, AppDbContext db, CancellationToken ct)
    {
        if (to < from || to.DayNumber - from.DayNumber > 366)
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["to"] = ["Tarih aralığı geçersiz (en fazla 1 yıl)."] });
        var start = TimeZoneInfo.ConvertTimeToUtc(from.ToDateTime(TimeOnly.MinValue), LocalTime.Zone);
        var end = TimeZoneInfo.ConvertTimeToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue), LocalTime.Zone);

        var activities = await db.StaffActivities.AsNoTracking().Where(a => a.At >= start && a.At < end).ToListAsync(ct);
        var payments = await db.Payments.AsNoTracking().Where(p => p.PaidAt >= start && p.PaidAt < end)
            .Select(p => new { p.TakenBy, p.Amount }).ToListAsync(ct);
        var audits = await db.OrderAudits.AsNoTracking().Where(a => a.At >= start && a.At < end).Select(a => a.User).ToListAsync(ct);

        const string unknown = "(bilinmiyor)";
        var users = activities.Select(a => a.User).Concat(payments.Select(p => p.TakenBy)).Concat(audits)
            .Select(u => u ?? unknown).Distinct();

        var rows = users.Select(user =>
        {
            var acts = activities.Where(a => (a.User ?? unknown) == user).ToList();
            int Qty(StaffActivityKind k) => acts.Where(a => a.Kind == k).Sum(a => a.Quantity);
            decimal Amount(StaffActivityKind k) => acts.Where(a => a.Kind == k).Sum(a => a.Amount);
            var taken = payments.Where(p => (p.TakenBy ?? unknown) == user).ToList();
            return new StaffRow(
                user,
                acts.Count(a => a.Kind == StaffActivityKind.OrderOpened),
                Qty(StaffActivityKind.ItemAdded),
                Amount(StaffActivityKind.ItemAdded),
                Qty(StaffActivityKind.ItemRemoved),
                Amount(StaffActivityKind.ItemRemoved),
                Qty(StaffActivityKind.ItemCancelled),
                Amount(StaffActivityKind.ItemCancelled),
                Amount(StaffActivityKind.Complimentary),
                acts.Count(a => a.Kind == StaffActivityKind.OrderCancelled),
                Amount(StaffActivityKind.OrderCancelled),
                taken.Count,
                taken.Sum(p => p.Amount),
                audits.Count(a => (a ?? unknown) == user));
        })
        .OrderByDescending(r => r.AddedAmount).ThenByDescending(r => r.PaymentTotal)
        .ToList();
        return TypedResults.Ok(rows);
    }
}
