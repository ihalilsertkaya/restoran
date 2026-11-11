namespace Restoran.Api.Domain;

public class DiningTable
{
    public int Id { get; set; }
    public required string Name { get; set; }

    /// <summary>Salon, Bahçe, Teras gibi bölge adı.</summary>
    public string? Area { get; set; }

    public int SortOrder { get; set; }
}
