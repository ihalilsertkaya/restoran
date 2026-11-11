using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Restoran.Api.Tests;

/// <summary>Test için ağ yazıcısı taklidi: gelen her bağlantının baytlarını PC857 metin olarak saklar.</summary>
public sealed class FakePrinter : IDisposable
{
    private static readonly Encoding Turkish;
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly ConcurrentQueue<string> _tickets = new();
    private readonly CancellationTokenSource _stop = new();

    static FakePrinter()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Turkish = Encoding.GetEncoding(857);
    }

    public FakePrinter()
    {
        _listener.Start();
        _ = AcceptLoopAsync();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>Bir sonraki fişi bekler (en fazla 3 sn).</summary>
    public async Task<string> NextTicketAsync()
    {
        for (var i = 0; i < 60; i++)
        {
            if (_tickets.TryDequeue(out var ticket))
                return ticket;
            await Task.Delay(50);
        }
        throw new TimeoutException("Yazıcıya fiş gelmedi.");
    }

    public bool HasPendingTickets => !_tickets.IsEmpty;

    private async Task AcceptLoopAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                using var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                using var buffer = new MemoryStream();
                await client.GetStream().CopyToAsync(buffer, _stop.Token);
                _tickets.Enqueue(Turkish.GetString(buffer.ToArray()));
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
    }
}
