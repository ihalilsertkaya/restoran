using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Sales;

/// <summary>Satışlar listesindeki bir satır (adisyonun özeti; detay /orders/{id}'den gelir).</summary>
public record SaleRow(
    int Id,
    OrderChannel Channel,
    string? TableName,
    /// <summary>Trendyol sipariş numarası (varsa).</summary>
    string? ExternalNumber,
    string? CustomerName,
    OrderStatus Status,
    DateTime OpenedAt,
    DateTime? ClosedAt,
    int ItemCount,
    decimal Total,
    decimal PaidAmount,
    decimal DiscountAmount,
    IReadOnlyList<PaymentMethod> Methods,
    /// <summary>Ödemeyi alan kullanıcı(lar).</summary>
    string? TakenBy);

public record SalesSummary(
    int Count,
    int PaidCount,
    int OpenCount,
    int CancelledCount,
    /// <summary>Kapanmış (ödenmiş) satışların toplamı.</summary>
    decimal Total,
    /// <summary>Listedeki ödemelerin yönteme göre toplamı.</summary>
    IReadOnlyDictionary<PaymentMethod, decimal> ByMethod,
    decimal DiscountTotal,
    /// <summary>Açık adisyonlarda bekleyen tutar.</summary>
    decimal OpenTotal);

public record SalesResponse(DateOnly From, DateOnly To, SalesSummary Summary, IReadOnlyList<SaleRow> Sales, bool Truncated);

public static class SalesEndpoints
{
    /// <summary>Tek seferde dönen en fazla satır; daha fazlası için tarih aralığı daraltılmalı.</summary>
    public const int MaxRows = 1000;

    public static void MapSalesEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGet("/sales", GetSales).WithTags("Satışlar").RequireAuthorization(Policies.Cashier);
    }

    /// <summary>
    /// Tarih aralığındaki satışlar (gün sınırları Türkiye saatine göre, iki gün de dahil).
    /// Kapanmış siparişler kapanış zamanına, açık olanlar açılış zamanına göre aralığa girer.
    /// Tarih verilmezse bugün.
    /// </summary>
    private static async Task<Results<Ok<SalesResponse>, BadRequest<string>>> GetSales(
        AppDbContext db, TimeProvider clock, CancellationToken ct,
        DateOnly? from = null, DateOnly? to = null,
        OrderChannel? channel = null, OrderStatus? status = null, PaymentMethod? method = null)
    {
        var today = DateOnly.FromDateTime(LocalTime.Now(clock));
        var first = from ?? to ?? today;
        var last = to ?? from ?? today;
        if (last < first)
            (first, last) = (last, first);
        if (last.DayNumber - first.DayNumber > 366)
            return TypedResults.BadRequest("En fazla 1 yıllık aralık seçilebilir.");

        var start = TimeZoneInfo.ConvertTimeToUtc(first.ToDateTime(TimeOnly.MinValue), LocalTime.Zone);
        var end = TimeZoneInfo.ConvertTimeToUtc(last.AddDays(1).ToDateTime(TimeOnly.MinValue), LocalTime.Zone);

        var query = db.Orders
            .AsNoTracking()
            .Include(o => o.Table)
            .Include(o => o.Items)
            .Include(o => o.Payments)
            .Include(o => o.External)
            .AsSplitQuery()
            .Where(o => o.Status == OrderStatus.Open
                ? o.OpenedAt >= start && o.OpenedAt < end
                : o.ClosedAt >= start && o.ClosedAt < end);

        if (channel is { } c)
            query = query.Where(o => o.Channel == c);
        if (status is { } s)
            query = query.Where(o => o.Status == s);
        if (method is { } m)
            query = query.Where(o => o.Payments.Any(p => p.Method == m));

        var orders = await query
            .OrderByDescending(o => o.ClosedAt ?? o.OpenedAt)
            .Take(MaxRows + 1)
            .ToListAsync(ct);

        var truncated = orders.Count > MaxRows;
        if (truncated)
            orders.RemoveAt(orders.Count - 1);

        var rows = orders.Select(ToRow).ToList();
        var payments = orders.SelectMany(o => o.Payments).ToList();
        var summary = new SalesSummary(
            Count: orders.Count,
            PaidCount: orders.Count(o => o.Status == OrderStatus.Paid),
            OpenCount: orders.Count(o => o.Status == OrderStatus.Open),
            CancelledCount: orders.Count(o => o.Status == OrderStatus.Cancelled),
            Total: orders.Where(o => o.Status == OrderStatus.Paid).Sum(o => o.Total),
            ByMethod: payments.GroupBy(p => p.Method).ToDictionary(g => g.Key, g => g.Sum(p => p.Amount)),
            DiscountTotal: orders.Where(o => o.Status == OrderStatus.Paid).Sum(o => o.DiscountAmount),
            OpenTotal: orders.Where(o => o.Status == OrderStatus.Open).Sum(o => o.Remaining));

        return TypedResults.Ok(new SalesResponse(first, last, summary, rows, truncated));
    }

    private static SaleRow ToRow(Order o) => new(
        o.Id,
        o.Channel,
        o.Table?.Name,
        o.External?.OrderNumber ?? o.External?.OrderCode,
        o.External?.CustomerName,
        o.Status,
        o.OpenedAt,
        o.ClosedAt,
        o.Items.Where(i => !i.IsCancelled).Sum(i => i.Quantity),
        o.Total,
        o.PaidAmount,
        o.DiscountAmount,
        o.Payments.Select(p => p.Method).Distinct().ToList(),
        o.Payments.Select(p => p.TakenBy).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct() is var names && names.Any()
            ? string.Join(", ", names)
            : null);
}
