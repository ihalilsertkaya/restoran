using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Reporting;

/// <summary>E-posta gönderimi. Testlerde sahte bir uygulamayla değiştirilir.</summary>
public interface IMailSender
{
    Task SendAsync(MailSettings settings, IReadOnlyList<string> to, string subject, string htmlBody, CancellationToken ct);
}

/// <summary>
/// MailKit ile SMTP gönderimi. Güvenlik otomatik seçilir: 465 → SSL, 587 → STARTTLS.
/// Hata olursa kullanıcıya gösterilecek anlaşılır bir DomainException fırlatır.
/// </summary>
public class SmtpMailSender : IMailSender
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    public async Task SendAsync(MailSettings settings, IReadOnlyList<string> to, string subject, string htmlBody, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(settings.Host))
            throw new DomainException("E-posta sunucusu ayarlanmamış. Ayarlar → E-posta bölümünü doldurun.");
        if (to.Count == 0)
            throw new DomainException("Alıcı e-posta adresi girilmemiş.");

        var fromAddress = settings.FromAddress ?? settings.User;
        if (string.IsNullOrWhiteSpace(fromAddress) || !MailSettings.IsValidAddress(fromAddress))
            throw new DomainException("Gönderen adresi ayarlanmamış. Kullanıcı adı bir e-posta adresi değilse 'Gönderen adresi' alanını doldurun.");

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(settings.FromName ?? "Restoran", fromAddress));
        foreach (var address in to)
            message.To.Add(MailboxAddress.Parse(address));
        message.Subject = subject;
        message.Body = new BodyBuilder { HtmlBody = htmlBody }.ToMessageBody();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Timeout);
        try
        {
            using var client = new SmtpClient { Timeout = (int)Timeout.TotalMilliseconds };
            await client.ConnectAsync(settings.Host, settings.Port, SecureSocketOptions.Auto, timeout.Token);
            if (!string.IsNullOrEmpty(settings.User))
                await client.AuthenticateAsync(settings.User, settings.Password ?? "", timeout.Token);
            await client.SendAsync(new SendRequest(message), timeout.Token);
            await client.DisconnectAsync(true, timeout.Token);
        }
        catch (AuthenticationException)
        {
            throw new DomainException("E-posta kullanıcı adı veya şifresi kabul edilmedi. Gmail kullanıyorsanız normal şifre değil 'uygulama şifresi' gerekir.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new DomainException($"E-posta sunucusu ({settings.Host}:{settings.Port}) zamanında yanıt vermedi.");
        }
        catch (Exception e) when (e is not OperationCanceledException and not DomainException)
        {
            throw new DomainException($"E-posta gönderilemedi ({settings.Host}:{settings.Port}): {e.Message}");
        }
    }
}
