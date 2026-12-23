using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;
using Restoran.Api.Features.Orders;

namespace Restoran.Api.Features.Printing;

public enum PrinterTarget { Receipt, Kitchen }

public static class PrintingEndpoints
{
    public static void MapPrintingEndpoints(this IEndpointRouteBuilder api)
    {
        var settings = api.MapGroup("/settings/printing").WithTags("Yazıcı").RequireAuthorization(Policies.Admin);
        settings.MapGet("/", GetSettings);
        settings.MapPut("/", SaveSettings);
        settings.MapPost("/test", Test);

        // Mutfak modu: herkes okur (garson ekranı buna göre davranır), yalnızca yönetici değiştirir.
        api.MapGet("/settings/kitchen", async (AppDbContext db, CancellationToken ct) =>
            TypedResults.Ok(new KitchenSettings(await KitchenSettings.LoadModeAsync(db, ct)))).WithTags("Yazıcı");
        api.MapPut("/settings/kitchen", async (KitchenSettings request, AppDbContext db, CancellationToken ct) =>
        {
            if (!Enum.IsDefined(request.Mode))
                throw new DomainException("Geçersiz mutfak modu.");
            await KitchenSettings.SaveModeAsync(db, request.Mode, ct);
            return TypedResults.Ok(request);
        }).WithTags("Yazıcı").RequireAuthorization(Policies.Admin);

        // Fiş basmak her role açık: garson da mutfağa gönderir, hesap fişi verir.
        var orders = api.MapGroup("/orders").WithTags("Yazıcı");
        orders.MapPost("/{id:int}/send-to-kitchen", SendToKitchen);
        orders.MapPost("/{id:int}/print-bill", PrintBill);
    }

    private static async Task<Ok<PrintSettings>> GetSettings(AppDbContext db, CancellationToken ct) =>
        TypedResults.Ok(await PrintSettings.LoadAsync(db, ct));

    private static async Task<Ok<PrintSettings>> SaveSettings(PrintSettings request, AppDbContext db, CancellationToken ct)
    {
        await request.SaveAsync(db, ct);
        return TypedResults.Ok(await PrintSettings.LoadAsync(db, ct));
    }

    private static async Task<NoContent> Test(AppDbContext db, TimeProvider clock, CancellationToken ct, PrinterTarget target = PrinterTarget.Receipt)
    {
        var settings = await PrintSettings.LoadAsync(db, ct);
        var (printer, name) = target == PrinterTarget.Kitchen ? (settings.Kitchen, "Mutfak yazıcısı") : (settings.Receipt, "Fiş yazıcısı");

        await PrinterClient.SendAsync(printer, name, Tickets.Test(name, LocalTime.Now(clock), settings.Columns), ct);
        return TypedResults.NoContent();
    }

    /// <summary>
    /// Henüz bildirilmemiş ürünleri (ve gönderildikten sonra iptal edilenleri) mutfağa basar.
    /// Fiş basılamazsa ürünler "gönderilmedi" olarak kalır; hiçbir sipariş kaybolmaz.
    /// </summary>
    private static async Task<Results<Ok<OrderResponse>, NotFound>> SendToKitchen(
        int id, AppDbContext db, ClaimsPrincipal user, TimeProvider clock, CancellationToken ct) =>
        await PrinterClient.ExclusiveAsync<Results<Ok<OrderResponse>, NotFound>>(async () =>
        {
            var order = await LoadOrderAsync(db, id, ct);
            if (order is null)
                return TypedResults.NotFound();
            if (order.KitchenChanges.Count == 0)
                return TypedResults.Ok(OrderResponse.From(order));
            if (await KitchenSettings.LoadModeAsync(db, ct) == KitchenMode.Off)
            {
                order.MarkSentToKitchen();
                await db.SaveChangesAsync(ct);
                return TypedResults.Ok(OrderResponse.From(order));
            }

            var settings = await PrintSettings.LoadAsync(db, ct);
            var ticket = Tickets.Kitchen(order, user.Identity?.Name, LocalTime.Now(clock), settings.Columns);
            await PrinterClient.SendAsync(settings.Kitchen, "Mutfak yazıcısı", ticket, ct);

            order.MarkSentToKitchen();
            await db.SaveChangesAsync(ct);
            return TypedResults.Ok(OrderResponse.From(order));
        }, ct);

    private static async Task<Results<NoContent, NotFound>> PrintBill(
        int id, AppDbContext db, ClaimsPrincipal user, TimeProvider clock, CancellationToken ct)
    {
        var order = await LoadOrderAsync(db, id, ct);
        if (order is null)
            return TypedResults.NotFound();
        if (order.Items.All(i => i.IsCancelled))
            throw new DomainException("Adisyonda ürün yok.");

        var settings = await PrintSettings.LoadAsync(db, ct);
        var receipt = Tickets.Bill(order, settings, user.Identity?.Name, LocalTime.Now(clock));
        await PrinterClient.ExclusiveAsync(async () =>
        {
            await PrinterClient.SendAsync(settings.Receipt, "Fiş yazıcısı", receipt, ct);
            return true;
        }, ct);

        return TypedResults.NoContent();
    }

    private static Task<Order?> LoadOrderAsync(AppDbContext db, int id, CancellationToken ct) => db.Orders
        .Include(o => o.Table)
        .Include(o => o.Items)
        .Include(o => o.Payments)
        .AsSplitQuery()
        .FirstOrDefaultAsync(o => o.Id == id, ct);
}
