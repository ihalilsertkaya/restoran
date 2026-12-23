using ClosedXML.Excel;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;
using Restoran.Api.Features.Reports;

namespace Restoran.Api.Features.Export;

/// <summary>Muhasebeci için Excel: özet, günlük ciro, satışlar, ödemeler, ürünler ve giderler ayrı sayfalarda.</summary>
public static class ExportEndpoints
{
    private const string MoneyFormat = "#,##0.00";

    public static void MapExportEndpoints(this IEndpointRouteBuilder api) =>
        api.MapGet("/export/report.xlsx", Export).WithTags("Raporlar").RequireAuthorization(Policies.Cashier);

    private static async Task<Results<FileContentHttpResult, ValidationProblem>> Export(DateOnly from, DateOnly to, AppDbContext db, CancellationToken ct)
    {
        if (to < from || to.DayNumber - from.DayNumber > 366)
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["to"] = ["Tarih aralığı geçersiz (en fazla 1 yıl)."] });

        var report = await ReportBuilder.BuildAsync(db, from, to, ct, topProducts: int.MaxValue);
        var start = TimeZoneInfo.ConvertTimeToUtc(from.ToDateTime(TimeOnly.MinValue), LocalTime.Zone);
        var end = TimeZoneInfo.ConvertTimeToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue), LocalTime.Zone);

        var orders = await db.Orders.AsNoTracking()
            .Include(o => o.Table).Include(o => o.Items).Include(o => o.Payments).Include(o => o.External)
            .AsSplitQuery()
            .Where(o => o.ClosedAt >= start && o.ClosedAt < end && o.Status != OrderStatus.Open)
            .OrderBy(o => o.ClosedAt)
            .ToListAsync(ct);
        var payments = await db.Payments.AsNoTracking()
            .Where(p => p.PaidAt >= start && p.PaidAt < end)
            .OrderBy(p => p.PaidAt)
            .ToListAsync(ct);
        var expenses = await db.Expenses.AsNoTracking()
            .Where(e => e.Date >= from && e.Date <= to)
            .OrderBy(e => e.Date).ThenBy(e => e.Id)
            .ToListAsync(ct);

        using var book = new XLWorkbook();
        Summary(book.AddWorksheet("Özet"), report);
        Sheet(book, "Günlük", ["Tarih", "Adisyon", "Ciro (₺)"], report.Days, d => [d.Date.ToDateTime(TimeOnly.MinValue), d.OrderCount, d.Total]);
        Sheet(book, "Satışlar", ["No", "Kapanış", "Kanal", "Masa / müşteri", "Durum", "Ürün adedi", "Ara toplam (₺)", "İndirim (₺)", "Toplam (₺)", "Ödeme"],
            orders, o =>
            [
                o.Id, LocalTime.FromUtc(o.ClosedAt!.Value), Labels.Channel(o.Channel),
                o.Table?.Name ?? o.External?.CustomerName ?? "", o.Status == OrderStatus.Paid ? "Ödendi" : "İptal",
                o.Items.Where(i => !i.IsCancelled).Sum(i => i.Quantity), o.Subtotal, o.DiscountAmount, o.Status == OrderStatus.Paid ? o.Total : 0m,
                string.Join(", ", o.Payments.GroupBy(p => p.Method).Select(g => Labels.Method(g.Key))),
            ]);
        Sheet(book, "Ödemeler", ["Tarih", "Adisyon no", "Tür", "Tutar (₺)", "Alan"], payments,
            p => [LocalTime.FromUtc(p.PaidAt), p.OrderId, Labels.Method(p.Method), p.Amount, p.TakenBy ?? ""]);
        Sheet(book, "Ürünler", ["Ürün", "Adet", "Tutar (₺)"], report.TopProducts, p => [p.ProductName, p.Quantity, p.Total]);
        Sheet(book, "Giderler", ["Tarih", "Tür", "Ödeme", "Tutar (₺)", "Açıklama", "Giren"], expenses,
            e => [e.Date.ToDateTime(TimeOnly.MinValue), Labels.Expense(e.Category), Labels.Method(e.Method), e.Amount, e.Description ?? "", e.CreatedBy ?? ""]);

        using var stream = new MemoryStream();
        book.SaveAs(stream);
        var name = from == to ? $"restoran-{from:yyyy-MM-dd}.xlsx" : $"restoran-{from:yyyy-MM-dd}_{to:yyyy-MM-dd}.xlsx";
        return TypedResults.File(stream.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name);
    }

    private static void Summary(IXLWorksheet ws, PeriodReport r)
    {
        (string Label, object Value)[] rows =
        [
            ("Dönem", $"{r.From:dd.MM.yyyy} – {r.To:dd.MM.yyyy}"),
            ("Toplam ciro", r.Total),
            ("Nakit", r.CashTotal),
            ("Kredi kartı", r.CardTotal),
            ("IBAN", r.IbanTotal),
            ("Veresiye", r.DebtTotal),
            ("Online (Trendyol)", r.OnlineTotal),
            ("Kapanan adisyon", r.PaidOrderCount),
            ("İptal edilen sipariş", r.CancelledOrderCount),
            ("İndirim", r.DiscountTotal),
            ("İkram", r.ComplimentaryTotal),
            ("Veresiye tahsilatı", r.CustomerCollections),
            ("Tedarikçi ödemesi", r.SupplierPayments),
            ("Giderler", r.ExpenseTotal),
            ("Mal alımı (tedarikçi)", r.SupplierPurchases),
            ("Net kâr", r.NetProfit),
        ];
        for (var i = 0; i < rows.Length; i++)
        {
            ws.Cell(i + 1, 1).Value = rows[i].Label;
            var cell = ws.Cell(i + 1, 2);
            switch (rows[i].Value)
            {
                case decimal d:
                    cell.Value = d;
                    cell.Style.NumberFormat.Format = MoneyFormat;
                    break;
                case int n:
                    cell.Value = n;
                    break;
                default:
                    cell.Value = rows[i].Value.ToString();
                    break;
            }
        }
        ws.Column(1).Style.Font.Bold = true;
        ws.Columns().AdjustToContents();
    }

    private static void Sheet<T>(XLWorkbook book, string name, string[] headers, IEnumerable<T> items, Func<T, object[]> row)
    {
        var ws = book.AddWorksheet(name);
        for (var c = 0; c < headers.Length; c++)
            ws.Cell(1, c + 1).Value = headers[c];
        var header = ws.Range(1, 1, 1, headers.Length);
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#E7F0EE");

        var r = 2;
        foreach (var item in items)
        {
            var values = row(item);
            for (var c = 0; c < values.Length; c++)
            {
                var cell = ws.Cell(r, c + 1);
                switch (values[c])
                {
                    case decimal d:
                        cell.Value = d;
                        cell.Style.NumberFormat.Format = MoneyFormat;
                        break;
                    case int n:
                        cell.Value = n;
                        break;
                    case DateTime dt:
                        cell.Value = dt;
                        cell.Style.DateFormat.Format = dt.TimeOfDay == TimeSpan.Zero ? "dd.mm.yyyy" : "dd.mm.yyyy hh:mm";
                        break;
                    default:
                        cell.Value = values[c]?.ToString() ?? "";
                        break;
                }
            }
            r++;
        }
        ws.SheetView.FreezeRows(1);
        if (r > 2)
            ws.Range(1, 1, r - 1, headers.Length).SetAutoFilter();
        ws.Columns().AdjustToContents(1, Math.Min(r, 500));
    }
}

