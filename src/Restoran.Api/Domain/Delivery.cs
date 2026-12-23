namespace Restoran.Api.Domain;

/// <summary>Telefonla paket sipariş veren müşteri. Telefon numarası (yalnızca rakamlar) tekildir.</summary>
public class Customer
{
    public int Id { get; set; }
    public required string Phone { get; set; }
    public required string Name { get; set; }
    public string? Address { get; set; }

    /// <summary>Adres tarifi: "Eczanenin üstü, 3. kat" gibi.</summary>
    public string? Directions { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }

    /// <summary>Türkiye numaraları için başındaki 0 / 90 atılır: "0532 111 22 33" → "5321112233".</summary>
    public static string NormalizePhone(string phone)
    {
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        if (digits.Length == 12 && digits.StartsWith("90"))
            digits = digits[2..];
        if (digits.Length == 11 && digits.StartsWith('0'))
            digits = digits[1..];
        return digits;
    }

    public string FullAddress => string.Join(" — ", new[] { Address, Directions }.Where(s => !string.IsNullOrWhiteSpace(s)));
}

/// <summary>Paket servis kuryesi (uygulamaya giriş yapmaz, sadece adı tutulur).</summary>
public class Courier
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public string? Phone { get; set; }
    public bool IsActive { get; set; } = true;
}
