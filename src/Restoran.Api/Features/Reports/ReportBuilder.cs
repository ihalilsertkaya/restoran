using Microsoft.EntityFrameworkCore;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Reports;

public record DayTotal(DateOnly Date, decimal Total, int OrderCount);

/// <summary>Kanal bazında satış (masa, paket, Trendyol).</summary>
public record ChannelTotal(OrderChannel Channel, int OrderCount, decimal Total);

/// <summary>Günün saatine göre (Türkiye saati, 0-23) toplam satış.</summary>
public record HourTotal(int Hour, int OrderCount, decimal Total);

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
    IReadOnlyList<DayTotal> Days,
    IReadOnlyList<ChannelTotal> ByChannel,
    IReadOnlyList<HourTotal> ByHour,
    /// <summary>İşletme giderleri (kira, fatura, maaş...).</summary>
    decimal ExpenseTotal,
    IReadOnlyList<ExpenseCategoryTotal> ExpensesByCategory,
    /// <summary>Tedarikçilerden mal alımı (cari hesaba yazılan borçlar).</summary>
    decimal SupplierPurchases,
    /// <summary>Satış − gider − mal alımı.</summary>
    decimal NetProfit);

public record ExpenseCategoryTotal(ExpenseCategory Category, decimal Total);

public static class ReportBuilder
{
    /// <summary>[from, to] günleri arası (ikisi de dahil) rapor. Gün sınırları Türkiye saatine göre.</summary>
    public static async Task<PeriodReport> BuildAsync(AppDbContext db, DateOnly fromDay, DateOnly toDay, CancellationToken ct, int topProducts = 10)
    {
        var (from, to) = UtcRange(fromDay, toDay);

        var payments = await db.Payments
            .AsNoTracking()
            .Where(p => p.PaidAt >= from && p.PaidAt < to)
            .Join(db.Orders, p => p.OrderId, o => o.Id, (p, o) => new { p.Amount, p.Method, p.PaidAt, p.OrderId, o.Channel })
            .ToListAsync(ct);

        var closedOrders = await db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .Where(o => o.ClosedAt >= from && o.ClosedAt < to && o.Status != OrderStatus.Open)
            .ToListAsync(ct);

        var paidOrders = closedOrders.Where(o => o.Status == OrderStatus.Paid).ToList();

        var products = paidOrders
            .SelectMany(o => o.Items)
            .Where(i => !i.IsCancelled && !i.IsComplimentary)
            .GroupBy(i => i.ProductName)
            .Select(g => new ProductSales(g.Key, g.Sum(i => i.Quantity), g.Sum(i => i.LineTotal)))
            .OrderByDescending(p => p.Quantity)
            .Take(topProducts)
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
        var expenses = await db.Expenses.AsNoTracking()
            .Where(e => e.Date >= fromDay && e.Date <= toDay)
            .ToListAsync(ct);
        var expenseTotal = expenses.Sum(e => e.Amount);
        var expensesByCategory = expenses.GroupBy(e => e.Category)
            .Select(g => new ExpenseCategoryTotal(g.Key, g.Sum(e => e.Amount)))
            .OrderByDescending(c => c.Total)
            .ToList();
        var supplierPurchases = (await db.AccountEntries.AsNoTracking()
            .Where(e => e.Kind == EntryKind.Charge && e.Date >= from && e.Date < to)
            .Join(db.Accounts.Where(a => a.Kind == AccountKind.Supplier), e => e.AccountId, a => a.Id, (e, a) => e.Amount)
            .ToListAsync(ct)).Sum();

        var cashInDrawer = Sum(PaymentMethod.Cash)
            + collections.Where(e => e.Method == PaymentMethod.Cash).Sum(e => e.Amount)
            - supplierPayments.Where(e => e.Method == PaymentMethod.Cash).Sum(e => e.Amount)
            - expenses.Where(e => e.Method == PaymentMethod.Cash).Sum(e => e.Amount);

        // Gün ve saat kırılımında tutar ödeme anına, adisyon sayısı kapanış anına göre sayılır.
        var perDay = payments
            .GroupBy(p => DateOnly.FromDateTime(LocalTime.FromUtc(p.PaidAt)))
            .ToDictionary(g => g.Key, g => g.Sum(p => p.Amount));
        var ordersPerDay = paidOrders
            .GroupBy(o => DateOnly.FromDateTime(LocalTime.FromUtc(o.ClosedAt!.Value)))
            .ToDictionary(g => g.Key, g => g.Count());
        var days = Enumerable.Range(0, toDay.DayNumber - fromDay.DayNumber + 1)
            .Select(i => fromDay.AddDays(i))
            .Select(d => new DayTotal(d, perDay.GetValueOrDefault(d), ordersPerDay.GetValueOrDefault(d)))
            .ToList();

        var byChannel = Enum.GetValues<OrderChannel>()
            .Select(c => new ChannelTotal(
                c,
                paidOrders.Count(o => o.Channel == c),
                payments.Where(p => p.Channel == c).Sum(p => p.Amount)))
            .Where(c => c.OrderCount > 0 || c.Total != 0)
            .ToList();

        var perHour = payments
            .GroupBy(p => LocalTime.FromUtc(p.PaidAt).Hour)
            .ToDictionary(g => g.Key, g => g.Sum(p => p.Amount));
        var ordersPerHour = paidOrders
            .GroupBy(o => LocalTime.FromUtc(o.ClosedAt!.Value).Hour)
            .ToDictionary(g => g.Key, g => g.Count());
        var byHour = Enumerable.Range(0, 24)
            .Select(h => new HourTotal(h, ordersPerHour.GetValueOrDefault(h), perHour.GetValueOrDefault(h)))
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
            products,
            days,
            byChannel,
            byHour,
            expenseTotal,
            expensesByCategory,
            supplierPurchases,
            payments.Sum(p => p.Amount) - expenseTotal - supplierPurchases);
    }

    /// <summary>Karşılaştırma için yalnızca toplam satış (ödeme toplamı).</summary>
    public static async Task<decimal> TotalAsync(AppDbContext db, DateOnly fromDay, DateOnly toDay, CancellationToken ct)
    {
        var (from, to) = UtcRange(fromDay, toDay);
        var amounts = await db.Payments.AsNoTracking()
            .Where(p => p.PaidAt >= from && p.PaidAt < to)
            .Select(p => p.Amount)
            .ToListAsync(ct);
        return amounts.Sum();
    }

    private static (DateTime From, DateTime To) UtcRange(DateOnly firstDay, DateOnly lastDay)
    {
        var start = firstDay.ToDateTime(TimeOnly.MinValue);
        var end = lastDay.AddDays(1).ToDateTime(TimeOnly.MinValue);
        return (TimeZoneInfo.ConvertTimeToUtc(start, LocalTime.Zone), TimeZoneInfo.ConvertTimeToUtc(end, LocalTime.Zone));
    }
}
