using System.Text.Json.Serialization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Features.Accounts;
using Restoran.Api.Features.Auth;
using Restoran.Api.Features.Menu;
using Restoran.Api.Features.Orders;
using Restoran.Api.Features.Printing;
using Restoran.Api.Features.Reporting;
using Restoran.Api.Features.Reports;
using Restoran.Api.Features.Sales;
using Restoran.Api.Features.Cash;
using Restoran.Api.Features.Expenses;
using Restoran.Api.Features.Export;
using Restoran.Api.Features.Delivery;
using Restoran.Api.Features.Stock;
using Restoran.Api.Features.QrMenu;
using Restoran.Api.Features.Kitchen;
using Restoran.Api.Features.Reservations;
using Restoran.Api.Features.SiteMenu;
using Restoran.Api.Features.System;
using Restoran.Api.Features.Trendyol;
using Restoran.Api.Features.Tables;
using Restoran.Api.Features.Users;
using Microsoft.Extensions.Hosting.WindowsServices;
using Scalar.AspNetCore;

// Komut satırından yedek (Windows'ta gece yedeği bunu çağırır): Restoran.Api yedekle --veri ... --hedef ...
if (args is [BackupCommand.Name, ..])
{
    Environment.ExitCode = BackupCommand.Run(args[1..], Console.Out, Console.Error);
    return;
}

// Windows servisi olarak çalışırken çalışma klasörü C:\Windows\System32 olur; arayüz dosyaları (wwwroot) ve
// appsettings.json uygulamanın kendi klasöründen okunsun. Linux'ta ve geliştirmede hiçbir şey değişmez.
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = WindowsServiceHelpers.IsWindowsService() ? AppContext.BaseDirectory : null,
});
builder.Services.AddWindowsService(options => options.ServiceName = "Restoran");

// Oturum çerezlerinin anahtarı. Linux'ta servis kullanıcısının ev klasöründe (/var/lib/restoran/.aspnet) kendiliğinden
// saklanır; Windows kurulumu veri klasörünü bu ayarla verir ki servis yeniden başlayınca herkes çıkış yapmış olmasın.
if (builder.Configuration["DataProtection:KeysDir"] is { Length: > 0 } keysDir)
{
    var dataProtection = builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keysDir));
    if (OperatingSystem.IsWindows())
        dataProtection.ProtectKeysWithDpapi(protectToLocalMachine: true);
}

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("Default")));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ImageStorage>();
builder.Services.AddSingleton<IMailSender, SmtpMailSender>();
builder.Services.AddHttpClient("trendyol");
builder.Services.AddHttpClient("site-menu", c => c.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddSingleton<SiteMenuPublisher>();
builder.Services.AddSingleton<ITrendyolApiFactory, TrendyolApiFactory>();
// Zamanlanmış e-posta raporları (testlerde kapalı: dakikada bir arka plan işi çalıştırmasın).
if (!builder.Environment.IsEnvironment("Testing"))
    builder.Services.AddHostedService<ReportScheduler>();
if (!builder.Environment.IsEnvironment("Testing"))
    builder.Services.AddHostedService<TrendyolWorker>();
if (!builder.Environment.IsEnvironment("Testing"))
    builder.Services.AddHostedService<SiteMenuWorker>();
builder.Services.AddRestaurantAuth();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<DomainExceptionHandler>();
builder.Services.AddValidation();
builder.Services.AddOpenApi();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

// Arayüz dosyaları (wwwroot) ve ürün görselleri girişsiz sunulur.
app.UseStaticFiles();
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(app.Services.GetRequiredService<ImageStorage>().Root),
    RequestPath = ImageStorage.RequestPath,
});

app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference().AllowAnonymous();
}

await app.InitializeDatabaseAsync();

var api = app.MapGroup("/api");
api.MapAuthEndpoints();
api.MapUserEndpoints();
api.MapMenuEndpoints();
api.MapTableEndpoints();
api.MapOrderEndpoints();
api.MapOrderCorrectionEndpoints();
api.MapOrderTransferEndpoints();
api.MapCashEndpoints();
api.MapExpenseEndpoints();
api.MapReportEndpoints();
api.MapStaffReport();
api.MapExportEndpoints();
api.MapDeliveryEndpoints();
api.MapStockEndpoints();
api.MapQrMenuEndpoints();
api.MapKitchenDisplayEndpoints();
api.MapReservationEndpoints();
api.MapSiteMenuEndpoints();
api.MapSalesEndpoints();
api.MapAccountEndpoints();
api.MapPrintingEndpoints();
api.MapPrinterToolsEndpoints();
api.MapQuickNoteEndpoints();
api.MapMailEndpoints();
api.MapTrendyolEndpoints();
api.MapSystemStatusEndpoints();
api.MapFallback(() => TypedResults.NotFound()).AllowAnonymous();

// Arayüz (web/ klasöründen build edilip wwwroot'a kopyalanır). Bilinmeyen adresler
// React'e bırakılır ki /orders/5 gibi sayfalar yenilenince de açılsın.
app.MapFallbackToFile("index.html").AllowAnonymous();

app.Run();
