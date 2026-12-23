using Microsoft.EntityFrameworkCore;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Stock;

/// <summary>
/// Satılan ürünlerin malzemesini reçeteye göre stoktan düşer. Kapanan (ödenen) adisyon için olması gereken
/// tüketim ile o adisyona daha önce yazılmış tüketim karşılaştırılır, fark yazılır. Böylece satış düzeltmesi,
/// iptal ve tekrar kaydetme her durumda tutarlı kalır.
/// </summary>
public static class StockConsumption
{
    public static async Task SyncAsync(AppDbContext db, IReadOnlyCollection<Order> orders, DateTime now, CancellationToken ct)
    {
        var ids = orders.Where(o => o.Id != 0).Select(o => o.Id).ToList();
        if (ids.Count == 0)
            return;
        var productIds = orders.SelectMany(o => o.Items).Where(i => i.ProductId != null).Select(i => i.ProductId!.Value).Distinct().ToList();
        var recipes = await db.RecipeLines.AsNoTracking().Where(r => productIds.Contains(r.ProductId)).ToListAsync(ct);
        var written = await db.StockMovements.AsNoTracking()
            .Where(m => m.Kind == StockMovementKind.Sale && m.OrderId != null && ids.Contains(m.OrderId.Value))
            .GroupBy(m => new { m.OrderId, m.StockItemId })
            .Select(g => new { g.Key.OrderId, g.Key.StockItemId, Quantity = g.Sum(m => m.Quantity) })
            .ToListAsync(ct);
        if (recipes.Count == 0 && written.Count == 0)
            return;

        var byProduct = recipes.ToLookup(r => r.ProductId);
        var stockIds = recipes.Select(r => r.StockItemId).Concat(written.Select(w => w.StockItemId)).Distinct().ToList();
        var stock = await db.StockItems.Where(s => stockIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct);

        foreach (var order in orders.Where(o => o.Id != 0))
        {
            // Satışta tüketim negatif yazılır.
            var desired = new Dictionary<int, decimal>();
            if (order.Status == OrderStatus.Paid)
                foreach (var item in order.Items.Where(i => !i.IsCancelled && i.ProductId != null))
                    foreach (var line in byProduct[item.ProductId!.Value])
                        desired[line.StockItemId] = desired.GetValueOrDefault(line.StockItemId) - line.Quantity * item.Quantity;

            var current = written.Where(w => w.OrderId == order.Id).ToDictionary(w => w.StockItemId, w => w.Quantity);
            foreach (var stockId in desired.Keys.Union(current.Keys))
            {
                var diff = desired.GetValueOrDefault(stockId) - current.GetValueOrDefault(stockId);
                if (diff == 0 || !stock.TryGetValue(stockId, out var item))
                    continue;
                item.Quantity += diff;
                db.StockMovements.Add(new StockMovement
                {
                    StockItemId = stockId, At = now, Kind = StockMovementKind.Sale, Quantity = diff, OrderId = order.Id,
                });
            }
        }
    }
}
