using Microsoft.EntityFrameworkCore;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Common;

/// <summary>Settings tablosundan tek anahtar okuma/yazma (SaveChanges çağıran tarafta).</summary>
public static class SettingsStore
{
    public static async Task<string?> GetAsync(AppDbContext db, string key, CancellationToken ct) =>
        await db.Settings.Where(s => s.Key == key).Select(s => s.Value).FirstOrDefaultAsync(ct);

    public static async Task SetAsync(AppDbContext db, string key, string? value, CancellationToken ct)
    {
        var setting = await db.Settings.FindAsync([key], ct);
        if (setting is null)
            db.Settings.Add(new Setting { Key = key, Value = value });
        else
            setting.Value = value;
    }
}
