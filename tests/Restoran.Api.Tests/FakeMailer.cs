using System.Collections.Concurrent;
using Restoran.Api.Domain;
using Restoran.Api.Features.Reporting;

namespace Restoran.Api.Tests;

/// <summary>Test için e-posta taklidi: gönderilenleri saklar, istenirse hata verir.</summary>
public sealed class FakeMailer : IMailSender
{
    public record Sent(IReadOnlyList<string> To, string Subject, string Html);

    private readonly ConcurrentQueue<Sent> _sent = new();

    public IReadOnlyList<Sent> Messages => [.. _sent];

    public bool Fail { get; set; }

    public Task SendAsync(MailSettings settings, IReadOnlyList<string> to, string subject, string htmlBody, CancellationToken ct)
    {
        if (Fail)
            throw new DomainException("sunucu yok");
        _sent.Enqueue(new Sent(to, subject, htmlBody));
        return Task.CompletedTask;
    }

    public void Clear() => _sent.Clear();
}
