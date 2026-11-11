using System.Net.Sockets;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Printing;

/// <summary>Ağ yazıcısına (TCP, genelde port 9100) ham ESC/POS baytlarını gönderir.</summary>
public static class PrinterClient
{
    // Aynı anda tek fiş gönderilir: iki tablet aynı anda "mutfağa gönder" derse
    // ikincisi ilkinin işaretlemesini görür, aynı ürünler iki kez basılmaz.
    private static readonly SemaphoreSlim Gate = new(1, 1);

    /// <summary>Yazdırma işlemini sıraya alır (fiş basma + siparişi kaydetme birlikte).</summary>
    public static async Task<T> ExclusiveAsync<T>(Func<Task<T>> work, CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try
        {
            return await work();
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>Bağlanamazsa kullanıcıya gösterilecek anlaşılır bir hata fırlatır.</summary>
    public static async Task SendAsync((string Host, int Port)? printer, string printerName, byte[] data, CancellationToken ct)
    {
        if (printer is not var (host, port))
            throw new DomainException($"{printerName} ayarlanmamış. Ayarlar → Yazıcı bölümünden IP adresini girin.");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(host, port, timeout.Token);
            await using var stream = client.GetStream();
            await stream.WriteAsync(data, timeout.Token);
            await stream.FlushAsync(timeout.Token);
        }
        catch (Exception e) when (e is SocketException or IOException || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            throw new DomainException(
                $"{printerName} ({host}:{port}) bağlanılamadı. Yazıcının açık, kağıdının takılı ve aynı ağda olduğunu kontrol edin.");
        }
    }
}
