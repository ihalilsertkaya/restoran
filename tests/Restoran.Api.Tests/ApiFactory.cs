using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Restoran.Api.Domain;
using Restoran.Api.Features.Auth;
using Restoran.Api.Features.Reporting;
using Restoran.Api.Features.Trendyol;

namespace Restoran.Api.Tests;

/// <summary>Her test sınıfı için geçici bir SQLite dosyasıyla gerçek API'yi ayağa kaldırır.</summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    private const string AdminPin = "9999";
    private readonly string _dataDir = Path.Combine(Path.GetTempPath(), $"restoran-test-{Guid.NewGuid():N}");
    private readonly SemaphoreSlim _setupLock = new(1, 1);
    private Dictionary<UserRole, int>? _userIds;

    /// <summary>Gerçek SMTP yerine kullanılan sahte gönderici.</summary>
    public FakeMailer Mailer { get; } = new();

    /// <summary>Gerçek Trendyol yerine kullanılan sahte API.</summary>
    public FakeTrendyolApi Trendyol { get; } = new();

    /// <summary>Sistem durumu testleri için yedek klasörü (boş başlar).</summary>
    public string BackupDir => Path.Combine(_dataDir, "yedek");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        Directory.CreateDirectory(_dataDir);
        Directory.CreateDirectory(BackupDir);
        builder.UseSetting("Backup:Dir", BackupDir);
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", $"Data Source={Path.Combine(_dataDir, "test.db")};Pooling=False");
        builder.UseSetting("Storage:Images", Path.Combine(_dataDir, "images"));
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IMailSender>(Mailer);
            services.AddSingleton<ITrendyolApiFactory>(new FakeTrendyolFactory(Trendyol));
        });
    }

    /// <summary>Verilen rolde giriş yapmış bir istemci (her istemcinin kendi çerezi vardır).</summary>
    public async Task<HttpClient> LoginAsync(UserRole role)
    {
        var ids = await EnsureUsersAsync();
        var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { userId = ids[role], pin = PinOf(role) });
        response.EnsureSuccessStatusCode();
        return client;
    }

    private static string PinOf(UserRole role) => role switch
    {
        UserRole.Admin => AdminPin,
        UserRole.Cashier => "2222",
        _ => "1111",
    };

    /// <summary>İlk çağrıda kurulum yapar: yönetici + birer kasa ve garson.</summary>
    private async Task<Dictionary<UserRole, int>> EnsureUsersAsync()
    {
        await _setupLock.WaitAsync();
        try
        {
            if (_userIds is not null)
                return _userIds;

            var admin = CreateClient();
            var setup = await admin.PostAsJsonAsync("/api/auth/setup", new { name = "Yönetici", pin = AdminPin });
            setup.EnsureSuccessStatusCode();
            var ids = new Dictionary<UserRole, int> { [UserRole.Admin] = (await setup.Content.ReadFromJsonAsync<IdOnly>())!.Id };

            foreach (var (role, name) in new[] { (UserRole.Cashier, "Kasa"), (UserRole.Waiter, "Garson") })
            {
                var created = await admin.PostAsJsonAsync("/api/users", new { name, role = role.ToString(), pin = PinOf(role) });
                created.EnsureSuccessStatusCode();
                ids[role] = (await created.Content.ReadFromJsonAsync<IdOnly>())!.Id;
            }

            return _userIds = ids;
        }
        finally
        {
            _setupLock.Release();
        }
    }

    private record IdOnly(int Id);

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (Directory.Exists(_dataDir))
            Directory.Delete(_dataDir, recursive: true);
    }
}
