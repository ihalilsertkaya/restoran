using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;
using Restoran.Api.Features.Printing;

namespace Restoran.Api.Features.Trendyol;

public record SyncResult(int Created, int Updated);

/// <summary>
/// Trendyol siparişlerinin adisyona çevrilmesi ve durum bildirimleri. Sipariş akışı:
/// Created → (kabul) Picking → (hazır) Invoiced → (yola çıktı) Shipped → (teslim) Delivered; reddedilirse UnSupplied.
/// </summary>
public static class TrendyolOrders
{
    /// <summary>Yeni içe aktarılacak durumlar: bağlantıdan önce biten eski siparişler adisyon açmaz.</summary>
    private static readonly string[] ActiveStatuses = ["Created", "Picking", "Invoiced", "Shipped"];

    /// <summary>Restoran kaynaklı iptal nedenleri (Model 1'e özel olanlar dahil).</summary>
    public static readonly Dictionary<int, string> RejectReasons = new()
    {
        [621] = "Tedarik problemi",
        [622] = "Mağaza kapalı",
        [623] = "Mağaza siparişi hazırlayamıyor",
        [624] = "Yüksek yoğunluk / kurye yok",
        [626] = "Alan dışı",
        [627] = "Sipariş karışıklığı",
    };

    private const string LastSyncKey = "trendyol.lastSyncMs";

    public static IQueryable<Order> Query(AppDbContext db) => db.Orders
        .Include(o => o.Items).Include(o => o.Payments).Include(o => o.External)
        .AsSplitQuery();

    // ------------------------------------------------------------------ çekme
    /// <summary>
    /// Son eşitlemeden bu yana değişen paketleri çeker (kısa bir örtüşmeyle) ve henüz kabul edilmemiş (Created) paketleri
    /// ayrıca sorgular; hiçbir sipariş kaçmasın. Aynı paket iki kez adisyon açmaz.
    /// </summary>
    public static async Task<SyncResult> SyncAsync(AppDbContext db, ITrendyolApi api, TrendyolSettings cfg, DateTime utcNow, CancellationToken ct)
    {
        var nowMs = new DateTimeOffset(utcNow).ToUnixTimeMilliseconds();
        var last = long.TryParse(await SettingsStore.GetAsync(db, LastSyncKey, ct), out var l) ? l : nowMs - 24 * 3600_000L;
        var from = Math.Max(0, last - 120_000); // 2 dk örtüşme: sınırda değişen paket kaçmasın

        var packages = new Dictionary<string, TrendyolPackage>();
        for (var page = 0; page < 20; page++)
        {
            var result = await api.GetPackagesAsync(cfg.StoreId, null, from, nowMs, page, 50, ct);
            foreach (var p in result.Packages) packages[p.Id] = p;
            if (page + 1 >= result.TotalPages) break;
        }
        var waiting = await api.GetPackagesAsync(cfg.StoreId, ["Created"], null, null, 0, 50, ct);
        foreach (var p in waiting.Packages) packages[p.Id] = p;

        var map = await db.TrendyolProductMaps.ToDictionaryAsync(m => m.TrendyolProductId, m => m.ProductId, ct);
        int created = 0, updated = 0;
        foreach (var package in packages.Values.OrderBy(p => p.Created))
        {
            switch (await UpsertAsync(db, package, map, utcNow, ct))
            {
                case Upsert.Created: created++; break;
                case Upsert.Updated: updated++; break;
            }
        }

        await SettingsStore.SetAsync(db, LastSyncKey, nowMs.ToString(), ct);
        await db.SaveChangesAsync(ct);
        return new SyncResult(created, updated);
    }

    private enum Upsert { None, Created, Updated }

    private static async Task<Upsert> UpsertAsync(AppDbContext db, TrendyolPackage p, Dictionary<long, int> map, DateTime utcNow, CancellationToken ct)
    {
        var order = await Query(db).FirstOrDefaultAsync(o => o.External!.Source == ExternalOrder.Trendyol && o.External.PackageId == p.Id, ct);
        if (order is null)
        {
            // Bağlantıdan önce teslim/iptal olmuş eski siparişler içe aktarılmaz.
            if (!ActiveStatuses.Contains(p.Status) || p.Lines.Count == 0)
                return Upsert.None;
            return await CreateAsync(db, p, map, utcNow, ct) ? Upsert.Created : Upsert.None;
        }

        var external = order.External!;
        var changed = false;
        if (external.Status != p.Status)
        {
            changed = true;
            external.Status = p.Status;
            if (order.Status == OrderStatus.Open)
            {
                if (p.Status is "Cancelled" or "UnSupplied")
                {
                    order.Cancel(utcNow);
                    await KitchenPrinting.TrySendAsync(db, order, utcNow, ct); // mutfağa gitmişse İPTAL fişi
                }
                else if (p.Status == "Delivered")
                    FinalizeDelivery(order, utcNow);
            }
        }
        if (p.HasCancelledItems && !external.PartialCancel)
        {
            external.PartialCancel = true;
            changed = true;
        }
        return changed ? Upsert.Updated : Upsert.None;
    }

