using System.Text.Json.Serialization;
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
using Restoran.Api.Features.System;
using Restoran.Api.Features.Trendyol;
using Restoran.Api.Features.Tables;
using Restoran.Api.Features.Users;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("Default")));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ImageStorage>();
builder.Services.AddSingleton<IMailSender, SmtpMailSender>();
builder.Services.AddHttpClient("trendyol");
builder.Services.AddSingleton<ITrendyolApiFactory, TrendyolApiFactory>();
// Zamanlanmış e-posta raporları (testlerde kapalı: dakikada bir arka plan işi çalıştırmasın).
if (!builder.Environment.IsEnvironment("Testing"))
    builder.Services.AddHostedService<ReportScheduler>();
if (!builder.Environment.IsEnvironment("Testing"))
    builder.Services.AddHostedService<TrendyolWorker>();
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
api.MapReportEndpoints();
api.MapAccountEndpoints();
api.MapPrintingEndpoints();
api.MapQuickNoteEndpoints();
api.MapMailEndpoints();
api.MapTrendyolEndpoints();
api.MapSystemStatusEndpoints();
api.MapFallback(() => TypedResults.NotFound()).AllowAnonymous();

// Arayüz (web/ klasöründen build edilip wwwroot'a kopyalanır). Bilinmeyen adresler
// React'e bırakılır ki /orders/5 gibi sayfalar yenilenince de açılsın.
app.MapFallbackToFile("index.html").AllowAnonymous();

app.Run();
