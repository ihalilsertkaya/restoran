using Microsoft.EntityFrameworkCore;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Printing;

/// <summary>
/// Mutfak fişi nasıl çıkacak:
/// Kapalı = hiç basılmaz (mutfak ekranda bakar ya da yazıcı yok);
/// Elle = garson "Mutfağa gönder"e basar (eski davranış);
/// Otomatik = adisyondan çıkarken ve ödeme alınınca kendiliğinden gönderilir, Trendyol siparişi kabul edilince basılır.
/// </summary>
public enum KitchenMode { Off, Manual, Auto }

public record KitchenSettings(KitchenMode Mode)
{
    private const string Key = "kitchen.mode";

    public static async Task<KitchenMode> LoadModeAsync(AppDbContext db, CancellationToken ct)
    {
        var value = await db.Settings.Where(s => s.Key == Key).Select(s => s.Value).FirstOrDefaultAsync(ct);
        return Enum.TryParse<KitchenMode>(value, out var mode) ? mode : KitchenMode.Manual;
    }

    public static async Task SaveModeAsync(AppDbContext db, KitchenMode mode, CancellationToken ct)
    {
        var setting = await db.Settings.FirstOrDefaultAsync(s => s.Key == Key, ct);
        if (setting is null)
            db.Settings.Add(new Setting { Key = Key, Value = mode.ToString() });
        else
            setting.Value = mode.ToString();
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Mutfak fişi kapalıysa yapılan değişiklikler "bildirildi" sayılır; böylece bekleyen fiş birikmez.</summary>
    public static async Task ApplyAsync(AppDbContext db, Order order, CancellationToken ct)
    {
        if (order.KitchenChanges.Count > 0 && await LoadModeAsync(db, ct) == KitchenMode.Off)
            order.MarkSentToKitchen();
    }
}