    private static async Task<bool> CreateAsync(AppDbContext db, TrendyolPackage p, Dictionary<long, int> map, DateTime utcNow, CancellationToken ct)
    {
        var order = Order.Open(OrderChannel.Trendyol, null, p.Note, utcNow);
        foreach (var line in p.Lines.Where(l => l.Quantity > 0))
            order.AddExternalItem(line.Name, line.Quantity, line.UnitPrice, line.Options, null,
                line.ProductId is { } id && map.TryGetValue(id, out var local) ? local : null);
        if (order.Items.Count == 0)
            return false;

        order.AttachExternal(new ExternalOrder
        {
            Source = ExternalOrder.Trendyol,
            PackageId = p.Id,
            OrderNumber = p.OrderNumber,
            OrderCode = p.OrderCode,
            Status = p.Status,
            ExternalTotal = p.TotalPrice,
            CustomerName = p.CustomerName,
            CustomerPhone = p.Phone,
            Address = p.Address,
            CustomerNote = p.Note,
            PaymentType = p.PaymentType,
            PaymentDetail = p.PaymentDetail,
            IsPrepaid = p.IsPrepaid,
            IsStorePickup = p.StorePickup,
            IsOwnCourier = p.OwnCourier,
            PreparationMinutes = p.PrepMinutes is > 0 ? p.PrepMinutes : null,
            ReceivedAt = utcNow,
            PartialCancel = p.HasCancelledItems,
            ItemIdsJson = JsonSerializer.Serialize(p.AllItemIds),
            RawJson = p.Raw,
        });
        db.Orders.Add(order);
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException)
        {
            // Aynı paketi başka bir eşitleme az önce ekledi (benzersiz indeks): sorun değil, yoksay.
            db.Entry(order).State = EntityState.Detached;
            foreach (var item in order.Items) db.Entry(item).State = EntityState.Detached;
            if (order.External is not null) db.Entry(order.External).State = EntityState.Detached;
            return false;
        }
    }

    // ------------------------------------------------------------------ eylemler
    /// <summary>Siparişi kabul eder ("Picking"); hazırlık süresi müşteriye gösterilir. Mutfak fişi basılamazsa uyarı döner, sipariş yine kabul edilmiştir.</summary>
    public static async Task<string?> AcceptAsync(AppDbContext db, ITrendyolApi api, int orderId, int prepMinutes, DateTime utcNow, CancellationToken ct)
    {
        if (prepMinutes is < 5 or > 90)
            throw new DomainException("Hazırlık süresi 5 ile 90 dakika arasında olmalı.");
        var order = await LoadAsync(db, orderId, ct);
        var ext = order.External!;
        EnsureOpenStatus(order, ext, "Created", "kabul edilebilir");

        await api.AcceptAsync(ext.PackageId, prepMinutes, ct);
        ext.Status = "Picking";
        ext.AcceptedAt = utcNow;
        ext.PreparationMinutes = prepMinutes;

        var warning = await KitchenPrinting.TrySendAsync(db, order, utcNow, ct);
        await db.SaveChangesAsync(ct);
        return warning;
    }

    /// <summary>Hazırlık bitti ("Invoiced").</summary>
    public static async Task ReadyAsync(AppDbContext db, ITrendyolApi api, int orderId, DateTime utcNow, CancellationToken ct)
    {
        var order = await LoadAsync(db, orderId, ct);
        var ext = order.External!;
        EnsureOpenStatus(order, ext, "Picking", "hazır olarak işaretlenebilir");
        await api.ReadyAsync(ext.PackageId, Ms(utcNow), ct);
        ext.Status = "Invoiced";
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Kendi kuryemiz yola çıktı ("Shipped"). Sadece Model 1 (kendi kurye) için.</summary>
    public static async Task ShipAsync(AppDbContext db, ITrendyolApi api, int orderId, DateTime utcNow, CancellationToken ct)
    {
        var order = await LoadAsync(db, orderId, ct);
        var ext = order.External!;
        if (!ext.IsOwnCourier)
            throw new DomainException("Yola çıktı bildirimi sadece kendi kuryesiyle teslim eden restoranlar içindir (teslimatı Trendyol kuryesi yapıyor).");
        if (order.Status != OrderStatus.Open || ext.Status is not ("Picking" or "Invoiced"))
            throw new DomainException("Sipariş önce kabul edilmeli, sonra yola çıkabilir.");
        await api.ShipAsync(ext.PackageId, Ms(utcNow), ct);
        ext.Status = "Shipped";
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Kendi kuryemiz teslim etti: Trendyol'a bildirilir, ödeme alınmış sayılır ve adisyon kapanır.</summary>
    public static async Task DeliverAsync(AppDbContext db, ITrendyolApi api, int orderId, DateTime utcNow, CancellationToken ct)
    {
        var order = await LoadAsync(db, orderId, ct);
        var ext = order.External!;
        if (!ext.IsOwnCourier && !ext.IsStorePickup)
            throw new DomainException("Teslim bildirimi sadece kendi kuryesiyle teslim eden restoranlar (veya gel-al siparişler) içindir.");
        if (order.Status != OrderStatus.Open || ext.Status is not ("Picking" or "Invoiced" or "Shipped"))
            throw new DomainException("Sipariş teslim edilebilecek durumda değil.");
        await api.DeliverAsync(ext.PackageId, Ms(utcNow), ct);
        ext.Status = "Delivered";
        FinalizeDelivery(order, utcNow);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Siparişi reddeder/iptal eder ("UnSupplied"): tüm kalemler, restoran kaynaklı bir nedenle.</summary>
    public static async Task RejectAsync(AppDbContext db, ITrendyolApi api, int orderId, int reasonId, DateTime utcNow, CancellationToken ct)
    {
        if (!RejectReasons.ContainsKey(reasonId))
            throw new DomainException("Geçersiz iptal nedeni.");
        var order = await LoadAsync(db, orderId, ct);
        var ext = order.External!;
        if (order.Status != OrderStatus.Open || ext.Status is not ("Created" or "Picking" or "Invoiced"))
            throw new DomainException("Bu sipariş artık reddedilemez.");

        var itemIds = JsonSerializer.Deserialize<List<string>>(ext.ItemIdsJson ?? "[]") ?? [];
        await api.RejectAsync(ext.PackageId, itemIds, reasonId, ct);
        ext.Status = "UnSupplied";
        order.Cancel(utcNow);
        await KitchenPrinting.TrySendAsync(db, order, utcNow, ct); // mutfağa gitmişse İPTAL fişi
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Teslim edilen siparişin parası: önceden ödenmişse Online, kapıda ödemede seçilen yöntem (nakit / kart).</summary>
    private static void FinalizeDelivery(Order order, DateTime utcNow)
    {
        if (order.Status != OrderStatus.Open)
            return;
        if (order.Remaining > 0)
            order.AddPayment(order.Remaining, PaymentFor(order.External!), utcNow, takenBy: order.External!.Source);
        else
            order.CloseWithoutPayment(utcNow);
    }

    public static PaymentMethod PaymentFor(ExternalOrder ext)
    {
        if (ext.IsPrepaid)
            return PaymentMethod.Online;
        return string.Equals(ext.PaymentDetail, "CASH", StringComparison.OrdinalIgnoreCase) ? PaymentMethod.Cash : PaymentMethod.Card;
    }

    private static void EnsureOpenStatus(Order order, ExternalOrder ext, string required, string what)
    {
        if (order.Status != OrderStatus.Open || ext.Status != required)
            throw new DomainException($"Sipariş şu an \"{ext.Status}\" durumunda; sadece \"{required}\" durumundaki sipariş {what}.");
    }

    private static async Task<Order> LoadAsync(AppDbContext db, int orderId, CancellationToken ct)
    {
        var order = await Query(db).FirstOrDefaultAsync(o => o.Id == orderId, ct);
        if (order?.External is null || order.External.Source != ExternalOrder.Trendyol)
            throw new DomainException("Trendyol siparişi bulunamadı.");
        return order;
    }

    private static long Ms(DateTime utc) => new DateTimeOffset(utc).ToUnixTimeMilliseconds();
}
