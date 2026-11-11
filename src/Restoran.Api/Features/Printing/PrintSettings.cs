using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Printing;

/// <summary>
/// Fiş yazıcısı (hesap fişi) ve isteğe bağlı ayrı mutfak yazıcısı.
/// Mutfak yazıcısı boşsa mutfak fişleri de fiş yazıcısından çıkar.
/// </summary>
public record PrintSettings(
    [MaxLength(100)] string? ReceiptHost,
    [Range(1, 65535)] int ReceiptPort,
    [MaxLength(100)] string? KitchenHost,
    [Range(1, 65535)] int KitchenPort,
    [Range(58, 80)] int PaperWidth,
    [MaxLength(60)] string? RestaurantName,
    [MaxLength(200)] string? ReceiptFooter,
    /// <summary>Hesap fişinin en altında küçük yazıyla basılan tek satır (ör. yazılım firması). Boşsa basılmaz.</summary>
    [MaxLength(80)] string? ReceiptSignature = null)
{
    public const int DefaultPort = 9100;

    private static readonly Dictionary<string, string> Keys = new()
    {
        [nameof(ReceiptHost)] = "printer.host",
        [nameof(ReceiptPort)] = "printer.port",
        [nameof(KitchenHost)] = "kitchen.host",
        [nameof(KitchenPort)] = "kitchen.port",
        [nameof(PaperWidth)] = "printer.width",
        [nameof(RestaurantName)] = "restaurant.name",
        [nameof(ReceiptFooter)] = "receipt.footer",
        [nameof(ReceiptSignature)] = "receipt.signature",
    };

    /// <summary>Satıra sığan karakter: 80 mm → 48, 58 mm → 32.</summary>
    [JsonIgnore]
    public int Columns => PaperWidth == 58 ? 32 : 48;

    [JsonIgnore]
    public (string Host, int Port)? Receipt => ReceiptHost is null ? null : (ReceiptHost, ReceiptPort);

    [JsonIgnore]
    public (string Host, int Port)? Kitchen => KitchenHost is null ? Receipt : (KitchenHost, KitchenPort);

    public static async Task<PrintSettings> LoadAsync(AppDbContext db, CancellationToken ct)
    {
        var keys = Keys.Values.ToList();
        var values = await db.Settings.Where(s => keys.Contains(s.Key)).ToDictionaryAsync(s => s.Key, s => s.Value, ct);
        string? Text(string name) => values.GetValueOrDefault(Keys[name]);
        int Number(string name, int fallback) => int.TryParse(Text(name), out var n) ? n : fallback;

        return new PrintSettings(
            Text(nameof(ReceiptHost)),
            Number(nameof(ReceiptPort), DefaultPort),
            Text(nameof(KitchenHost)),
            Number(nameof(KitchenPort), DefaultPort),
            Number(nameof(PaperWidth), 80) == 58 ? 58 : 80,
            Text(nameof(RestaurantName)),
            Text(nameof(ReceiptFooter)),
            Text(nameof(ReceiptSignature)));
    }

    public async Task SaveAsync(AppDbContext db, CancellationToken ct)
    {
        await Set(nameof(ReceiptHost), Clean(ReceiptHost));
        await Set(nameof(ReceiptPort), ReceiptPort.ToString());
        await Set(nameof(KitchenHost), Clean(KitchenHost));
        await Set(nameof(KitchenPort), KitchenPort.ToString());
        await Set(nameof(PaperWidth), (PaperWidth == 58 ? 58 : 80).ToString());
        await Set(nameof(RestaurantName), Clean(RestaurantName));
        await Set(nameof(ReceiptFooter), Clean(ReceiptFooter));
        await Set(nameof(ReceiptSignature), Clean(ReceiptSignature));
        await db.SaveChangesAsync(ct);

        async Task Set(string name, string? value)
        {
            var setting = await db.Settings.FindAsync([Keys[name]], ct);
            if (setting is null)
                db.Settings.Add(new Setting { Key = Keys[name], Value = value });
            else
                setting.Value = value;
        }
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
