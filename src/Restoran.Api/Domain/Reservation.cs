namespace Restoran.Api.Domain;

public enum ReservationStatus
{
    Booked,
    Seated,
    Cancelled,
    NoShow,
}

/// <summary>Masa rezervasyonu. At UTC tutulur, ekranda yerel saatle gösterilir.</summary>
public class Reservation
{
    public int Id { get; set; }
    public DateTime At { get; set; }
    public int PartySize { get; set; }
    public required string Name { get; set; }
    public string? Phone { get; set; }
    public int? TableId { get; set; }
    public DiningTable? Table { get; set; }
    public string? Note { get; set; }
    public ReservationStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
}
