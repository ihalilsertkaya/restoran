using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Printing;

/// <summary>Bildirilmemiş mutfak değişikliklerini ayara göre yazıcıya ve/veya mutfak ekranına gönderir, sonra işaretler.</summary>
public static class KitchenDispatch
{
    public static async Task SendAsync(AppDbContext db, Order order, string? waiter, DateTime utcNow, bool insidePrinterLock, CancellationToken ct)
    {
        var output = await KitchenSettings.LoadOutputAsync(db, ct);
        if (output is KitchenOutput.Printer or KitchenOutput.Both)
        {
            var settings = await PrintSettings.LoadAsync(db, ct);
            var ticket = Tickets.Kitchen(order, waiter, LocalTime.FromUtc(utcNow), settings.Columns);
            if (insidePrinterLock)
                await PrinterClient.SendAsync(settings.Kitchen, "Mutfak yazıcısı", ticket, ct);
            else
                await PrinterClient.ExclusiveAsync(async () =>
                {
                    await PrinterClient.SendAsync(settings.Kitchen, "Mutfak yazıcısı", ticket, ct);
                    return true;
                }, ct);
        }
        if (output is KitchenOutput.Screen or KitchenOutput.Both)
            db.KitchenTickets.Add(new KitchenTicket
            {
                OrderId = order.Id,
                Title = Tickets.Title(order) + (order.CustomerName is null ? "" : $" · {order.CustomerName}"),
                CreatedAt = utcNow,
                Waiter = waiter,
                Note = order.Note,
                Lines = order.KitchenChanges
                    .OrderByDescending(i => i.KitchenDelta)
                    .Select(i => new KitchenTicketLine { Quantity = i.KitchenDelta, ProductName = i.ProductName, Options = i.Options, Note = i.Note })
                    .ToList(),
            });
        order.MarkSentToKitchen();
    }
}
