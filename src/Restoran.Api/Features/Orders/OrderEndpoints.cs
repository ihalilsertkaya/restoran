using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;
using Restoran.Api.Features.Printing;

namespace Restoran.Api.Features.Orders;

public record CreateOrderRequest(OrderChannel Channel, int? TableId, [MaxLength(500)] string? Note, int? CustomerId = null);

/// <summary>OptionIds: ürünün seçenek grupları için seçilen seçenekler (zorunlu gruplar boş bırakılamaz).</summary>
public record AddItemRequest(int ProductId, [Range(1, 100)] int Quantity = 1, [MaxLength(200)] string? Note = null, List<int>? OptionIds = null);

/// <summary>Kalemde değişiklik. Gönderilmeyen alan değişmez; Note = "" notu siler.</summary>
public record ChangeItemRequest([Range(-100, 100)] int? QuantityChange, bool? IsComplimentary, [MaxLength(200)] string? Note);

public record DiscountRequest(DiscountKind Kind, [Range(typeof(decimal), "0", "1000000", ParseLimitsInInvariantCulture = true)] decimal Value);

/// <summary>AccountId sadece borca yazarken (Method = Debt) müşteri hesabıdır.</summary>
public record AddPaymentRequest(
    [Range(typeof(decimal), "0.01", "1000000", ParseLimitsInInvariantCulture = true)] decimal Amount,
    PaymentMethod Method,
    int? AccountId = null);

public record PayItemRequest(int ItemId, [Range(1, 100)] int Quantity);

/// <summary>Seçilen ürünlerin hesabını öder; tutarı sunucu hesaplar (bkz. Order.PayItems).</summary>
public record PayItemsRequest(
    [MinLength(1)] List<PayItemRequest> Items,
    PaymentMethod Method,
    int? AccountId = null);

public record MoveOrderRequest(int TableId);

public static class OrderEndpoints
{
    public static void MapOrderEndpoints(this IEndpointRouteBuilder api)
    {
        var orders = api.MapGroup("/orders").WithTags("Siparişler");
        orders.MapGet("/", GetOrders);
        orders.MapGet("/{id:int}", GetOrder);
        orders.MapPost("/", CreateOrder);
        orders.MapPost("/{id:int}/items", AddItem);
        orders.MapPatch("/{id:int}/items/{itemId:int}", ChangeItem);
        orders.MapDelete("/{id:int}/items/{itemId:int}", CancelItem);
        orders.MapPost("/{id:int}/products/{productId:int}/remove-one", RemoveOneProduct);
        orders.MapPut("/{id:int}/discount", ApplyDiscount);
        orders.MapDelete("/{id:int}/discount", RemoveDiscount);
        orders.MapPost("/{id:int}/payments", AddPayment);
        orders.MapPost("/{id:int}/payments/items", PayItems);
        orders.MapPost("/{id:int}/close", CloseWithoutPayment);
        orders.MapPost("/{id:int}/move", MoveToTable);
        orders.MapPost("/{id:int}/cancel", CancelOrder);
    }

    private static async Task<Ok<List<OrderResponse>>> GetOrders(AppDbContext db, CancellationToken ct, OrderStatus status = OrderStatus.Open)
    {
        var orders = await QueryOrders(db)
            .AsNoTracking()
            .Where(o => o.Status == status)
            .OrderByDescending(o => o.OpenedAt)
            .Take(200)
            .ToListAsync(ct);

        return TypedResults.Ok(orders.Select(OrderResponse.From).ToList());
    }

    private static async Task<Results<Ok<OrderResponse>, NotFound>> GetOrder(int id, AppDbContext db, CancellationToken ct)
    {
        var order = await QueryOrders(db).AsNoTracking().FirstOrDefaultAsync(o => o.Id == id, ct);
        return order is null ? TypedResults.NotFound() : TypedResults.Ok(OrderResponse.From(order));
    }

