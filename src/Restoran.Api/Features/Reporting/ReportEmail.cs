using System.Globalization;
using System.Net;
using System.Text;
using Restoran.Api.Features.Reports;

namespace Restoran.Api.Features.Reporting;

/// <summary>Raporu mail istemcilerinde düzgün görünen, satır içi stilli basit bir HTML'e çevirir.</summary>
public static class ReportEmail
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public static (string Subject, string Html) Render(
        ReportKind kind, PeriodReport report, PeriodReport? previous, string? restaurantName)
    {
        var name = string.IsNullOrWhiteSpace(restaurantName) ? "Restoran" : restaurantName.Trim();
        var title = kind switch
        {
            ReportKind.Daily => "Günlük rapor",
            ReportKind.Weekly => "Haftalık rapor",
            _ => "Aylık rapor",
        };
        var range = Range(kind, report);
        var subject = $"{name} · {title} · {range} · {Money(report.Total)}";

        var html = new StringBuilder();
        html.Append("<div style=\"font-family:Arial,Helvetica,sans-serif;max-width:560px;margin:0 auto;color:#1f2937\">");
        html.Append($"<h2 style=\"margin:0 0 4px\">{E(name)}</h2>");
        html.Append($"<p style=\"margin:0 0 16px;color:#6b7280\">{E(title)} · {E(range)}</p>");

        html.Append("<div style=\"background:#f3f4f6;border-radius:12px;padding:16px;margin-bottom:16px\">");
        html.Append("<div style=\"font-size:13px;color:#6b7280\">Toplam satış</div>");
        html.Append($"<div style=\"font-size:28px;font-weight:bold\">{Money(report.Total)}</div>");
        if (previous is { Total: > 0 })
        {
            var change = (report.Total - previous.Total) / previous.Total * 100;
            var color = change >= 0 ? "#16a34a" : "#dc2626";
            var sign = change >= 0 ? "+" : "−";
            html.Append($"<div style=\"font-size:13px;color:{color}\">{sign}%{Math.Abs(change).ToString("N0", Tr)} {E(Comparison(kind))} ({Money(previous.Total)})</div>");
        }
        html.Append("</div>");

        html.Append("<table style=\"width:100%;border-collapse:collapse;font-size:15px\">");
        Row(html, "Ödenen adisyon", report.PaidOrderCount.ToString(Tr));
        Row(html, "İptal edilen adisyon", report.CancelledOrderCount.ToString(Tr));
        Row(html, "Nakit", Money(report.CashTotal));
        Row(html, "Kart", Money(report.CardTotal));
        Row(html, "IBAN", Money(report.IbanTotal));
        if (report.OnlineTotal > 0)
            Row(html, "Online (Trendyol, önceden ödenmiş)", Money(report.OnlineTotal));
        Row(html, "Borca yazılan (veresiye)", Money(report.DebtTotal));
        Row(html, "Eski borç tahsilatı", Money(report.CustomerCollections));
        Row(html, "Tedarikçi ödemesi", Money(report.SupplierPayments));
        Row(html, "İndirim", Money(report.DiscountTotal));
        Row(html, "İkram", Money(report.ComplimentaryTotal));
        Row(html, "Kasadaki nakit", Money(report.CashInDrawer), bold: true);
        html.Append("</table>");

        if (report.Days.Count > 1)
        {
            html.Append("<h3 style=\"margin:20px 0 8px\">Gün gün satış</h3>");
            var max = report.Days.Max(d => d.Total);
            html.Append("<table style=\"width:100%;border-collapse:collapse;font-size:14px\">");
            foreach (var day in report.Days)
            {
                var width = max > 0 ? (int)Math.Round(day.Total / max * 100) : 0;
                html.Append("<tr>");
                html.Append($"<td style=\"padding:4px 0;width:110px;color:#6b7280\">{E(day.Date.ToString("d MMM ddd", Tr))}</td>");
                html.Append($"<td style=\"padding:4px 8px\"><div style=\"background:#16a34a;height:8px;border-radius:4px;width:{width}%\"></div></td>");
                html.Append($"<td style=\"padding:4px 0;text-align:right;white-space:nowrap\">{Money(day.Total)}</td>");
                html.Append("</tr>");
            }
            html.Append("</table>");
        }

        if (report.TopProducts.Count > 0)
        {
            html.Append("<h3 style=\"margin:20px 0 8px\">En çok satanlar</h3>");
            html.Append("<table style=\"width:100%;border-collapse:collapse;font-size:14px\">");
            foreach (var p in report.TopProducts)
            {
                html.Append("<tr>");
                html.Append($"<td style=\"padding:4px 0\">{E(p.ProductName)}</td>");
                html.Append($"<td style=\"padding:4px 0;text-align:right\">{p.Quantity.ToString(Tr)} adet</td>");
                html.Append($"<td style=\"padding:4px 0;text-align:right;white-space:nowrap\">{Money(p.Total)}</td>");
                html.Append("</tr>");
            }
            html.Append("</table>");
        }

        html.Append("<p style=\"margin-top:24px;font-size:12px;color:#9ca3af\">Bu rapor restoran sistemi tarafından otomatik gönderildi.</p>");
        html.Append("</div>");
        return (subject, html.ToString());
    }

    public static (string Subject, string Html) RenderTest(string? restaurantName)
    {
        var name = string.IsNullOrWhiteSpace(restaurantName) ? "Restoran" : restaurantName.Trim();
        return ($"{name} · Test e-postası",
            "<div style=\"font-family:Arial,sans-serif\"><h3>E-posta ayarları çalışıyor ✔</h3>" +
            "<p>Bu bir test mesajıdır. Günlük, haftalık ve aylık raporlar bu adrese gelecek.</p></div>");
    }

    private static void Row(StringBuilder html, string label, string value, bool bold = false)
    {
        var weight = bold ? "font-weight:bold;" : "";
        html.Append($"<tr><td style=\"padding:6px 0;border-bottom:1px solid #e5e7eb;{weight}\">{E(label)}</td>");
        html.Append($"<td style=\"padding:6px 0;border-bottom:1px solid #e5e7eb;text-align:right;{weight}\">{E(value)}</td></tr>");
    }

    private static string Range(ReportKind kind, PeriodReport r) => kind switch
    {
        ReportKind.Daily => r.From.ToString("d MMMM yyyy dddd", Tr),
        ReportKind.Weekly => $"{r.From.ToString("d MMM", Tr)} – {r.To.ToString("d MMM yyyy", Tr)}",
        _ => r.From.ToString("MMMM yyyy", Tr),
    };

    private static string Comparison(ReportKind kind) => kind switch
    {
        ReportKind.Daily => "geçen haftanın aynı gününe göre",
        ReportKind.Weekly => "önceki haftaya göre",
        _ => "önceki aya göre",
    };

    private static string Money(decimal value) => value.ToString("N2", Tr) + " ₺";

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