/// <summary>Excel ve diğer çıktılar için Türkçe etiketler.</summary>
public static class Labels
{
    public static string Method(PaymentMethod m) => m switch
    {
        PaymentMethod.Cash => "Nakit",
        PaymentMethod.Card => "Kredi kartı",
        PaymentMethod.Iban => "IBAN",
        PaymentMethod.Debt => "Veresiye",
        PaymentMethod.Online => "Online",
        _ => m.ToString(),
    };

    public static string Channel(OrderChannel c) => c switch
    {
        OrderChannel.DineIn => "Masa",
        OrderChannel.Takeaway => "Paket",
        OrderChannel.Trendyol => "Trendyol",
        _ => c.ToString(),
    };

    public static string Expense(ExpenseCategory c) => c switch
    {
        ExpenseCategory.Rent => "Kira",
        ExpenseCategory.Electricity => "Elektrik",
        ExpenseCategory.Water => "Su",
        ExpenseCategory.NaturalGas => "Doğalgaz",
        ExpenseCategory.BottledGas => "Tüp",
        ExpenseCategory.Salary => "Maaş / avans",
        ExpenseCategory.Internet => "İnternet / telefon",
        ExpenseCategory.Tax => "Vergi / SGK",
        ExpenseCategory.Maintenance => "Bakım / onarım",
        ExpenseCategory.Cleaning => "Temizlik",
        ExpenseCategory.Packaging => "Ambalaj / sarf",
        _ => "Diğer",
    };
}
