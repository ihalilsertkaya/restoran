namespace Restoran.Api.Domain;

/// <summary>Mutfak ekranına düşen fiş: bir "mutfağa gönder" anındaki yeni / iptal edilen ürünler.</summary>
public class KitchenTicket
{
    public int Id { get; set; }
    public int OrderId { get; set; }

    /// <summary>"Masa 3", "Paket #12 · Ayşe", "Trendyol #40".</summary>
    public required string Title { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? Waiter { get; set; }
    public string? Note { get; set; }
    public List<KitchenTicketLine> Lines { get; set; } = [];

    /// <summary>Aşçı "Hazır" deyince dolar; ekrandan düşer.</summary>
    public DateTime? ReadyAt { get; set; }
}

public class KitchenTicketLine
{
    public int Id { get; set; }
    public int KitchenTicketId { get; set; }

    /// <summary>Pozitif: yeni ürün; negatif: iptal.</summary>
    public int Quantity { get; set; }
    public required string ProductName { get; set; }
    public string? Options { get; set; }
    public string? Note { get; set; }
}
