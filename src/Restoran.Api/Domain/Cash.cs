namespace Restoran.Api.Domain;

/// <summary>
/// Kasa günü: sabah başlangıç parasıyla açılır, akşam kasadaki para sayılarak kapanır.
/// Kapanışta sistemin hesapladığı "olması gereken" nakit ile sayılan arasındaki fark saklanır.
/// </summary>
public class CashSession
{
    public int Id { get; set; }
    public DateTime OpenedAt { get; set; }
    public string? OpenedBy { get; set; }
    public decimal OpeningCash { get; set; }
    public string? OpeningNote { get; set; }

    public DateTime? ClosedAt { get; set; }
    public string? ClosedBy { get; set; }
    public decimal? CountedCash { get; set; }

    /// <summary>Kapanış anında hesaplanan olması gereken nakit (sonradan değişen kayıtlar farkı bozmasın diye saklanır).</summary>
    public decimal? ExpectedCash { get; set; }
    public string? ClosingNote { get; set; }

    public List<CashMovement> Movements { get; set; } = [];

    public bool IsOpen => ClosedAt is null;
    public decimal? Difference => CountedCash - ExpectedCash;
}

/// <summary>Satış dışı para girişi / çıkışı: bozuk para koyma, patronun para alması, bankaya yatırma vb.</summary>
public enum CashMovementKind { In, Out }

public class CashMovement
{
    public int Id { get; set; }
    public int CashSessionId { get; set; }
    public CashMovementKind Kind { get; set; }
    public decimal Amount { get; set; }
    public required string Reason { get; set; }
    public DateTime At { get; set; }
    public string? User { get; set; }
}

public enum ExpenseCategory
{
    Rent, Electricity, Water, NaturalGas, BottledGas, Salary, Internet, Tax, Maintenance, Cleaning, Packaging, Other,
}

/// <summary>İşletme gideri (kira, fatura, maaş...). Tedarikçiden mal alımı cari hesaptan izlenir, burada değil.</summary>
public class Expense
{
    public int Id { get; set; }
    public DateOnly Date { get; set; }
    public ExpenseCategory Category { get; set; }
    public decimal Amount { get; set; }

    /// <summary>Nakit / kart / IBAN. Nakit giderler açık kasadan düşer.</summary>
    public PaymentMethod Method { get; set; }
    public string? Description { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
}
