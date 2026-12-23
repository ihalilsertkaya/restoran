using Restoran.Api.Domain;

namespace Restoran.Api.Features.Orders;

public record OrderItemResponse(
    int Id,
    int? ProductId,
    string ProductName,
    decimal UnitPrice,
    int Quantity,
    decimal LineTotal,
    string? Note,
    bool IsCancelled,
    bool IsComplimentary,
    /// <summary>Mutfağa bildirilmemiş fark: artı yeni, eksi iptal.</summary>
    int KitchenDelta,
    /// <summary>"Ürüne göre öde" ile ayrı ödenmiş adet.</summary>
    int SettledQuantity,
    /// <summary>Seçilen seçenekler ("Yarım, Ekstra peynir"); yoksa null.</summary>
    string? Options);

public record PaymentResponse(int Id, decimal Amount, PaymentMethod Method, DateTime PaidAt, string? TakenBy);

public record OrderResponse(
    int Id,
    OrderChannel Channel,
    int? TableId,
    string? TableName,
    OrderStatus Status,
    string? Note,
    DateTime OpenedAt,
    DateTime? ClosedAt,
    decimal Subtotal,
    DiscountKind? DiscountKind,
    decimal DiscountValue,
    decimal DiscountAmount,
    decimal ComplimentaryAmount,
    decimal Total,
    decimal PaidAmount,
    decimal Remaining,
    /// <summary>Mutfağa gönderilmemiş yeni ürün adedi.</summary>
    int UnsentCount,
    /// <summary>Mutfağa gidecek bir değişiklik (yeni ya da iptal) var mı.</summary>
    bool HasKitchenChanges,
    IReadOnlyList<OrderItemResponse> Items,
    IReadOnlyList<PaymentResponse> Payments,
    int? CustomerId = null,
    string? CustomerName = null,
    string? CustomerPhone = null,
    string? DeliveryAddress = null,
    int? CourierId = null,
    string? CourierName = null,
    DateTime? DispatchedAt = null)
{
    public static OrderResponse From(Order o) => new(
        o.Id, o.Channel, o.TableId, o.Table?.Name, o.Status, o.Note, o.OpenedAt, o.ClosedAt,
        o.Subtotal, o.DiscountKind, o.DiscountValue, o.DiscountAmount, o.ComplimentaryAmount,
        o.Total, o.PaidAmount, o.Remaining, o.UnsentCount, o.KitchenChanges.Count > 0,
        o.Items
            .Select(i => new OrderItemResponse(
                i.Id, i.ProductId, i.ProductName, i.UnitPrice, i.Quantity, i.LineTotal, i.Note,
                i.IsCancelled, i.IsComplimentary, i.KitchenDelta, i.SettledQuantity, i.Options))
            .ToList(),
        o.Payments.Select(p => new PaymentResponse(p.Id, p.Amount, p.Method, p.PaidAt, p.TakenBy)).ToList(),
        o.CustomerId, o.CustomerName, o.CustomerPhone, o.DeliveryAddress, o.CourierId, o.CourierName, o.DispatchedAt);
}
