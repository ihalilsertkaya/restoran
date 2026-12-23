namespace Restoran.Api.Domain;

public enum AuditAction
{
    PaymentRemoved,
    PaymentMethodChanged,
    Reopened,
    CancelledWithRefund,
}

/// <summary>
/// Kapanmış satışlarda yapılan düzeltmelerin kaydı: kim, ne zaman, ne yaptı, neden.
/// Kayıtlar silinmez; kasadan eksik para ve sonradan değiştirilen satışlar buradan izlenir.
/// </summary>
public class OrderAudit
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public AuditAction Action { get; set; }

    /// <summary>İnsan okunur özet ("Nakit 120,00 ₺ ödeme silindi").</summary>
    public required string Detail { get; set; }

    public required string Reason { get; set; }
    public DateTime At { get; set; }
    public string? User { get; set; }
}
