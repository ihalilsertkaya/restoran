using System.Net.Sockets;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Printing;

/// <summary>Yazıcının anlık durumu (ESC/POS "DLE EOT" sorguları).</summary>
public sealed record PrinterStatusInfo(
    bool Online,
    bool CoverOpen,
    bool PaperEnd,
    bool PaperNearEnd,
    bool CutterError,
    bool OtherError)
{
    /// <summary>Kullanıcıya gösterilecek kısa özet.</summary>
    public string Summary =>
        PaperEnd ? "Kağıt bitti"
        : CoverOpen ? "Kapak açık"
        : CutterError ? "Kesici hatası"
        : OtherError ? "Yazıcı hata veriyor"
        : !Online ? "Çevrimdışı"
        : PaperNearEnd ? "Hazır (kağıt azaldı)"
        : "Hazır";
}

/// <summary>
/// ESC/POS gerçek zamanlı durum sorguları ve çekmece/kesme komutları.
/// Bu komutlar standart ESC/POS'tur; Xprinter, Epson ve benzeri fiş yazıcılarında çalışır.
/// </summary>
public static class PrinterStatus
{
    /// <summary>Çekmece aç: ESC p 0, 25 ms açık, 250 ms kapalı.</summary>
    public static readonly byte[] OpenDrawer = [0x1B, 0x70, 0x00, 0x19, 0xFA];

    /// <summary>Biraz kağıt ilerlet ve tam kes.</summary>
    public static readonly byte[] Cut = [0x1B, 0x64, 0x03, 0x1D, 0x56, 0x00];

    /// <summary>
    /// DLE EOT cevabının biçim kontrolü: 1. ve 4. bitler 1, 0. 4. ve 7. bitler 0 olur.
    /// Böylece 9100 portu açık ama yazıcı olmayan cihazlar ayırt edilir.
    /// </summary>
    public static bool IsValidStatusByte(byte b) => (b & 0x93) == 0x12;

    /// <summary>DLE EOT 1..4 cevaplarından durumu çıkarır.</summary>
    public static PrinterStatusInfo Parse(byte printer, byte offline, byte error, byte paper) => new(
        Online: (printer & 0x08) == 0,
        CoverOpen: (offline & 0x04) != 0,
        PaperEnd: (offline & 0x20) != 0 || (paper & 0x60) != 0,
        PaperNearEnd: (paper & 0x0C) != 0,
        CutterError: (error & 0x08) != 0,
        OtherError: (error & 0x60) != 0);

    /// <summary>Yazıcıya bağlanıp dört durum sorgusunu sırayla yapar.</summary>
    public static async Task<PrinterStatusInfo> QueryAsync((string Host, int Port)? printer, string printerName, CancellationToken ct)
    {
        if (printer is not var (host, port))
            throw new DomainException($"{printerName} ayarlanmamış. Önce IP adresini girin.");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(host, port, timeout.Token);
            await using var stream = client.GetStream();

            var answers = new byte[4];
            for (var n = 1; n <= 4; n++)
            {
                await stream.WriteAsync(new byte[] { 0x10, 0x04, (byte)n }, timeout.Token);
                var b = await ReadByteAsync(stream, TimeSpan.FromSeconds(1.5), timeout.Token);
                if (b is not { } value || !IsValidStatusByte(value))
                    throw new DomainException($"{printerName} ({host}:{port}) durum bilgisi vermedi. Bu port bir fiş yazıcısına ait olmayabilir.");
                answers[n - 1] = value;
            }
            return Parse(answers[0], answers[1], answers[2], answers[3]);
        }
        catch (Exception e) when (e is SocketException or IOException || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            throw new DomainException($"{printerName} ({host}:{port}) bağlanılamadı. Yazıcının açık ve aynı ağda olduğunu kontrol edin.");
        }
    }

    /// <summary>Açık bir bağlantıda tek bir durum sorgusu yapar; yazıcı tanımak için kullanılır.</summary>
    public static async Task<bool> LooksLikePrinterAsync(NetworkStream stream, CancellationToken ct)
    {
        await stream.WriteAsync(new byte[] { 0x10, 0x04, 0x01 }, ct);
        return await ReadByteAsync(stream, TimeSpan.FromMilliseconds(800), ct) is { } b && IsValidStatusByte(b);
    }

    private static async Task<byte?> ReadByteAsync(NetworkStream stream, TimeSpan wait, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(wait);
        var buffer = new byte[1];
        try
        {
            return await stream.ReadAsync(buffer, cts.Token) == 1 ? buffer[0] : null;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
        }
    }
}
