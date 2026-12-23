using Microsoft.AspNetCore.Http.HttpResults;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Printing;

public sealed record ScanRequest(bool AllDevices = false, int[]? ExtraPorts = null);

/// <summary>Ayarlar → Yazıcı: ağ taraması, durum, çekmece/kesme ve Xprinter ağ ayarları (yalnızca yönetici).</summary>
public static class PrinterToolsEndpoints
{
    public static void MapPrinterToolsEndpoints(this IEndpointRouteBuilder api)
    {
        var tools = api.MapGroup("/settings/printing").WithTags("Yazıcı").RequireAuthorization(Policies.Admin);
        tools.MapPost("/scan", Scan);
        tools.MapGet("/status", Status);
        tools.MapPost("/drawer", Drawer);
        tools.MapPost("/cut", Cut);
        tools.MapGet("/network", GetNetwork);
        tools.MapPut("/network", SaveNetwork);
    }

    private static async Task<Ok<ScanResult>> Scan(ScanRequest request, CancellationToken ct)
    {
        var extra = (request.ExtraPorts ?? []).Where(p => p is > 0 and <= 65535).Distinct().Take(10).ToArray();
        return TypedResults.Ok(await NetworkScanner.ScanLocalNetworkAsync(request.AllDevices, extra, ct));
    }

    private static async Task<Ok<PrinterStatusInfo>> Status(AppDbContext db, CancellationToken ct, PrinterTarget target = PrinterTarget.Receipt)
    {
        var (printer, name) = await ResolveAsync(db, target, ct);
        return TypedResults.Ok(await PrinterStatus.QueryAsync(printer, name, ct));
    }

    private static async Task<NoContent> Drawer(AppDbContext db, CancellationToken ct, PrinterTarget target = PrinterTarget.Receipt)
    {
        var (printer, name) = await ResolveAsync(db, target, ct);
        await PrinterClient.SendAsync(printer, name, PrinterStatus.OpenDrawer, ct);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> Cut(AppDbContext db, CancellationToken ct, PrinterTarget target = PrinterTarget.Receipt)
    {
        var (printer, name) = await ResolveAsync(db, target, ct);
        await PrinterClient.SendAsync(printer, name, PrinterStatus.Cut, ct);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<PrinterNetworkConfig>> GetNetwork(AppDbContext db, CancellationToken ct, PrinterTarget target = PrinterTarget.Receipt)
    {
        var (printer, name) = await ResolveAsync(db, target, ct);
        var host = printer?.Host ?? throw new DomainException($"{name} ayarlanmamış. Önce IP adresini girin.");
        return TypedResults.Ok(await XprinterNetwork.ReadAsync(host, ct));
    }

    /// <summary>
    /// Yazıcının ağ ayarını değiştirir ve yeniden başlatır. Sabit IP değiştiyse uygulamadaki
    /// yazıcı adresi de yenisiyle güncellenir; böylece fişler yeni adrese gider.
    /// </summary>
    private static async Task<Ok<PrintSettings>> SaveNetwork(PrinterNetworkConfig request, AppDbContext db, CancellationToken ct, PrinterTarget target = PrinterTarget.Receipt)
    {
        var settings = await PrintSettings.LoadAsync(db, ct);
        var (printer, name) = Pick(settings, target);
        var host = printer?.Host ?? throw new DomainException($"{name} ayarlanmamış. Önce IP adresini girin.");

        await XprinterNetwork.ApplyAsync(host, request, ct);

        if (!request.Dhcp && request.Ip.Trim() != host)
        {
            var newIp = request.Ip.Trim();
            // Mutfak yazıcısı ayrı tanımlı değilse fiş yazıcısını kullanır; o durumda sadece fiş adresi değişir.
            settings = target == PrinterTarget.Kitchen && settings.KitchenHost is not null
                ? settings with { KitchenHost = newIp }
                : settings with { ReceiptHost = settings.ReceiptHost == host ? newIp : settings.ReceiptHost,
                                  KitchenHost = settings.KitchenHost == host ? newIp : settings.KitchenHost };
            await settings.SaveAsync(db, ct);
        }
        return TypedResults.Ok(await PrintSettings.LoadAsync(db, ct));
    }

    private static async Task<((string Host, int Port)? Printer, string Name)> ResolveAsync(AppDbContext db, PrinterTarget target, CancellationToken ct) =>
        Pick(await PrintSettings.LoadAsync(db, ct), target);

    private static ((string Host, int Port)? Printer, string Name) Pick(PrintSettings s, PrinterTarget target) =>
        target == PrinterTarget.Kitchen ? (s.Kitchen, "Mutfak yazıcısı") : (s.Receipt, "Fiş yazıcısı");
}
