namespace Restoran.Api.Common;

/// <summary>Veritabanında UTC saklanan zamanların Türkiye saatine çevrilmesi (fiş, rapor).</summary>
public static class LocalTime
{
    // Windows'ta .NET IANA adını ICU ile Windows adına çevirir (Windows 10 1903+). ICU olmayan eski Windows'ta
    // aynı dilimin Windows adı denenir.
    public static readonly TimeZoneInfo Zone =
        TimeZoneInfo.TryFindSystemTimeZoneById("Europe/Istanbul", out var zone) ? zone
        : TimeZoneInfo.FindSystemTimeZoneById("Turkey Standard Time");

    public static DateTime FromUtc(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);

    public static DateTime Now(TimeProvider clock) => FromUtc(clock.GetUtcNow().UtcDateTime);
}
