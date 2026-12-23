namespace Restoran.Api.Domain;

/// <summary>Depodaki malzeme (et, ekmek, kola...). Quantity hareketlerle güncellenen mevcut miktardır.</summary>
public class StockItem
{
    public int Id { get; set; }
    public required string Name { get; set; }

    /// <summary>Ölçü birimi: "adet", "kg", "gr", "lt", "ml", "paket".</summary>
    public required string Unit { get; set; }
    public decimal Quantity { get; set; }

    /// <summary>Bu miktarın altına inince "azalan stok" uyarısı verilir.</summary>
    public decimal MinQuantity { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Bir ürünün bir adedinde kullanılan malzeme miktarı (reçete satırı).</summary>
public class RecipeLine
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public int StockItemId { get; set; }
    public StockItem? StockItem { get; set; }
    public decimal Quantity { get; set; }
}

public enum StockMovementKind
{
    /// <summary>Mal alımı (giriş).</summary>
    Purchase,

    /// <summary>Satıştan otomatik düşüm (reçeteye göre).</summary>
    Sale,

    /// <summary>Fire / bozulan / dökülen.</summary>
    Waste,

    /// <summary>Sayım farkı.</summary>
    Count,
}

/// <summary>Stok hareketi. Quantity işaretlidir: giriş +, çıkış −.</summary>
public class StockMovement
{
    public int Id { get; set; }
    public int StockItemId { get; set; }
    public DateTime At { get; set; }
    public StockMovementKind Kind { get; set; }
    public decimal Quantity { get; set; }
    public int? OrderId { get; set; }
    public string? Note { get; set; }
    public string? User { get; set; }
}
