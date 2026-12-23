using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Printing;

/// <summary>Arka plan işlerinin (Trendyol siparişi kabul/iptal) mutfağa fiş basması. Yazıcı yoksa sipariş kaybolmaz, uyarı döner.</summary>
public static class KitchenPrinting
{
    /// <summary>Bildirilmemiş değişiklikleri mutfağa basar ve işaretler. Başarısızsa hata metnini döndürür, null = sorun yok.</summary>
    public static async Task<string?> TrySendAsync(AppDbContext db, Order order, DateTime utcNow, CancellationToken ct)
    {
        if (order.KitchenChanges.Count == 0)
            return null;
        if (await KitchenSettings.LoadModeAsync(db, ct) == KitchenMode.Off)
        {
            order.MarkSentToKitchen();
            return null;
        }
        try
        {
            await KitchenDispatch.SendAsync(db, order, order.External?.Source, utcNow, insidePrinterLock: false, ct);
            return null;
        }
        catch (DomainException e)
        {
            return e.Message;
        }
    }
}
