using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Tables;

public record TableRequest([Required, MaxLength(50)] string Name, [MaxLength(50)] string? Area, int SortOrder = 0);

/// <summary>Masa ve varsa üzerindeki açık adisyonun özeti (garson ekranındaki masa planı için).</summary>
public record TableResponse(
    int Id,
    string Name,
    string? Area,
    int SortOrder,
    int? OpenOrderId,
    decimal? OpenOrderTotal,
    DateTime? OpenedAt);

public static class TableEndpoints
{
    public static void MapTableEndpoints(this IEndpointRouteBuilder api)
    {
        var tables = api.MapGroup("/tables").WithTags("Masalar");
        tables.MapGet("/", GetTables);
        tables.MapPost("/", CreateTable).RequireAuthorization(Policies.Admin);
        tables.MapPut("/{id:int}", UpdateTable).RequireAuthorization(Policies.Admin);
        tables.MapDelete("/{id:int}", DeleteTable).RequireAuthorization(Policies.Admin);
    }

    private static async Task<Ok<List<TableResponse>>> GetTables(AppDbContext db, CancellationToken ct)
    {
        var tables = await db.Tables
            .AsNoTracking()
            .OrderBy(t => t.SortOrder).ThenBy(t => t.Name)
            .ToListAsync(ct);

        var openOrders = await db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .Where(o => o.Status == OrderStatus.Open && o.TableId != null)
            .ToDictionaryAsync(o => o.TableId!.Value, ct);

        var response = tables.Select(t =>
        {
            var order = openOrders.GetValueOrDefault(t.Id);
            return new TableResponse(t.Id, t.Name, t.Area, t.SortOrder, order?.Id, order?.Total, order?.OpenedAt);
        });

        return TypedResults.Ok(response.ToList());
    }

    private static async Task<Created<TableResponse>> CreateTable(TableRequest request, AppDbContext db, CancellationToken ct)
    {
        await EnsureNameIsFreeAsync(db, request.Name, exceptId: null, ct);

        var table = new DiningTable { Name = request.Name.Trim(), Area = request.Area?.Trim(), SortOrder = request.SortOrder };
        db.Tables.Add(table);
        await db.SaveChangesAsync(ct);

        return TypedResults.Created(
            $"/api/tables/{table.Id}",
            new TableResponse(table.Id, table.Name, table.Area, table.SortOrder, null, null, null));
    }

    private static async Task<Results<NoContent, NotFound>> UpdateTable(int id, TableRequest request, AppDbContext db, CancellationToken ct)
    {
        var table = await db.Tables.FindAsync([id], ct);
        if (table is null)
            return TypedResults.NotFound();

        await EnsureNameIsFreeAsync(db, request.Name, exceptId: id, ct);
        table.Name = request.Name.Trim();
        table.Area = request.Area?.Trim();
        table.SortOrder = request.SortOrder;
        await db.SaveChangesAsync(ct);

        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, NotFound>> DeleteTable(int id, AppDbContext db, CancellationToken ct)
    {
        var table = await db.Tables.FindAsync([id], ct);
        if (table is null)
            return TypedResults.NotFound();
        if (await db.Orders.AnyAsync(o => o.TableId == id, ct))
            throw new DomainException("Siparişi olan masa silinemez.");

        db.Tables.Remove(table);
        await db.SaveChangesAsync(ct);

        return TypedResults.NoContent();
    }

    private static async Task EnsureNameIsFreeAsync(AppDbContext db, string name, int? exceptId, CancellationToken ct)
    {
        var trimmed = name.Trim();
        if (await db.Tables.AnyAsync(t => t.Name == trimmed && t.Id != exceptId, ct))
            throw new DomainException($"'{trimmed}' adında bir masa zaten var.");
    }
}
