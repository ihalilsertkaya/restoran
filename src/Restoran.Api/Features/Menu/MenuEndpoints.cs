using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Menu;

public record CategoryRequest([Required, MaxLength(100)] string Name, int SortOrder = 0);

/// <summary>Seçenek: PriceDelta ürün fiyatına eklenir (eksi olabilir).</summary>
public record OptionRequest(
    [Required, MaxLength(60)] string Name,
    [Range(typeof(decimal), "-100000", "100000", ParseLimitsInInvariantCulture = true)] decimal PriceDelta = 0);

public record OptionGroupRequest(
    [Required, MaxLength(60)] string Name,
    bool IsRequired,
    bool AllowMultiple,
    List<OptionRequest> Options);

/// <summary>OptionGroups gönderilmezse (null) mevcut seçenekler değişmez; boş liste hepsini siler.</summary>
public record ProductRequest(
    [Required, MaxLength(100)] string Name,
    [Range(typeof(decimal), "0", "1000000", ParseLimitsInInvariantCulture = true)] decimal Price,
    int CategoryId,
    bool IsAvailable = true,
    int SortOrder = 0,
    List<OptionGroupRequest>? OptionGroups = null);

public record AvailabilityRequest(bool IsAvailable);

public record OptionResponse(int Id, string Name, decimal PriceDelta);

public record OptionGroupResponse(int Id, string Name, bool IsRequired, bool AllowMultiple, IReadOnlyList<OptionResponse> Options);

public record ProductResponse(
    int Id, int CategoryId, string Name, decimal Price, bool IsAvailable, int SortOrder, string? ImageUrl,
    IReadOnlyList<OptionGroupResponse> OptionGroups)
{
    public static ProductResponse From(Product p) => new(
        p.Id, p.CategoryId, p.Name, p.Price, p.IsAvailable, p.SortOrder,
        p.ImageFile is null ? null : ImageStorage.UrlOf(p.ImageFile),
        p.OptionGroups
            .OrderBy(g => g.SortOrder).ThenBy(g => g.Id)
            .Select(g => new OptionGroupResponse(
                g.Id, g.Name, g.IsRequired, g.AllowMultiple,
                g.Options.OrderBy(o => o.SortOrder).ThenBy(o => o.Id).Select(o => new OptionResponse(o.Id, o.Name, o.PriceDelta)).ToList()))
            .ToList());
}

public record CategoryResponse(int Id, string Name, int SortOrder, IReadOnlyList<ProductResponse> Products)
{
    public static CategoryResponse From(Category c) => new(
        c.Id, c.Name, c.SortOrder,
        c.Products.OrderBy(p => p.SortOrder).ThenBy(p => p.Name).Select(ProductResponse.From).ToList());
}

public static class MenuEndpoints
{
    public static void MapMenuEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGet("/menu", GetMenu).WithTags("Menü");

        // Menüyü düzenlemek yöneticiye; "tükendi" işaretlemek kasaya da açık.
        var categories = api.MapGroup("/categories").WithTags("Menü").RequireAuthorization(Policies.Admin);
        categories.MapPost("/", CreateCategory);
        categories.MapPut("/{id:int}", UpdateCategory);
        categories.MapDelete("/{id:int}", DeleteCategory);

