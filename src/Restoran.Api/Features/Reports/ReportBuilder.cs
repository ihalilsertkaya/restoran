using Microsoft.EntityFrameworkCore;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Reports;

public record DayTotal(DateOnly Date, decimal Total);

/// <summary>Bir veya birden fazla günün toplamı (gün sonu, haftalık ve aylık rapor aynı hesabı kullanır).</summary>
public record PeriodReport(
    DateOnly From,
    DateOnly To,
    int PaidOrderCount,
    int CancelledOrderCount,
    decimal CashTotal,
    decimal CardTotal,
    decimal IbanTotal,
    decimal DebtTotal,
    decimal OnlineTotal,
    decimal Total,
    decimal CustomerCollections,
    decimal SupplierPayments,
    decimal CashInDrawer,
    decimal DiscountTotal,
    decimal ComplimentaryTotal,
    IReadOnlyList<ProductSales> TopProducts,
    IReadOnlyList<DayTotal> Days);

public static class ReportBuilder
{
    /// <summary>[from, to] günleri arası (ikisi de dahil) rapor. Gün sınırları Türkiye saatine göre.</summary>
    public static async Task<PeriodReport> BuildAsync(AppDbContext db, DateOnly fromDay, DateOnly toDay, CancellationToken ct)
    {
        var (from, to) = UtcRange(fromDay, toDay);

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

        // Cari hesaplardaki ödeme hareketleri (veresiye tahsilatı, tedarikçiye ödeme).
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

        var perDay = payments
            .GroupBy(p => DateOnly.FromDateTime(LocalTime.FromUtc(p.PaidAt)))
            .ToDictionary(g => g.Key, g => g.Sum(p => p.Amount));
        var days = Enumerable.Range(0, toDay.DayNumber - fromDay.DayNumber + 1)
            .Select(i => fromDay.AddDays(i))
            .Select(d => new DayTotal(d, perDay.GetValueOrDefault(d)))
            .ToList();

        return new PeriodReport(
            fromDay,
            toDay,
            paidOrders.Count,
            closedOrders.Count(o => o.Status == OrderStatus.Cancelled),
            Sum(PaymentMethod.Cash),
            Sum(PaymentMethod.Card),
            Sum(PaymentMethod.Iban),
            Sum(PaymentMethod.Debt),
            Sum(PaymentMethod.Online),
            payments.Sum(p => p.Amount),
            collections.Sum(e => e.Amount),
            supplierPayments.Sum(e => e.Amount),
            cashInDrawer,
            paidOrders.Sum(o => o.DiscountAmount),
            paidOrders.Sum(o => o.ComplimentaryAmount),
            topProducts,
            days);
    }

    private static (DateTime From, DateTime To) UtcRange(DateOnly firstDay, DateOnly lastDay)
    {
        var start = firstDay.ToDateTime(TimeOnly.MinValue);
        var end = lastDay.AddDays(1).ToDateTime(TimeOnly.MinValue);
        return (TimeZoneInfo.ConvertTimeToUtc(start, LocalTime.Zone), TimeZoneInfo.ConvertTimeToUtc(end, LocalTime.Zone));
    }
}
