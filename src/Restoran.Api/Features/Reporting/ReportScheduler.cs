using Restoran.Api.Common;
using Restoran.Api.Data;

namespace Restoran.Api.Features.Reporting;

/// <summary>
/// Arka planda dakikada bir "gönderilecek rapor var mı?" diye bakar. Mail gitmezse (internet yok vb.)
/// 10 dakika sonra tekrar dener; restoran sistemi bu yüzden yavaşlamaz.
/// </summary>
public class ReportScheduler(
    IServiceScopeFactory scopes, IMailSender mailer, TimeProvider clock, ILogger<ReportScheduler> logger) : BackgroundService
{
    private static readonly TimeSpan Tick = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var nextAttempt = DateTimeOffset.MinValue;
        using var timer = new PeriodicTimer(Tick);
        try
        {
            do
            {
                if (clock.GetUtcNow() < nextAttempt)
                    continue;

                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                    var sent = await ReportService.SendDueAsync(db, mailer, LocalTime.Now(clock), stoppingToken);
                    if (sent > 0)
                        logger.LogInformation("{Count} rapor e-postayla gönderildi.", sent);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    nextAttempt = clock.GetUtcNow() + RetryAfter;
                    logger.LogWarning("Rapor e-postası gönderilemedi, {Minutes} dk sonra yeniden denenecek: {Message}", RetryAfter.TotalMinutes, e.Message);
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
        }
    }
}
