using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;
using Restoran.Api.Features.Printing;

namespace Restoran.Api.Features.Orders;

public record CorrectionRequest([Required, MinLength(3), MaxLength(300)] string Reason);

public record ChangePaymentMethodRequest(PaymentMethod Method, [Required, MinLength(3), MaxLength(300)] string Reason);

public record OrderAuditResponse(int Id, AuditAction Action, string Detail, string Reason, DateTime At, string? User);

/// <summary>
/// Kapanmış satışların düzeltilmesi (yalnızca kasa ve yönetici): ödeme silme, ödeme türünü değiştirme,
/// adisyonu yeniden açma ve iade ile iptal. Her işlem gerekçesiyle birlikte işlem geçmişine yazılır.
/// </summary>
public static class OrderCorrectionEndpoints
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public static void MapOrderCorrectionEndpoints(this IEndpointRouteBuilder api)
    {
        var orders = api.MapGroup("/orders").WithTags("Siparişler").RequireAuthorization(Policies.Cashier);
        orders.MapPost("/{id:int}/payments/{paymentId:int}/remove", RemovePayment);
        orders.MapPost("/{id:int}/payments/{paymentId:int}/method", ChangePaymentMethod);
        orders.MapPost("/{id:int}/reopen", Reopen);
        orders.MapPost("/{id:int}/refund-cancel", CancelWithRefund);
        orders.MapGet("/{id:int}/audit", GetAudit);
    }

    private static Task<Results<Ok<OrderResponse>, NotFound>> RemovePayment(
        int id, int paymentId, CorrectionRequest request, AppDbContext db, ClaimsPrincipal user, TimeProvider clock, CancellationToken ct) =>
        CorrectAsync(db, id, user, clock, request.Reason, ct, async order =>
        {
            var wasPaid = order.Status == OrderStatus.Paid;
            if (wasPaid)
                await EnsureTableIsFreeAsync(db, order, ct);
            var payment = order.RemovePayment(paymentId);
            await ReverseDebtAsync(db, order, [payment], ct);
            var detail = $"{Label(payment.Method)} {Money(payment.Amount)} ödeme silindi";
            return (AuditAction.PaymentRemoved, wasPaid ? detail + "; adisyon yeniden açıldı" : detail);
        });

    private static Task<Results<Ok<OrderResponse>, NotFound>> ChangePaymentMethod(
        int id, int paymentId, ChangePaymentMethodRequest request, AppDbContext db, ClaimsPrincipal user, TimeProvider clock, CancellationToken ct) =>
        CorrectAsync(db, id, user, clock, request.Reason, ct, order =>
        {
            var previous = order.Payments.FirstOrDefault(p => p.Id == paymentId)?.Method;
            var payment = order.ChangePaymentMethod(paymentId, request.Method);
            return Task.FromResult((AuditAction.PaymentMethodChanged,
                $"{Money(payment.Amount)} ödemenin türü {Label(previous ?? payment.Method)} → {Label(payment.Method)} olarak değiştirildi"));
        });

    private static Task<Results<Ok<OrderResponse>, NotFound>> Reopen(
        int id, CorrectionRequest request, AppDbContext db, ClaimsPrincipal user, TimeProvider clock, CancellationToken ct) =>
        CorrectAsync(db, id, user, clock, request.Reason, ct, async order =>
        {
            await EnsureTableIsFreeAsync(db, order, ct);
            order.Reopen();
            return (AuditAction.Reopened, $"Adisyon yeniden açıldı (toplam {Money(order.Total)}, alınan {Money(order.PaidAmount)})");
        });

    private static Task<Results<Ok<OrderResponse>, NotFound>> CancelWithRefund(
        int id, CorrectionRequest request, AppDbContext db, ClaimsPrincipal user, TimeProvider clock, CancellationToken ct) =>
        CorrectAsync(db, id, user, clock, request.Reason, ct, async order =>
        {
            var total = order.Total;
            var refunded = order.CancelWithRefund(clock.GetUtcNow().UtcDateTime);
            await ReverseDebtAsync(db, order, refunded, ct);
            var detail = refunded.Count == 0
                ? $"Sipariş iptal edildi ({Money(total)})"
                : $"Sipariş iptal edildi, iade: " + string.Join(", ", refunded.Select(p => $"{Label(p.Method)} {Money(p.Amount)}"));
            return (AuditAction.CancelledWithRefund, detail);
        });

    private static async Task<Ok<List<OrderAuditResponse>>> GetAudit(int id, AppDbContext db, CancellationToken ct)
    {
        var entries = await db.OrderAudits
            .AsNoTracking()
            .Where(a => a.OrderId == id)
            .OrderByDescending(a => a.At)
            .Select(a => new OrderAuditResponse(a.Id, a.Action, a.Detail, a.Reason, a.At, a.User))
            .ToListAsync(ct);
        return TypedResults.Ok(entries);
    }

    /// <summary>Siparişi yükler, düzeltmeyi uygular, işlem geçmişine yazar ve hepsini tek seferde kaydeder.</summary>
    private static async Task<Results<Ok<OrderResponse>, NotFound>> CorrectAsync(
        AppDbContext db, int id, ClaimsPrincipal user, TimeProvider clock, string reason, CancellationToken ct,
        Func<Order, Task<(AuditAction Action, string Detail)>> change)
    {
        var order = await db.Orders
            .Include(o => o.Table)
            .Include(o => o.Items)
            .Include(o => o.Payments)
            .Include(o => o.External)
            .AsSplitQuery()
            .FirstOrDefaultAsync(o => o.Id == id, ct);
        if (order is null)
            return TypedResults.NotFound();

        reason = reason.Trim();
        if (reason.Length < 3)
            throw new DomainException("Lütfen kısa bir gerekçe yazın (en az 3 harf).");

        var (action, detail) = await change(order);
        await KitchenSettings.ApplyAsync(db, order, ct);
        db.OrderAudits.Add(new OrderAudit
        {
            OrderId = order.Id,
            Action = action,
            Detail = detail,
            Reason = reason,
            At = clock.GetUtcNow().UtcDateTime,
            User = user.Identity?.Name,
        });
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(OrderResponse.From(order));
    }

    /// <summary>Masa siparişi yeniden açılırken masada başka açık adisyon olmamalı.</summary>
    private static async Task EnsureTableIsFreeAsync(AppDbContext db, Order order, CancellationToken ct)
    {
        if (order.TableId is not int tableId)
            return;
        var other = await db.Orders.AnyAsync(o => o.TableId == tableId && o.Status == OrderStatus.Open && o.Id != order.Id, ct);
        if (other)
            throw new DomainException($"{order.Table?.Name ?? "Masa"} şu an başka bir adisyonla dolu. Önce o adisyonu kapatın ya da başka masaya taşıyın.");
    }

    /// <summary>Silinen veresiye ödemelerinin müşterinin cari hesabına yazılmış borcu da kaldırılır.</summary>
    private static async Task ReverseDebtAsync(AppDbContext db, Order order, IEnumerable<Payment> payments, CancellationToken ct)
    {
        foreach (var payment in payments.Where(p => p.Method == PaymentMethod.Debt && p.AccountId is not null))
        {
            var entry = await db.AccountEntries
                .Where(e => e.OrderId == order.Id && e.AccountId == payment.AccountId && e.Kind == EntryKind.Charge && e.Amount == payment.Amount)
                .OrderByDescending(e => e.Id)
                .FirstOrDefaultAsync(ct);
            if (entry is not null)
                db.AccountEntries.Remove(entry);
        }
    }

    private static string Money(decimal amount) => amount.ToString("N2", Turkish) + " ₺";

    private static string Label(PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => "Nakit",
        PaymentMethod.Card => "Kredi kartı",
        PaymentMethod.Iban => "IBAN",
        PaymentMethod.Debt => "Veresiye",
        PaymentMethod.Online => "Online",
        _ => method.ToString(),
    };
}
