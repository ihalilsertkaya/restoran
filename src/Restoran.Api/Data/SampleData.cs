using Microsoft.EntityFrameworkCore;
using Restoran.Api.Common;
using Restoran.Api.Domain;

namespace Restoran.Api.Data;

/// <summary>Geliştirme ortamında boş veritabanına örnek menü ve masalar ekler.</summary>
public static class SampleData
{
    public static async Task AddIfEmptyAsync(AppDbContext db)
    {
        await AddUsersIfEmptyAsync(db);
        if (await db.Categories.AnyAsync())
            return;

        db.Categories.AddRange(
            Category("Çorbalar", 1, ("Mercimek Çorbası", 90m), ("Ezogelin Çorbası", 90m)),
            Category("Ana Yemekler", 2, ("Adana Kebap", 380m), ("Tavuk Şiş", 300m), ("Köfte", 320m)),
            Category("Tatlılar", 3, ("Künefe", 180m), ("Sütlaç", 120m)),
            Category("İçecekler", 4, ("Ayran", 40m), ("Kola", 60m), ("Çay", 20m)));

        for (var i = 1; i <= 8; i++)
            db.Tables.Add(new DiningTable { Name = $"Masa {i}", Area = i <= 6 ? "Salon" : "Bahçe", SortOrder = i });

        await db.SaveChangesAsync();
    }

    private static Category Category(string name, int sortOrder, params (string Name, decimal Price)[] products) => new()
    {
        Name = name,
        SortOrder = sortOrder,
        Products = products
            .Select((p, i) => new Product { Name = p.Name, Price = p.Price, SortOrder = i + 1 })
            .ToList(),
    };

    /// <summary>Sadece geliştirme: Yönetici 1234, Kasa 2222, Garson 1111.</summary>
    private static async Task AddUsersIfEmptyAsync(AppDbContext db)
    {
        if (await db.Users.AnyAsync())
            return;

        db.Users.AddRange(
            new User { Name = "Yönetici", Role = UserRole.Admin, PinHash = PinHasher.Hash("1234") },
            new User { Name = "Kasa", Role = UserRole.Cashier, PinHash = PinHasher.Hash("2222") },
            new User { Name = "Garson Ali", Role = UserRole.Waiter, PinHash = PinHasher.Hash("1111") });
        await db.SaveChangesAsync();
    }
}
