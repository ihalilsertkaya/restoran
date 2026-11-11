using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Reports;

public record ProductSales(string ProductName, int Quantity, decimal Total);

public record DailyReport(
    DateOnly Date,
    int PaidOrderCount,
    int CancelledOrderCount,
    decimal CashTotal,
    decimal CardTotal,
    decimal IbanTotal,
    decimal DebtTotal,
    /// <summary>Satış toplamı (veresiye dahil).</summary>
    decimal Total,
    /// <summary>Gün içinde müşterilerden alınan eski borç tahsilatları.</summary>
    decimal CustomerCollections,
    /// <summary>Gün içinde tedarikçilere yapılan ödemeler.</summary>
    decimal SupplierPayments,
    /// <summary>Kasada olması gereken nakit: nakit satış + nakit tahsilat - nakit tedarikçi ödemesi.</summary>
    decimal CashInDrawer,
    decimal DiscountTotal,
    decimal ComplimentaryTotal,
    IReadOnlyList<ProductSales> TopProducts);

public static class ReportEndpoints
{
    public static void MapReportEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGet("/reports/daily", GetDailyReport).WithTags("Raporlar").RequireAuthorization(Policies.Cashier);
    }

    /// <summary>Gün sonu raporu. Tarih verilmezse bugün.</summary>
    private static async Task<Ok<DailyReport>> GetDailyReport(
        AppDbContext db, TimeProvider clock, CancellationToken ct, DateOnly? date = null)
    {
        // Restoran tek lokasyonda; gün sınırları Türkiye saatine göre hesaplanır.
        var day = date ?? DateOnly.FromDateTime(LocalTime.Now(clock));
        var (from, to) = UtcRangeOf(day);

        var payments = await db.Payments
            .AsNoTracking()
            .Where(p => p.PaidAt >= from && p.PaidAt < to)
            .ToListAsync(ct);

        var closedOrders = await db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .Where(o => o.ClosedAt >= from && o.ClosedAt < to && o.Status != OrderStatus.Open)
            .ToListAsync(ct);

        var paidOrders = closedOrders.Where(o => o.Status == OrderStatus.Paid).ToList();

        var topProducts = paidOrders
            .SelectMany(o => o.Items)
            .Where(i => !i.IsCancelled && !i.IsComplimentary)
            .GroupBy(i => i.ProductName)
            .Select(g => new ProductSales(g.Key, g.Sum(i => i.Quantity), g.Sum(i => i.LineTotal)))
            .OrderByDescending(p => p.Quantity)
            .Take(10)
            .ToList();

        decimal Sum(PaymentMethod method) => payments.Where(p => p.Method == method).Sum(p => p.Amount);

        // Cari hesaplardaki günün ödeme hareketleri (veresiye tahsilatı, tedarikçiye ödeme).
        var accountPayments = await db.AccountEntries
            .AsNoTracking()
            .Where(e => e.Kind == EntryKind.Payment && e.Date >= from && e.Date < to)
            .Join(db.Accounts, e => e.AccountId, a => a.Id, (e, a) => new { e.Amount, e.Method, a.Kind })
            .ToListAsync(ct);

        var collections = accountPayments.Where(e => e.Kind == AccountKind.Customer).ToList();
        var supplierPayments = accountPayments.Where(e => e.Kind == AccountKind.Supplier).ToList();
        var cashInDrawer = Sum(PaymentMethod.Cash)
            + collections.Where(e => e.Method == PaymentMethod.Cash).Sum(e => e.Amount)
            - supplierPayments.Where(e => e.Method == PaymentMethod.Cash).Sum(e => e.Amount);

        return TypedResults.Ok(new DailyReport(
            day,
            paidOrders.Count,
            closedOrders.Count(o => o.Status == OrderStatus.Cancelled),
            Sum(PaymentMethod.Cash),
            Sum(PaymentMethod.Card),
            Sum(PaymentMethod.Iban),
            Sum(PaymentMethod.Debt),
            payments.Sum(p => p.Amount),
            collections.Sum(e => e.Amount),
            supplierPayments.Sum(e => e.Amount),
            cashInDrawer,
            paidOrders.Sum(o => o.DiscountAmount),
            paidOrders.Sum(o => o.ComplimentaryAmount),
            topProducts));
    }

    private static (DateTime From, DateTime To) UtcRangeOf(DateOnly day)
    {
        var start = day.ToDateTime(TimeOnly.MinValue);
        return (
            TimeZoneInfo.ConvertTimeToUtc(start, LocalTime.Zone),
            TimeZoneInfo.ConvertTimeToUtc(start.AddDays(1), LocalTime.Zone));
    }
}