    private static async Task<Created<OrderResponse>> CreateOrder(
        CreateOrderRequest request, AppDbContext db, ClaimsPrincipal user, TimeProvider clock, CancellationToken ct)
    {
        if (request.TableId is int tableId)
            await EnsureTableIsFreeAsync(db, tableId, ct);

        var order = Order.Open(request.Channel, request.TableId, request.Note, Now(clock));
        if (request.CustomerId is int customerId)
            order.SetCustomer(await db.Customers.FindAsync([customerId], ct) ?? throw new DomainException("Müşteri bulunamadı."));
        db.Orders.Add(order);
        await db.SaveChangesAsync(ct);
        db.StaffActivities.Add(new StaffActivity { At = Now(clock), User = user.Identity?.Name, Kind = StaffActivityKind.OrderOpened, OrderId = order.Id });
        await db.SaveChangesAsync(ct);

        var created = await QueryOrders(db).AsNoTracking().SingleAsync(o => o.Id == order.Id, ct);
        return TypedResults.Created($"/api/orders/{order.Id}", OrderResponse.From(created));
    }

    private static async Task<Results<Ok<OrderResponse>, NotFound>> AddItem(
        int id, AddItemRequest request, AppDbContext db, ClaimsPrincipal user, CancellationToken ct)
    {
        var product = await db.Products.Include(p => p.OptionGroups).ThenInclude(g => g.Options)
            .FirstOrDefaultAsync(p => p.Id == request.ProductId, ct)
            ?? throw new DomainException("Ürün bulunamadı.");
        var options = product.ChooseOptions(request.OptionIds ?? []);

        return await UpdateAsync(db, user, id, o => o.AddItem(product, request.Quantity, request.Note, options), ct);
    }

