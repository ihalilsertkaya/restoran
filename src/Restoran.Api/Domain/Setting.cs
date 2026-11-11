namespace Restoran.Api.Domain;

/// <summary>Basit anahtar-değer ayarları (yazıcı IP'si gibi).</summary>
public class Setting
{
    public required string Key { get; set; }
    public string? Value { get; set; }
}
