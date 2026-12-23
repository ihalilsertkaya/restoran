using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;
using Restoran.Api.Features.Orders;

namespace Restoran.Api.Features.Delivery;

public record CustomerRequest(
    [Required, MaxLength(30)] string Phone,
    [Required, MaxLength(100)] string Name,
    [MaxLength(300)] string? Address,
    [MaxLength(300)] string? Directions,
    [MaxLength(300)] string? Note);

public record CustomerResponse(int Id, string Phone, string Name, string? Address, string? Directions, string? Note, int OrderCount, decimal OrderTotal, DateTime? LastOrderAt);

public record CustomerOrder(int Id, DateTime OpenedAt, OrderStatus Status, decimal Total, string Items);

public record CustomerLookupResponse(CustomerResponse? Customer, IReadOnlyList<CustomerOrder> RecentOrders);

public record SetCustomerRequest(int CustomerId);

public record AssignCourierRequest(int? CourierId);

public record CourierRequest([Required, MaxLength(100)] string Name, [MaxLength(30)] string? Phone, bool IsActive = true);

public record CourierResponse(int Id, string Name, string? Phone, bool IsActive);

/// <summary>Telefonla paket sipariş: müşteri defteri, kurye listesi ve siparişe müşteri / kurye atama. Her rol kullanabilir.</summary>
public static class DeliveryEndpoints
{
    public static void MapDeliveryEndpoints(this IEndpointRouteBuilder api)
    {
        var customers = api.MapGroup("/customers").WithTags("Müşteri defteri").RequireAuthorization();
        customers.MapGet("/lookup", Lookup);
        customers.MapGet("/", Search);
        customers.MapPost("/", Create);
        customers.MapPut("/{id:int}", Update);

        var couriers = api.MapGroup("/couriers").WithTags("Kuryeler").RequireAuthorization();
        couriers.MapGet("/", async (AppDbContext db, CancellationToken ct) =>
            TypedResults.Ok(await db.Couriers.AsNoTracking().OrderByDescending(c => c.IsActive).ThenBy(c => c.Name)
                .Select(c => new CourierResponse(c.Id, c.Name, c.Phone, c.IsActive)).ToListAsync(ct)));
        couriers.MapPost("/", CreateCourier);
        couriers.MapPut("/{id:int}", UpdateCourier);

        var orders = api.MapGroup("/orders").WithTags("Siparişler").RequireAuthorization();
        orders.MapPost("/{id:int}/customer", SetCustomer);
        orders.MapPost("/{id:int}/courier", AssignCourier);
    }

