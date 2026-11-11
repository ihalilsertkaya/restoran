namespace Restoran.Api.Domain;

/// <summary>Garson: sipariş + ödeme. Kasa: + indirim, ikram, borca yazma, finans, gün sonu. Yönetici: her şey.</summary>
public enum UserRole { Waiter, Cashier, Admin }

public class User
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public UserRole Role { get; set; }
    public required string PinHash { get; set; }

    /// <summary>Pasif kullanıcı giriş yapamaz; geçmiş kayıtlar bozulmasın diye silinmez.</summary>
    public bool IsActive { get; set; } = true;
}
