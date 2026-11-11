namespace Restoran.Api.Domain;

/// <summary>Müşteri: bize borçlu olan (veresiye). Tedarikçi: bizim borçlu olduğumuz (et, sebze getiren).</summary>
public enum AccountKind { Customer, Supplier }

/// <summary>
/// Charge: borç doğuran kayıt — müşteride veresiye satış, tedarikçide mal alımı.
/// Payment: borcu azaltan kayıt — müşteriden tahsilat, tedarikçiye yaptığımız ödeme.
/// </summary>
public enum EntryKind { Charge, Payment }

/// <summary>Cari hesap. Bakiye = borçlandırmalar - ödemeler (pozitifse borç açık).</summary>
public class Account
{
    public int Id { get; set; }
    public AccountKind Kind { get; set; }
    public required string Name { get; set; }
    public string? Phone { get; set; }
    public string? Note { get; set; }
    public bool IsActive { get; set; } = true;
    public List<AccountEntry> Entries { get; set; } = [];

    public decimal TotalCharges => Entries.Where(e => e.Kind == EntryKind.Charge).Sum(e => e.Amount);
    public decimal TotalPayments => Entries.Where(e => e.Kind == EntryKind.Payment).Sum(e => e.Amount);
    public decimal Balance => TotalCharges - TotalPayments;
}

public class AccountEntry
{
    public int Id { get; set; }
    public int AccountId { get; set; }
    public EntryKind Kind { get; set; }
    public decimal Amount { get; set; }

    /// <summary>Sadece ödemelerde: nakit / kart / IBAN.</summary>
    public PaymentMethod? Method { get; set; }

    public string? Description { get; set; }

    /// <summary>Adisyon borca yazıldıysa ilgili sipariş; bu kayıtlar elle silinemez.</summary>
    public int? OrderId { get; set; }

    public DateTime Date { get; set; }
    public string? CreatedBy { get; set; }
}