    private static Task<Results<Ok<OrderResponse>, NotFound>> ChangeItem(
        int id, int itemId, ChangeItemRequest request, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        UpdateAsync(db, user, id, o =>
        {
            if (request.IsComplimentary is not null)
                user.EnsureCashier("İkram");
            if (request.QuantityChange is int change)
                o.ChangeItemQuantity(itemId, change);
            if (request.IsComplimentary is bool isComplimentary)
                o.SetComplimentary(itemId, isComplimentary);
            if (request.Note is not null)
                o.SetItemNote(itemId, request.Note);
        }, ct);

    private static Task<Results<Ok<OrderResponse>, NotFound>> RemoveOneProduct(
        int id, int productId, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        UpdateAsync(db, user, id, o => o.RemoveOneOf(productId), ct);

    private static Task<Results<Ok<OrderResponse>, NotFound>> CancelItem(int id, int itemId, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        UpdateAsync(db, user, id, o => o.CancelItem(itemId), ct);

    private static Task<Results<Ok<OrderResponse>, NotFound>> ApplyDiscount(
        int id, DiscountRequest request, AppDbContext db, ClaimsPrincipal user, CancellationToken ct)
    {
        user.EnsureCashier("İndirim");
        return UpdateAsync(db, user, id, o => o.ApplyDiscount(request.Kind, request.Value), ct);
    }

    private static Task<Results<Ok<OrderResponse>, NotFound>> RemoveDiscount(int id, AppDbContext db, ClaimsPrincipal user, CancellationToken ct)
    {
        user.EnsureCashier("İndirim");
        return UpdateAsync(db, user, id, o => o.RemoveDiscount(), ct);
    }

    private static async Task<Results<Ok<OrderResponse>, NotFound>> AddPayment(
        int id, AddPaymentRequest request, AppDbContext db, ClaimsPrincipal user, TimeProvider clock, CancellationToken ct)
    {
        var customer = await FindDebtCustomerAsync(request.Method, request.AccountId, db, user, ct);
        var now = Now(clock);
        return await UpdateAsync(db, user, id, o =>
        {
            var payment = o.AddPayment(request.Amount, request.Method, now, customer?.Id, user.Identity?.Name);
            ChargeCustomer(db, customer, o, payment.Amount, now, user);
        }, ct);
    }

    /// <summary>Masada seçilen ürünlerin hesabını ayrı öder ("ürüne göre öde").</summary>
    private static async Task<Results<Ok<OrderResponse>, NotFound>> PayItems(
        int id, PayItemsRequest request, AppDbContext db, ClaimsPrincipal user, TimeProvider clock, CancellationToken ct)
    {
        var customer = await FindDebtCustomerAsync(request.Method, request.AccountId, db, user, ct);
        var now = Now(clock);
        return await UpdateAsync(db, user, id, o =>
        {
            var payment = o.PayItems(request.Items.Select(i => (i.ItemId, i.Quantity)), request.Method, now, customer?.Id, user.Identity?.Name);
            ChargeCustomer(db, customer, o, payment.Amount, now, user);
        }, ct);
    }

    /// <summary>Borca yazma sadece kasa/yönetici içindir; müşteri hesabı bulunur.</summary>
    private static async Task<Account?> FindDebtCustomerAsync(
        PaymentMethod method, int? accountId, AppDbContext db, ClaimsPrincipal user, CancellationToken ct)
    {
        if (method != PaymentMethod.Debt)
            return null;
        user.EnsureCashier("Borca yazma");
        return await db.Accounts.FirstOrDefaultAsync(a => a.Id == accountId && a.Kind == AccountKind.Customer && a.IsActive, ct)
            ?? throw new DomainException("Müşteri bulunamadı.");
    }

    /// <summary>Borca yazılan tutar müşterinin cari hesabına borç olarak geçer.</summary>
    private static void ChargeCustomer(AppDbContext db, Account? customer, Order order, decimal amount, DateTime now, ClaimsPrincipal user)
    {
        if (customer is null)
            return;
        db.AccountEntries.Add(new AccountEntry
        {
            AccountId = customer.Id,
            Kind = EntryKind.Charge,
            Amount = amount,
            OrderId = order.Id,
            Description = $"{order.Table?.Name ?? "Paket"} adisyonu #{order.Id}",
            Date = now,
            CreatedBy = user.Identity?.Name,
        });
    }

    private static Task<Results<Ok<OrderResponse>, NotFound>> CloseWithoutPayment(
        int id, AppDbContext db, ClaimsPrincipal user, TimeProvider clock, CancellationToken ct) =>
        UpdateAsync(db, user, id, o => o.CloseWithoutPayment(Now(clock)), ct);

    private static Task<Results<Ok<OrderResponse>, NotFound>> CancelOrder(
        int id, AppDbContext db, ClaimsPrincipal user, TimeProvider clock, CancellationToken ct)
    {
        user.EnsureCashier("Sipariş iptali");
        return UpdateAsync(db, user, id, o => o.Cancel(Now(clock)), ct);
    }

    private static async Task<Results<Ok<OrderResponse>, NotFound>> MoveToTable(
        int id, MoveOrderRequest request, AppDbContext db, ClaimsPrincipal user, CancellationToken ct)
    {
        await EnsureTableIsFreeAsync(db, request.TableId, ct);
        var result = await UpdateAsync(db, user, id, o => o.MoveToTable(request.TableId), ct);
        if (result.Result is NotFound)
            return result;

        // Yeni masanın adı response'ta görünsün diye tekrar okunur.
        var moved = await QueryOrders(db).AsNoTracking().SingleAsync(o => o.Id == id, ct);
        return TypedResults.Ok(OrderResponse.From(moved));
    }

    /// <summary>Siparişi yükler, iş kuralını uygular, kaydeder ve güncel halini döndürür.</summary>
    private static async Task<Results<Ok<OrderResponse>, NotFound>> UpdateAsync(
        AppDbContext db, ClaimsPrincipal user, int id, Action<Order> change, CancellationToken ct)
    {
        var order = await QueryOrders(db).FirstOrDefaultAsync(o => o.Id == id, ct);
        if (order is null)
            return TypedResults.NotFound();

        var before = StaffActivityLog.Snapshot(order);
        change(order);
        StaffActivityLog.Record(db, order, before, user.Identity?.Name, DateTime.UtcNow);
        await KitchenSettings.ApplyAsync(db, order, ct);
        await db.SaveChangesAsync(ct);

        return TypedResults.Ok(OrderResponse.From(order));
    }

    private static IQueryable<Order> QueryOrders(AppDbContext db) => db.Orders
        .Include(o => o.Table)
        .Include(o => o.Items)
        .Include(o => o.Payments)
        .AsSplitQuery();

    private static async Task EnsureTableIsFreeAsync(AppDbContext db, int tableId, CancellationToken ct)
    {
        if (!await db.Tables.AnyAsync(t => t.Id == tableId, ct))
            throw new DomainException("Masa bulunamadı.");
        if (await db.Orders.AnyAsync(o => o.TableId == tableId && o.Status == OrderStatus.Open, ct))
            throw new DomainException("Bu masada zaten açık bir adisyon var.");
    }

    private static DateTime Now(TimeProvider clock) => clock.GetUtcNow().UtcDateTime;
}
