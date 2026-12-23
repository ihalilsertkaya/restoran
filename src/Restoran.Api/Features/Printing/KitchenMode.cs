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

/// <summary>Mutfağa giden sipariş nereye düşer: yazıcıya, mutfak ekranına ya da ikisine.</summary>
public enum KitchenOutput { Printer, Screen, Both }

public record KitchenSettings(KitchenMode Mode, KitchenOutput Output = KitchenOutput.Printer)
{
    private const string Key = "kitchen.mode";
    private const string OutputKey = "kitchen.output";

    public static async Task<KitchenOutput> LoadOutputAsync(AppDbContext db, CancellationToken ct)
    {
        var value = await db.Settings.Where(s => s.Key == OutputKey).Select(s => s.Value).FirstOrDefaultAsync(ct);
        return Enum.TryParse<KitchenOutput>(value, out var output) ? output : KitchenOutput.Printer;
    }

    public static async Task SaveOutputAsync(AppDbContext db, KitchenOutput output, CancellationToken ct)
    {
        var setting = await db.Settings.FirstOrDefaultAsync(s => s.Key == OutputKey, ct);
        if (setting is null)
            db.Settings.Add(new Setting { Key = OutputKey, Value = output.ToString() });
        else
            setting.Value = output.ToString();
        await db.SaveChangesAsync(ct);
    }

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
