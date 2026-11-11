using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Restoran.Api.Data;

public static class DatabaseSetup
{
    public static async Task InitializeDatabaseAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        EnsureDataDirectoryExists(db);
        await db.Database.MigrateAsync();

        // WAL: birden fazla tablet aynı anda okuyup yazarken kilitlenmeyi azaltır.
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");

        if (app.Environment.IsDevelopment())
            await SampleData.AddIfEmptyAsync(db);
    }

    private static void EnsureDataDirectoryExists(AppDbContext db)
    {
        var dataSource = new SqliteConnectionStringBuilder(db.Database.GetConnectionString()).DataSource;
        var directory = Path.GetDirectoryName(Path.GetFullPath(dataSource));
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);
    }
}
