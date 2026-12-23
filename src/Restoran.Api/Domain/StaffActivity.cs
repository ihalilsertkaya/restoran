namespace Restoran.Api.Domain;

public enum StaffActivityKind { OrderOpened, ItemAdded, ItemRemoved, ItemCancelled, Complimentary, OrderCancelled }

/// <summary>Personel raporu için adisyon hareketi: kim, ne zaman, hangi üründen kaç adet ekledi / çıkardı / iptal etti.</summary>
public class StaffActivity
{
    public int Id { get; set; }
    public DateTime At { get; set; }
    public string? User { get; set; }
    public StaffActivityKind Kind { get; set; }
    public int OrderId { get; set; }
    public string? ProductName { get; set; }
    public int Quantity { get; set; }
    public decimal Amount { get; set; }
}
