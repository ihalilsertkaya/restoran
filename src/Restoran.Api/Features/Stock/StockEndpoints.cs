using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Stock;

public record StockItemRequest([Required, MaxLength(100)] string Name, [Required, MaxLength(20)] string Unit, decimal MinQuantity, bool IsActive = true);

public record StockItemResponse(int Id, string Name, string Unit, decimal Quantity, decimal MinQuantity, bool IsActive, bool IsLow, int ProductCount);

public record StockMovementRequest(StockMovementKind Kind, decimal Quantity, [MaxLength(200)] string? Note);

public record StockMovementResponse(int Id, DateTime At, StockMovementKind Kind, decimal Quantity, int? OrderId, string? Note, string? User);

public record RecipeLineRequest(int StockItemId, decimal Quantity);

public record RecipeRequest(IReadOnlyList<RecipeLineRequest> Lines);

public record RecipeLineResponse(int StockItemId, string StockItemName, string Unit, decimal Quantity);

/// <summary>Stok takibi: malzemeler, giriş / fire / sayım hareketleri ve ürün reçeteleri.</summary>
public static class StockEndpoints
{
    public static void MapStockEndpoints(this IEndpointRouteBuilder api)
    {
        var stock = api.MapGroup("/stock").WithTags("Stok");
        stock.MapGet("/", List).RequireAuthorization(Policies.Cashier);
        stock.MapPost("/", Create).RequireAuthorization(Policies.Admin);
        stock.MapPut("/{id:int}", Update).RequireAuthorization(Policies.Admin);
        stock.MapGet("/{id:int}/movements", Movements).RequireAuthorization(Policies.Cashier);
        stock.MapPost("/{id:int}/movements", AddMovement).RequireAuthorization(Policies.Cashier);

        var recipes = api.MapGroup("/products/{productId:int}/recipe").WithTags("Stok");
        recipes.MapGet("/", GetRecipe).RequireAuthorization(Policies.Cashier);
        recipes.MapPut("/", SaveRecipe).RequireAuthorization(Policies.Admin);
    }

