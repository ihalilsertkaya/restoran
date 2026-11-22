namespace Restoran.Api.Domain;

/// <summary>
/// Trendyol Yemek gibi dış bir platformdan gelen siparişin platforma özgü bilgileri.
/// Adisyonun kendisi (kalemler, ödeme) Order'dadır; burada paket numarası, platform durumu, müşteri ve teslimat bilgisi tutulur.
/// </summary>
public class ExternalOrder
{
    public const string Trendyol = "Trendyol";

    public int Id { get; set; }
    public int OrderId { get; set; }
    public required string Source { get; set; }

    /// <summary>Platformun 64 karakterlik paket kimliği; aynı paket iki kez adisyon açmasın diye benzersizdir.</summary>
    public required string PackageId { get; set; }
    public string? OrderNumber { get; set; }
    public string? OrderCode { get; set; }

    /// <summary>Platformdaki paket durumu: Created, Picking, Invoiced, Shipped, Delivered, Cancelled, UnSupplied.</summary>
    public string Status { get; set; } = "Created";

    /// <summary>Platformun bildirdiği toplam (teslimat ücreti, kupon vb. içerebilir); adisyon toplamından farklı olabilir.</summary>
    public decimal ExternalTotal { get; set; }
    public string? CustomerName { get; set; }
    public string? CustomerPhone { get; set; }
    public string? Address { get; set; }
    public string? CustomerNote { get; set; }

    /// <summary>PAY_WITH_CARD (online), PAY_WITH_ON_DELIVERY (kapıda) vb.</summary>
    public string? PaymentType { get; set; }

    /// <summary>Kapıda ödemede yöntem: CASH, CARD, SODEXO_CARD…</summary>
    public string? PaymentDetail { get; set; }
    public bool IsPrepaid { get; set; }
    public bool IsStorePickup { get; set; }

    /// <summary>Kendi kuryemizle teslimat (Model 1, deliveryType STORE).</summary>
    public bool IsOwnCourier { get; set; }
    public int? PreparationMinutes { get; set; }
    public DateTime ReceivedAt { get; set; }
    public DateTime? AcceptedAt { get; set; }

    /// <summary>Platformda sonradan bazı kalemler iptal edilmiş; elle kontrol gerekir.</summary>
    public bool PartialCancel { get; set; }

    /// <summary>Reddetme/iptal için gereken paket kalem kimlikleri (JSON dizi).</summary>
    public string? ItemIdsJson { get; set; }
    public string? RawJson { get; set; }
}

/// <summary>Bizim ürünümüz ile Trendyol menüsündeki ürünün eşleşmesi (satışa aç/kapa ve fiyat senkronu için).</summary>
public class TrendyolProductMap
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public long TrendyolProductId { get; set; }
    public string? TrendyolName { get; set; }
}
