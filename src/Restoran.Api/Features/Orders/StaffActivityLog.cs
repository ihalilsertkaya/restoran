using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Orders;

/// <summary>Adisyon değişikliğinin öncesi/sonrası karşılaştırılarak personel hareketleri yazılır.</summary>
public static class StaffActivityLog
{
    public record ItemState(string Name, decimal UnitPrice, int Quantity, bool IsCancelled, bool IsComplimentary);

    public record OrderState(OrderStatus Status, decimal Total, Dictionary<OrderItem, ItemState> Items);

    public static OrderState Snapshot(Order order) =>
        new(order.Status, order.Total, order.Items.ToDictionary(i => i, i => new ItemState(i.ProductName, i.UnitPrice, i.Quantity, i.IsCancelled, i.IsComplimentary)));

    public static void Record(AppDbContext db, Order order, OrderState before, string? user, DateTime now)
    {
        void Add(StaffActivityKind kind, string? name, int quantity, decimal amount) =>
            db.StaffActivities.Add(new StaffActivity
            {
                At = now, User = user, Kind = kind, OrderId = order.Id, ProductName = name, Quantity = quantity, Amount = amount,
            });

        if (before.Status == OrderStatus.Open && order.Status == OrderStatus.Cancelled)
        {
            Add(StaffActivityKind.OrderCancelled, null, 0, before.Total);
            return;
        }

        foreach (var item in order.Items)
        {
            if (!before.Items.TryGetValue(item, out var old))
            {
                if (!item.IsCancelled)
                    Add(StaffActivityKind.ItemAdded, item.ProductName, item.Quantity, item.UnitPrice * item.Quantity);
                continue;
            }
            if (old.IsCancelled)
                continue;
            if (item.IsCancelled)
            {
                Add(StaffActivityKind.ItemCancelled, old.Name, old.Quantity, old.UnitPrice * old.Quantity);
                continue;
            }
            var diff = item.Quantity - old.Quantity;
            if (diff > 0)
                Add(StaffActivityKind.ItemAdded, item.ProductName, diff, item.UnitPrice * diff);
            else if (diff < 0)
                Add(StaffActivityKind.ItemRemoved, item.ProductName, -diff, item.UnitPrice * -diff);
            if (!old.IsComplimentary && item.IsComplimentary)
                Add(StaffActivityKind.Complimentary, item.ProductName, item.Quantity, item.UnitPrice * item.Quantity);
        }

        // Listeden tamamen çıkan kalemler (ör. son adedi silinen ürün).
        foreach (var (item, old) in before.Items)
            if (!old.IsCancelled && !order.Items.Contains(item))
                Add(StaffActivityKind.ItemRemoved, old.Name, old.Quantity, old.UnitPrice * old.Quantity);
    }
}