    private static async Task<Ok<List<StockItemResponse>>> List(AppDbContext db, CancellationToken ct)
    {
        var usage = await db.RecipeLines.GroupBy(r => r.StockItemId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var items = await db.StockItems.AsNoTracking().ToListAsync(ct);
        return TypedResults.Ok(items
            .OrderByDescending(s => s.IsActive).ThenByDescending(IsLow).ThenBy(s => s.Name)
            .Select(s => ToResponse(s, usage.GetValueOrDefault(s.Id)))
            .ToList());
    }

    private static async Task<Ok<StockItemResponse>> Create(StockItemRequest request, AppDbContext db, CancellationToken ct)
    {
        var name = request.Name.Trim();
        if (await db.StockItems.AnyAsync(s => s.Name == name, ct))
            throw new DomainException("Bu isimde bir malzeme zaten var.");
        var item = new StockItem { Name = name, Unit = request.Unit.Trim(), MinQuantity = Math.Max(0, request.MinQuantity), IsActive = request.IsActive };
        db.StockItems.Add(item);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(ToResponse(item, 0));
    }

    private static async Task<Results<Ok<StockItemResponse>, NotFound>> Update(int id, StockItemRequest request, AppDbContext db, CancellationToken ct)
    {
        var item = await db.StockItems.FindAsync([id], ct);
        if (item is null)
            return TypedResults.NotFound();
        var name = request.Name.Trim();
        if (await db.StockItems.AnyAsync(s => s.Name == name && s.Id != id, ct))
            throw new DomainException("Bu isimde bir malzeme zaten var.");
        item.Name = name;
        item.Unit = request.Unit.Trim();
        item.MinQuantity = Math.Max(0, request.MinQuantity);
        item.IsActive = request.IsActive;
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(ToResponse(item, await db.RecipeLines.CountAsync(r => r.StockItemId == id, ct)));
    }

    private static async Task<Ok<List<StockMovementResponse>>> Movements(int id, AppDbContext db, CancellationToken ct, int take = 100) =>
        TypedResults.Ok(await db.StockMovements.AsNoTracking()
            .Where(m => m.StockItemId == id)
            .OrderByDescending(m => m.At).ThenByDescending(m => m.Id)
            .Take(Math.Clamp(take, 1, 500))
            .Select(m => new StockMovementResponse(m.Id, m.At, m.Kind, m.Quantity, m.OrderId, m.Note, m.User))
            .ToListAsync(ct));

    /// <summary>Giriş (alım), fire ya da sayım. Sayımda girilen miktar depodaki gerçek miktardır, fark yazılır.</summary>
    private static async Task<Results<Ok<StockItemResponse>, NotFound>> AddMovement(
        int id, StockMovementRequest request, AppDbContext db, ClaimsPrincipal user, TimeProvider clock, CancellationToken ct)
    {
        var item = await db.StockItems.FindAsync([id], ct);
        if (item is null)
            return TypedResults.NotFound();
        var change = request.Kind switch
        {
            StockMovementKind.Purchase when request.Quantity > 0 => request.Quantity,
            StockMovementKind.Waste when request.Quantity > 0 => -request.Quantity,
            StockMovementKind.Count when request.Quantity >= 0 => request.Quantity - item.Quantity,
            StockMovementKind.Sale => throw new DomainException("Satış düşümü otomatik yapılır."),
            _ => throw new DomainException("Miktar sıfırdan büyük olmalı."),
        };
        if (change != 0)
        {
            item.Quantity += change;
            db.StockMovements.Add(new StockMovement
            {
                StockItemId = id, At = clock.GetUtcNow().UtcDateTime, Kind = request.Kind, Quantity = change,
                Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(), User = user.Identity?.Name,
            });
            await db.SaveChangesAsync(ct);
        }
        return TypedResults.Ok(ToResponse(item, await db.RecipeLines.CountAsync(r => r.StockItemId == id, ct)));
    }

    private static async Task<Ok<List<RecipeLineResponse>>> GetRecipe(int productId, AppDbContext db, CancellationToken ct) =>
        TypedResults.Ok(await RecipeAsync(db, productId, ct));

    private static async Task<Results<Ok<List<RecipeLineResponse>>, NotFound>> SaveRecipe(int productId, RecipeRequest request, AppDbContext db, CancellationToken ct)
    {
        if (!await db.Products.AnyAsync(p => p.Id == productId, ct))
            return TypedResults.NotFound();
        var lines = request.Lines.Where(l => l.Quantity > 0).ToList();
        if (lines.Select(l => l.StockItemId).Distinct().Count() != lines.Count)
            throw new DomainException("Bir malzeme reçetede bir kez yer alabilir.");
        var ids = lines.Select(l => l.StockItemId).ToList();
        if (await db.StockItems.CountAsync(s => ids.Contains(s.Id), ct) != ids.Count)
            throw new DomainException("Malzeme bulunamadı.");

        db.RecipeLines.RemoveRange(await db.RecipeLines.Where(r => r.ProductId == productId).ToListAsync(ct));
        db.RecipeLines.AddRange(lines.Select(l => new RecipeLine { ProductId = productId, StockItemId = l.StockItemId, Quantity = l.Quantity }));
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(await RecipeAsync(db, productId, ct));
    }

    private static Task<List<RecipeLineResponse>> RecipeAsync(AppDbContext db, int productId, CancellationToken ct) =>
        db.RecipeLines.AsNoTracking().Where(r => r.ProductId == productId)
            .OrderBy(r => r.StockItem!.Name)
            .Select(r => new RecipeLineResponse(r.StockItemId, r.StockItem!.Name, r.StockItem.Unit, r.Quantity))
            .ToListAsync(ct);

    private static bool IsLow(StockItem s) => s.IsActive && s.MinQuantity > 0 && s.Quantity <= s.MinQuantity;

    private static StockItemResponse ToResponse(StockItem s, int productCount) =>
        new(s.Id, s.Name, s.Unit, s.Quantity, s.MinQuantity, s.IsActive, IsLow(s), productCount);
}
