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
    /// <summary>Platformda (Trendyol) önceden ödenmiş siparişler.</summary>
    decimal OnlineTotal,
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
    IReadOnlyList<ProductSales> TopProducts,
    decimal ExpenseTotal = 0,
    decimal SupplierPurchases = 0,
    decimal NetProfit = 0);

/// <summary>Dönem raporu ve bir önceki eşit uzunluktaki dönemin toplamı (karşılaştırma için).</summary>
public record PeriodReportResponse(PeriodReport Report, DateOnly PreviousFrom, DateOnly PreviousTo, decimal PreviousTotal);

public static class ReportEndpoints
{
    public static void MapReportEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGet("/reports/daily", GetDailyReport).WithTags("Raporlar").RequireAuthorization(Policies.Cashier);
        api.MapGet("/reports/period", GetPeriodReport).WithTags("Raporlar").RequireAuthorization(Policies.Cashier);
    }

    /// <summary>En fazla bir yıllık dönem; bir önceki aynı uzunluktaki dönemle karşılaştırılır.</summary>
    private static async Task<Results<Ok<PeriodReportResponse>, ValidationProblem>> GetPeriodReport(
        DateOnly from, DateOnly to, AppDbContext db, CancellationToken ct)
    {
        if (to < from)
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["to"] = ["Bitiş tarihi başlangıçtan önce olamaz."] });
        var length = to.DayNumber - from.DayNumber + 1;
        if (length > 366)
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["to"] = ["En fazla bir yıllık rapor alınabilir."] });

        var report = await ReportBuilder.BuildAsync(db, from, to, ct, topProducts: 30);
        var previousTo = from.AddDays(-1);
        var previousFrom = previousTo.AddDays(-(length - 1));
        var previousTotal = await ReportBuilder.TotalAsync(db, previousFrom, previousTo, ct);
        return TypedResults.Ok(new PeriodReportResponse(report, previousFrom, previousTo, previousTotal));
    }

    /// <summary>Gün sonu raporu. Tarih verilmezse bugün.</summary>
    private static async Task<Ok<DailyReport>> GetDailyReport(
        AppDbContext db, TimeProvider clock, CancellationToken ct, DateOnly? date = null)
    {
        // Restoran tek lokasyonda; gün sınırları Türkiye saatine göre hesaplanır.
        var day = date ?? DateOnly.FromDateTime(LocalTime.Now(clock));
        var r = await ReportBuilder.BuildAsync(db, day, day, ct);

        return TypedResults.Ok(new DailyReport(
            day,
            r.PaidOrderCount,
            r.CancelledOrderCount,
            r.CashTotal,
            r.CardTotal,
            r.IbanTotal,
            r.DebtTotal,
            r.OnlineTotal,
            r.Total,
            r.CustomerCollections,
            r.SupplierPayments,
            r.CashInDrawer,
            r.DiscountTotal,
            r.ComplimentaryTotal,
            r.TopProducts,
            r.ExpenseTotal,
            r.SupplierPurchases,
            r.NetProfit));
    }
}