    private static async Task<Ok<CustomerLookupResponse>> Lookup(string phone, AppDbContext db, CancellationToken ct)
    {
        var normalized = Customer.NormalizePhone(phone);
        var customer = normalized.Length < 7 ? null : await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Phone == normalized, ct);
        if (customer is null)
            return TypedResults.Ok(new CustomerLookupResponse(null, []));
        var recent = await db.Orders.AsNoTracking().Include(o => o.Items)
            .Where(o => o.CustomerId == customer.Id)
            .OrderByDescending(o => o.OpenedAt).Take(5).ToListAsync(ct);
        return TypedResults.Ok(new CustomerLookupResponse(
            await ToResponseAsync(db, customer, ct),
            recent.Select(o => new CustomerOrder(o.Id, o.OpenedAt, o.Status, o.Total,
                string.Join(", ", o.Items.Where(i => !i.IsCancelled).Select(i => $"{i.Quantity}× {i.ProductName}")))).ToList()));
    }

    private static async Task<Ok<List<CustomerResponse>>> Search(AppDbContext db, CancellationToken ct, string? q = null)
    {
        var query = db.Customers.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var text = q.Trim();
            var digits = Customer.NormalizePhone(text);
            query = query.Where(c => EF.Functions.Like(c.Name, $"%{text}%") || (digits.Length >= 3 && c.Phone.Contains(digits))
                                     || (c.Address != null && EF.Functions.Like(c.Address, $"%{text}%")));
        }
        var customers = await query.OrderBy(c => c.Name).Take(100).ToListAsync(ct);
        var list = new List<CustomerResponse>();
        foreach (var c in customers)
            list.Add(await ToResponseAsync(db, c, ct));
        return TypedResults.Ok(list);
    }

    private static async Task<Ok<CustomerResponse>> Create(CustomerRequest request, AppDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var phone = ValidPhone(request.Phone);
        if (await db.Customers.AnyAsync(c => c.Phone == phone, ct))
            throw new DomainException("Bu telefon numarası zaten kayıtlı.");
        var customer = new Customer { Phone = phone, Name = request.Name.Trim(), CreatedAt = clock.GetUtcNow().UtcDateTime };
        Apply(customer, request);
        db.Customers.Add(customer);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(await ToResponseAsync(db, customer, ct));
    }

    private static async Task<Results<Ok<CustomerResponse>, NotFound>> Update(int id, CustomerRequest request, AppDbContext db, CancellationToken ct)
    {
        var customer = await db.Customers.FindAsync([id], ct);
        if (customer is null)
            return TypedResults.NotFound();
        var phone = ValidPhone(request.Phone);
        if (await db.Customers.AnyAsync(c => c.Phone == phone && c.Id != id, ct))
            throw new DomainException("Bu telefon numarası başka bir müşteride kayıtlı.");
        customer.Phone = phone;
        customer.Name = request.Name.Trim();
        Apply(customer, request);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(await ToResponseAsync(db, customer, ct));
    }

    private static async Task<Results<Ok<OrderResponse>, NotFound>> SetCustomer(int id, SetCustomerRequest request, AppDbContext db, CancellationToken ct)
    {
        var order = await LoadOrderAsync(db, id, ct);
        if (order is null)
            return TypedResults.NotFound();
        order.SetCustomer(await db.Customers.FindAsync([request.CustomerId], ct) ?? throw new DomainException("Müşteri bulunamadı."));
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(OrderResponse.From(order));
    }

    private static async Task<Results<Ok<OrderResponse>, NotFound>> AssignCourier(
        int id, AssignCourierRequest request, AppDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var order = await LoadOrderAsync(db, id, ct);
        if (order is null)
            return TypedResults.NotFound();
        Courier? courier = null;
        if (request.CourierId is int courierId)
        {
            courier = await db.Couriers.FindAsync([courierId], ct) ?? throw new DomainException("Kurye bulunamadı.");
            if (!courier.IsActive)
                throw new DomainException($"{courier.Name} pasif durumda.");
        }
        order.AssignCourier(courier, clock.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(OrderResponse.From(order));
    }

    private static async Task<Ok<CourierResponse>> CreateCourier(CourierRequest request, AppDbContext db, CancellationToken ct)
    {
        var courier = new Courier { Name = request.Name.Trim(), Phone = Clean(request.Phone), IsActive = request.IsActive };
        db.Couriers.Add(courier);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(new CourierResponse(courier.Id, courier.Name, courier.Phone, courier.IsActive));
    }

    private static async Task<Results<Ok<CourierResponse>, NotFound>> UpdateCourier(int id, CourierRequest request, AppDbContext db, CancellationToken ct)
    {
        var courier = await db.Couriers.FindAsync([id], ct);
        if (courier is null)
            return TypedResults.NotFound();
        courier.Name = request.Name.Trim();
        courier.Phone = Clean(request.Phone);
        courier.IsActive = request.IsActive;
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(new CourierResponse(courier.Id, courier.Name, courier.Phone, courier.IsActive));
    }

    private static Task<Order?> LoadOrderAsync(AppDbContext db, int id, CancellationToken ct) =>
        db.Orders.Include(o => o.Table).Include(o => o.Items).Include(o => o.Payments).AsSplitQuery().FirstOrDefaultAsync(o => o.Id == id, ct);

    private static async Task<CustomerResponse> ToResponseAsync(AppDbContext db, Customer c, CancellationToken ct)
    {
        var orders = await db.Orders.AsNoTracking()
            .Where(o => o.CustomerId == c.Id && o.Status != OrderStatus.Cancelled)
            .Include(o => o.Items)
            .ToListAsync(ct);
        return new CustomerResponse(c.Id, c.Phone, c.Name, c.Address, c.Directions, c.Note,
            orders.Count, orders.Sum(o => o.Total), orders.Count == 0 ? null : orders.Max(o => o.OpenedAt));
    }

    private static string ValidPhone(string phone)
    {
        var normalized = Customer.NormalizePhone(phone);
        if (normalized.Length < 7 || normalized.Length > 15)
            throw new DomainException("Geçerli bir telefon numarası girin.");
        return normalized;
    }

    private static void Apply(Customer c, CustomerRequest r)
    {
        c.Address = Clean(r.Address);
        c.Directions = Clean(r.Directions);
        c.Note = Clean(r.Note);
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
