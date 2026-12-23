using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Orders;

public record TransferLine(int ItemId, [Range(1, 100)] int Quantity);

public record TransferRequest(int TargetTableId, [Required, MinLength(1)] List<TransferLine> Items);

public record MergeRequest(int TargetTableId);

/// <summary>Taşıma sonucu: hedef adisyon ve (boşaldıysa silinen) kaynak adisyonun güncel hâli.</summary>
public record TransferResponse(OrderResponse Target, OrderResponse? Source);

/// <summary>Masa birleştirme ve masalar arası ürün taşıma (her rol yapabilir).</summary>
public static class OrderTransferEndpoints
{
    public static void MapOrderTransferEndpoints(this IEndpointRouteBuilder api)
    {
        var orders = api.MapGroup("/orders").WithTags("Siparişler").RequireAuthorization();
        orders.MapPost("/{id:int}/transfer", Transfer);
        orders.MapPost("/{id:int}/merge", Merge);
    }

    private static Task<Results<Ok<TransferResponse>, NotFound>> Transfer(int id, TransferRequest request, AppDbContext db, TimeProvider clock, CancellationToken ct) =>
        RunAsync(db, id, request.TargetTableId, createIfFree: true, clock, ct,
            (source, target) => source.TransferItemsTo(target, request.Items.Select(i => (i.ItemId, i.Quantity)).ToList()));

    private static Task<Results<Ok<TransferResponse>, NotFound>> Merge(int id, MergeRequest request, AppDbContext db, TimeProvider clock, CancellationToken ct) =>
        RunAsync(db, id, request.TargetTableId, createIfFree: false, clock, ct, (source, target) => source.MergeInto(target));

    private static async Task<Results<Ok<TransferResponse>, NotFound>> RunAsync(
        AppDbContext db, int id, int targetTableId, bool createIfFree, TimeProvider clock, CancellationToken ct, Action<Order, Order> change)
    {
        var source = await Query(db).FirstOrDefaultAsync(o => o.Id == id, ct);
        if (source is null)
            return TypedResults.NotFound();
        var table = await db.Tables.FirstOrDefaultAsync(t => t.Id == targetTableId, ct) ?? throw new DomainException("Masa bulunamadı.");
        if (source.TableId == targetTableId)
            throw new DomainException("Ürünler zaten bu masada.");

        var target = await Query(db).FirstOrDefaultAsync(o => o.TableId == targetTableId && o.Status == OrderStatus.Open, ct);
        if (target is null)
        {
            if (!createIfFree)
                throw new DomainException($"{table.Name} boş. Birleştirmek için dolu bir masa seçin; boş masaya geçmek için 'Masayı değiştir'i kullanın.");
            target = Order.Open(OrderChannel.DineIn, targetTableId, null, clock.GetUtcNow().UtcDateTime);
            db.Orders.Add(target);
        }

        change(source, target);

        var sourceDeleted = source.IsEmpty;
        if (sourceDeleted)
            db.Orders.Remove(source);
        await db.SaveChangesAsync(ct);

        var savedTarget = await Query(db).AsNoTracking().SingleAsync(o => o.Id == target.Id, ct);
        return TypedResults.Ok(new TransferResponse(OrderResponse.From(savedTarget), sourceDeleted ? null : OrderResponse.From(source)));
    }

    private static IQueryable<Order> Query(AppDbContext db) => db.Orders
        .Include(o => o.Table)
        .Include(o => o.Items)
        .Include(o => o.Payments)
        .AsSplitQuery();
}
