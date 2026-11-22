using Microsoft.EntityFrameworkCore;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Trendyol;

/// <summary>
/// Arka planda Trendyol'dan yeni siparişleri çeker (sorgulama; dışarıdan erişilecek adres gerekmez), isteğe bağlı otomatik kabul
/// eder ve menü "tükendi" durumunu eşitler. Hata olursa (internet yok vb.) restoran sistemi etkilenmez, bir sonraki turda yeniden dener.
/// </summary>
public class TrendyolWorker(IServiceScopeFactory scopes, ITrendyolApiFactory factory, TimeProvider clock, ILogger<TrendyolWorker> logger) : BackgroundService
{
    public const string LastOkKey = "trendyol.lastOk";
    public const string LastErrorKey = "trendyol.lastError";
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan MenuEvery = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var nextMenu = DateTimeOffset.MinValue;
        using var timer = new PeriodicTimer(Tick);
        try
        {
            do
            {
                var now = clock.GetUtcNow();
                await RunOnceAsync(syncMenu: now >= nextMenu, stoppingToken);
                if (now >= nextMenu)
                    nextMenu = now + MenuEvery;
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>Tek tur: siparişleri çek, otomatik kabul, (isteniyorsa) menüyü eşitle. Test edilebilsin diye ayrı.</summary>
    public async Task RunOnceAsync(bool syncMenu, CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var cfg = await TrendyolSettings.LoadAsync(db, ct);
            if (!cfg.Enabled || !cfg.IsConfigured)
                return;

            var (api, settings) = await factory.CreateAsync(db, ct);
            var utcNow = clock.GetUtcNow().UtcDateTime;
            await TrendyolOrders.SyncAsync(db, api, settings, utcNow, ct);

            if (settings.AutoAccept)
            {
                var waiting = await db.Orders.Where(o => o.Status == OrderStatus.Open && o.External != null && o.External.Status == "Created")
                    .Select(o => o.Id).ToListAsync(ct);
                foreach (var id in waiting)
                {
                    try
                    {
                        await TrendyolOrders.AcceptAsync(db, api, id, settings.DefaultPrepMinutes, utcNow, ct);
                    }
                    catch (DomainException e)
                    {
                        logger.LogWarning("Trendyol siparişi {Id} otomatik kabul edilemedi: {Message}", id, e.Message);
                    }
                }
            }

            if (syncMenu && settings.SyncMenu && settings.StoreId is { } storeId)
                await TrendyolMenuSync.SyncAvailabilityAsync(db, api, storeId, ct);

            await SettingsStore.SetAsync(db, LastOkKey, utcNow.ToString("O"), ct);
            await SettingsStore.SetAsync(db, LastErrorKey, null, ct);
            await db.SaveChangesAsync(ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogWarning("Trendyol eşitlemesi başarısız: {Message}", e.Message);
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                await SettingsStore.SetAsync(db, LastErrorKey, $"{clock.GetUtcNow().UtcDateTime:O}|{e.Message}", ct);
                await db.SaveChangesAsync(ct);
            }
            catch (Exception inner) when (inner is not OperationCanceledException)
            {
                logger.LogWarning("Trendyol hata kaydı yazılamadı: {Message}", inner.Message);
            }
        }
    }
}