        var products = api.MapGroup("/products").WithTags("Menü");
        products.MapPost("/", CreateProduct).RequireAuthorization(Policies.Admin);
        products.MapPut("/{id:int}", UpdateProduct).RequireAuthorization(Policies.Admin);
        products.MapDelete("/{id:int}", DeleteProduct).RequireAuthorization(Policies.Admin);
        products.MapPut("/{id:int}/availability", SetAvailability).RequireAuthorization(Policies.Cashier);
        // Görsel tarayıcıdan multipart olarak gelir; çerez SameSite=Strict olduğu için antiforgery gerekmez.
        products.MapPost("/{id:int}/image", UploadImage).RequireAuthorization(Policies.Admin).DisableAntiforgery();
        products.MapDelete("/{id:int}/image", DeleteImage).RequireAuthorization(Policies.Admin);
    }

    private static async Task<Ok<List<CategoryResponse>>> GetMenu(AppDbContext db, CancellationToken ct)
    {
        var categories = await db.Categories
            .AsNoTracking()
            .Include(c => c.Products).ThenInclude(p => p.OptionGroups).ThenInclude(g => g.Options)
            .AsSplitQuery()
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .ToListAsync(ct);

        return TypedResults.Ok(categories.Select(CategoryResponse.From).ToList());
    }

    private static async Task<Created<CategoryResponse>> CreateCategory(CategoryRequest request, AppDbContext db, CancellationToken ct)
    {
        await EnsureCategoryNameIsFreeAsync(db, request.Name, exceptId: null, ct);

        var category = new Category { Name = request.Name.Trim(), SortOrder = request.SortOrder };
        db.Categories.Add(category);
        await db.SaveChangesAsync(ct);

        return TypedResults.Created($"/api/categories/{category.Id}", CategoryResponse.From(category));
    }

    private static async Task<Results<NoContent, NotFound>> UpdateCategory(int id, CategoryRequest request, AppDbContext db, CancellationToken ct)
    {
        var category = await db.Categories.FindAsync([id], ct);
        if (category is null)
            return TypedResults.NotFound();

        await EnsureCategoryNameIsFreeAsync(db, request.Name, exceptId: id, ct);
        category.Name = request.Name.Trim();
        category.SortOrder = request.SortOrder;
        await db.SaveChangesAsync(ct);

        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, NotFound>> DeleteCategory(int id, AppDbContext db, CancellationToken ct)
    {
        var category = await db.Categories.FindAsync([id], ct);
        if (category is null)
            return TypedResults.NotFound();
        if (await db.Products.AnyAsync(p => p.CategoryId == id, ct))
            throw new DomainException("İçinde ürün olan kategori silinemez.");

        db.Categories.Remove(category);
        await db.SaveChangesAsync(ct);

        return TypedResults.NoContent();
    }

    private static async Task<Created<ProductResponse>> CreateProduct(ProductRequest request, AppDbContext db, CancellationToken ct)
    {
        await EnsureCategoryExistsAsync(db, request.CategoryId, ct);

        var product = new Product { Name = request.Name.Trim() };
        Apply(request, product);
        ApplyOptions(request.OptionGroups, product, db);
        db.Products.Add(product);
        await db.SaveChangesAsync(ct);

        return TypedResults.Created($"/api/products/{product.Id}", ProductResponse.From(product));
    }

    private static async Task<Results<NoContent, NotFound>> UpdateProduct(int id, ProductRequest request, AppDbContext db, CancellationToken ct)
    {
        var product = await db.Products.Include(p => p.OptionGroups).ThenInclude(g => g.Options).FirstOrDefaultAsync(p => p.Id == id, ct);
        if (product is null)
            return TypedResults.NotFound();

        await EnsureCategoryExistsAsync(db, request.CategoryId, ct);
        Apply(request, product);
        ApplyOptions(request.OptionGroups, product, db);
        await db.SaveChangesAsync(ct);

        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, NotFound>> SetAvailability(int id, AvailabilityRequest request, AppDbContext db, CancellationToken ct)
    {
        var product = await db.Products.FindAsync([id], ct);
        if (product is null)
            return TypedResults.NotFound();

        product.IsAvailable = request.IsAvailable;
        await db.SaveChangesAsync(ct);

        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, NotFound>> DeleteProduct(int id, AppDbContext db, ImageStorage images, CancellationToken ct)
    {
        var product = await db.Products.FindAsync([id], ct);
        if (product is null)
            return TypedResults.NotFound();

        // Geçmiş siparişler ürün adını ve fiyatını kendi üzerinde tuttuğu için silmek güvenli.
        db.Products.Remove(product);
        await db.SaveChangesAsync(ct);
        images.Delete(product.ImageFile);

        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<ProductResponse>, NotFound>> UploadImage(
        int id, IFormFile file, AppDbContext db, ImageStorage images, CancellationToken ct)
    {
        var product = await db.Products.FindAsync([id], ct);
        if (product is null)
            return TypedResults.NotFound();

        var previous = product.ImageFile;
        product.ImageFile = await images.SaveAsync(file, ct);
        await db.SaveChangesAsync(ct);
        images.Delete(previous);

        return TypedResults.Ok(ProductResponse.From(product));
    }

    private static async Task<Results<NoContent, NotFound>> DeleteImage(int id, AppDbContext db, ImageStorage images, CancellationToken ct)
    {
        var product = await db.Products.FindAsync([id], ct);
        if (product is null)
            return TypedResults.NotFound();

        images.Delete(product.ImageFile);
        product.ImageFile = null;
        await db.SaveChangesAsync(ct);

        return TypedResults.NoContent();
    }

    private static void Apply(ProductRequest request, Product product)
    {
        product.Name = request.Name.Trim();
        product.Price = request.Price;
        product.CategoryId = request.CategoryId;
        product.IsAvailable = request.IsAvailable;
        product.SortOrder = request.SortOrder;
    }

    /// <summary>
    /// Seçenek gruplarını isteğe göre yeniler (null: dokunma). Eski seçenekler silinip yenileri yazılır;
    /// geçmiş siparişler seçenek adını ve fiyat farkını kendi üzerinde tuttuğu için etkilenmez.
    /// </summary>
    private static void ApplyOptions(List<OptionGroupRequest>? groups, Product product, AppDbContext db)
    {
        if (groups is null)
            return;
        if (groups.Count > 10)
            throw new DomainException("Bir ürüne en fazla 10 seçenek grubu eklenebilir.");

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in groups)
        {
            var groupName = g.Name.Trim();
            if (!names.Add(groupName))
                throw new DomainException($"'{groupName}' adında iki grup olamaz.");
            if (g.Options is not { Count: > 0 })
                throw new DomainException($"'{groupName}' grubunda en az bir seçenek olmalı.");
            if (g.Options.Count > 30)
                throw new DomainException($"'{groupName}' grubunda en fazla 30 seçenek olabilir.");
            var optionNames = g.Options.Select(o => o.Name.Trim()).ToList();
            if (optionNames.Distinct(StringComparer.OrdinalIgnoreCase).Count() != optionNames.Count)
                throw new DomainException($"'{groupName}' grubunda aynı adlı iki seçenek var.");
        }

        db.RemoveRange(product.OptionGroups.SelectMany(g => g.Options));
        db.RemoveRange(product.OptionGroups);
        product.OptionGroups = groups.Select((g, i) => new OptionGroup
        {
            Name = g.Name.Trim(),
            IsRequired = g.IsRequired,
            AllowMultiple = g.AllowMultiple,
            SortOrder = i,
            Options = g.Options.Select((o, j) => new ProductOption { Name = o.Name.Trim(), PriceDelta = o.PriceDelta, SortOrder = j }).ToList(),
        }).ToList();
    }

    private static async Task EnsureCategoryExistsAsync(AppDbContext db, int categoryId, CancellationToken ct)
    {
        if (!await db.Categories.AnyAsync(c => c.Id == categoryId, ct))
            throw new DomainException("Kategori bulunamadı.");
    }

    private static async Task EnsureCategoryNameIsFreeAsync(AppDbContext db, string name, int? exceptId, CancellationToken ct)
    {
        var trimmed = name.Trim();
        if (await db.Categories.AnyAsync(c => c.Name == trimmed && c.Id != exceptId, ct))
            throw new DomainException($"'{trimmed}' adında bir kategori zaten var.");
    }
}
