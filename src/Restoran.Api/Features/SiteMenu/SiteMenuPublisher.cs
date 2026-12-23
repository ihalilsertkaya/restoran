using System.Net.Http.Json;
using Restoran.Api.Data;

namespace Restoran.Api.Features.SiteMenu;

/// <summary>Menüyü sitedeki guncelle.php'ye gönderir ve sonucu ayarlara yazar.</summary>
public class SiteMenuPublisher(IServiceScopeFactory scopes, IHttpClientFactory http, TimeProvider clock, ILogger<SiteMenuPublisher> log)
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Ayarlı değilse null döner; değilse hata metni (başarılıysa boş string).</summary>
    public async Task<string?> PublishAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var settings = await SiteMenuData.LoadAsync(db, ct);
            var url = settings.GetValueOrDefault(SiteMenuData.UrlKey);
            var secret = settings.GetValueOrDefault(SiteMenuData.SecretKey);
            if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(secret))
                return null;

            var now = clock.GetUtcNow().UtcDateTime;
            string error;
            try
            {
                var payload = await SiteMenuData.BuildAsync(db, now, ct);
                using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(payload, options: SiteMenuData.Json) };
                request.Headers.Add("X-Menu-Key", secret);
                using var response = await http.CreateClient("site-menu").SendAsync(request, ct);
                var body = await response.Content.ReadAsStringAsync(ct);
                error = response.IsSuccessStatusCode && body.Contains("\"ok\":true")
                    ? ""
                    : $"Site yanıtı {(int)response.StatusCode}: {Trim(body)}";
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                error = $"Siteye ulaşılamadı: {e.Message}";
            }

            if (error == "")
                await SiteMenuData.SetAsync(db, SiteMenuData.LastSyncKey, now.ToString("O"), ct);
            else
                log.LogWarning("Site menüsü gönderilemedi: {Error}", error);
            await SiteMenuData.SetAsync(db, SiteMenuData.LastErrorKey, error == "" ? null : error, ct);
            await db.SaveChangesAsync(ct);
            return error;
        }
        finally
        {
            _gate.Release();
        }
    }

    private static string Trim(string text)
    {
        text = text.Trim();
        return text.Length > 200 ? text[..200] + "…" : text;
    }
}

/// <summary>Menü değişince birkaç saniye bekleyip (art arda değişiklikler tek seferde gitsin) siteye gönderir; ayrıca yarım saatte bir ve hata sonrası dakikada bir dener.</summary>
public class SiteMenuWorker(SiteMenuPublisher publisher, ILogger<SiteMenuWorker> log) : BackgroundService
{
    private readonly SemaphoreSlim _signal = new(0);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        void OnChanged()
        {
            if (_signal.CurrentCount == 0)
                _signal.Release();
        }
        MenuChangeSignal.Changed += OnChanged;
        try
        {
            var wait = TimeSpan.FromSeconds(20); // açılıştan kısa süre sonra bir kez gönder
            while (!stoppingToken.IsCancellationRequested)
            {
                if (await _signal.WaitAsync(wait, stoppingToken))
                    await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
                try
                {
                    var error = await publisher.PublishAsync(stoppingToken);
                    wait = string.IsNullOrEmpty(error) ? TimeSpan.FromMinutes(30) : TimeSpan.FromMinutes(1);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    log.LogError(e, "Site menüsü gönderiminde beklenmeyen hata");
                    wait = TimeSpan.FromMinutes(1);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            MenuChangeSignal.Changed -= OnChanged;
        }
    }
}
