using System.Globalization;
using Restoran.Api.Common;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Printing;

/// <summary>Fişlerin içeriği. Biçimi değiştirmek için sadece bu dosyaya bakmak yeterli.</summary>
public static class Tickets
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    private static string Money(decimal value) => value.ToString("N2", Tr);

    internal static string Title(Order order) =>
        order.Table?.Name ?? (order.Channel == OrderChannel.Trendyol ? "TRENDYOL" : "PAKET") + $" #{order.Id}";

    /// <summary>
    /// Mutfak fişi: sadece henüz bildirilmemiş değişiklikler. Yeni ürünler büyük, iptaller ters renkli basılır.
    /// </summary>
    public static byte[] Kitchen(Order order, string? waiter, DateTime localNow, int width)
    {
        var added = order.KitchenChanges.Where(i => i.KitchenDelta > 0).ToList();
        var removed = order.KitchenChanges.Where(i => i.KitchenDelta < 0).ToList();

        var p = new EscPos(width);
        p.Center().Big().Bold().Line(Title(order)).Big(false).Bold(false);
        p.Line($"#{order.Id} · {localNow:HH:mm}{(waiter is null ? "" : $" · {waiter}")}");
        if (order.External is { } external)
            p.Bold().Line($"{external.Source} sipariş {external.OrderCode ?? external.OrderNumber}").Bold(false);
        if (order.CustomerName is not null)
            p.Bold().Wrapped($"{order.CustomerName} · {order.CustomerPhone}").Bold(false);
        if (order.Note is not null)
            p.Bold().Wrapped($"Sipariş notu: {order.Note}").Bold(false);
        p.Left().Separator('=');

        foreach (var item in added)
        {
            p.Tall().Bold().Wrapped($"{item.KitchenDelta} x {item.ProductName}").Bold(false).Tall(false);
            if (item.Options is not null)
                p.Bold().Wrapped($"+ {item.Options}", "   ").Bold(false);
            if (item.Note is not null)
                p.Bold().Wrapped($">> {item.Note}", "   ").Bold(false);
        }

        if (removed.Count > 0)
        {
            if (added.Count > 0)
                p.Separator();
            foreach (var item in removed)
            {
                p.Tall().Inverted().Line($" İPTAL {-item.KitchenDelta} x {item.ProductName} ").Inverted(false).Tall(false);
                if (item.Options is not null)
                    p.Wrapped($"+ {item.Options}", "   ");
                if (item.Note is not null)
                    p.Wrapped($"({item.Note})", "   ");
            }
        }

        return p.Separator('=').Cut().ToArray();
    }

    /// <summary>Müşteriye verilen hesap fişi (adisyon).</summary>
    public static byte[] Bill(Order order, PrintSettings settings, string? waiter, DateTime localNow)
    {
        var p = new EscPos(settings.PaperWidth == 58 ? 32 : 48);

        p.Center();
        if (settings.RestaurantName is not null)
            p.Big().Bold().Wrapped(settings.RestaurantName, width: p.Width / 2).Big(false).Bold(false);
        p.Line($"{Title(order)} · Adisyon #{order.Id}");
        if (order.CustomerName is not null)
        {
            p.Bold().Wrapped($"{order.CustomerName} · {order.CustomerPhone}").Bold(false);
            if (order.DeliveryAddress is not null)
                p.Wrapped(order.DeliveryAddress);
            if (order.CourierName is not null)
                p.Line($"Kurye: {order.CourierName}");
        }
        p.Line($"{localNow:dd.MM.yyyy HH:mm}{(waiter is null ? "" : $" · {waiter}")}");
        p.Left().Separator();

        foreach (var item in order.Items.Where(i => !i.IsCancelled))
        {
            p.Wrapped(item.IsComplimentary ? $"{item.ProductName} (İKRAM)" : item.ProductName);
            if (item.Options is not null)
                p.Wrapped(item.Options, "  ");
            p.Columns($"  {item.Quantity} x {Money(item.UnitPrice)}", Money(item.LineTotal));
        }
        p.Separator();

        if (order.DiscountAmount > 0 || order.ComplimentaryAmount > 0)
            p.Columns("Ara toplam", Money(order.Subtotal + order.ComplimentaryAmount));
        if (order.ComplimentaryAmount > 0)
            p.Columns("İkram", "-" + Money(order.ComplimentaryAmount));
        if (order.DiscountAmount > 0)
            p.Columns(order.DiscountKind == DiscountKind.Percent ? $"İndirim (%{order.DiscountValue:0.##})" : "İndirim", "-" + Money(order.DiscountAmount));

        // Toplam büyük basılır; büyük yazıda satıra yarısı kadar karakter sığar.
        p.Big().Bold().Columns("TOPLAM", Money(order.Total) + " TL", p.Width / 2).Big(false).Bold(false);

        if (order.Payments.Count > 0)
        {
            p.Separator();
            foreach (var payment in order.Payments)
                p.Columns(MethodName(payment.Method), Money(payment.Amount));
            if (order.Remaining > 0)
                p.Bold().Columns("KALAN", Money(order.Remaining) + " TL").Bold(false);
        }

        if (settings.ReceiptFooter is not null)
            p.Separator().Center().Wrapped(settings.ReceiptFooter).Left();

        p.Center().Line("Mali değeri yoktur");
        if (settings.ReceiptSignature is not null)
            p.Small().Wrapped(settings.ReceiptSignature).Small(false);
        p.Left();
        return p.Cut().ToArray();
    }

    /// <summary>Bağlantı denemesi için kısa fiş.</summary>
    public static byte[] Test(string printerName, DateTime localNow, int width)
    {
        var p = new EscPos(width);
        p.Center().Big().Bold().Line("TEST FİŞİ").Big(false).Bold(false);
        p.Line(printerName);
        p.Line("Yazıcı bağlantısı çalışıyor.");
        p.Line("Türkçe: ĞÜŞİÖÇ ğüşıöç");
        p.Line(localNow.ToString("dd.MM.yyyy HH:mm"));
        p.Left().Separator();
        return p.Cut().ToArray();
    }

    private static string MethodName(PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => "Nakit",
        PaymentMethod.Card => "Kredi kartı",
        PaymentMethod.Iban => "IBAN",
        PaymentMethod.Online => "Online (ödenmiş)",
        _ => "Veresiye",
    };
}
