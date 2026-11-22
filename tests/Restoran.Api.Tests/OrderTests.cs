using Restoran.Api.Domain;

namespace Restoran.Api.Tests;

public class OrderTests
{
    private static readonly DateTime Now = new(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Product Kebap = new() { Id = 1, Name = "Adana Kebap", Price = 380m };
    private static readonly Product Ayran = new() { Id = 2, Name = "Ayran", Price = 40m };

    [Fact]
    public void Total_ignores_cancelled_items()
    {
        var order = Order.Open(OrderChannel.Takeaway, null, null, Now);
        var ayran = order.AddItem(Ayran, 2, null);
        Assert.Equal(80m, order.Total);

        order.CancelItem(ayran.Id);

        Assert.Equal(0m, order.Total);
    }

    [Fact]
    public void Full_payment_closes_order()
    {
        var order = Order.Open(OrderChannel.Takeaway, null, null, Now);
        order.AddItem(Kebap, 1, null);

        order.AddPayment(200m, PaymentMethod.Cash, Now);
        Assert.Equal(OrderStatus.Open, order.Status);

        order.AddPayment(180m, PaymentMethod.Card, Now);
        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Equal(Now, order.ClosedAt);
    }

    [Fact]
    public void Overpayment_is_rejected()
    {
        var order = Order.Open(OrderChannel.Takeaway, null, null, Now);
        order.AddItem(Ayran, 1, null);

        Assert.Throws<DomainException>(() => order.AddPayment(50m, PaymentMethod.Cash, Now));
    }

    [Fact]
    public void Sold_out_product_cannot_be_added()
    {
        var order = Order.Open(OrderChannel.Takeaway, null, null, Now);
        var soldOut = new Product { Name = "Künefe", Price = 180m, IsAvailable = false };

        Assert.Throws<DomainException>(() => order.AddItem(soldOut, 1, null));
    }

    [Fact]
    public void Paid_order_cannot_be_changed()
    {
        var order = Order.Open(OrderChannel.Takeaway, null, null, Now);
        order.AddItem(Ayran, 1, null);
        order.AddPayment(40m, PaymentMethod.Cash, Now);

        Assert.Throws<DomainException>(() => order.AddItem(Ayran, 1, null));
        Assert.Throws<DomainException>(() => order.Cancel(Now));
    }

    [Fact]
    public void Dine_in_order_requires_table()
    {
        Assert.Throws<DomainException>(() => Order.Open(OrderChannel.DineIn, null, null, Now));
    }

    [Fact]
    public void Same_product_with_same_note_is_merged_into_one_line()
    {
        var order = Order.Open(OrderChannel.Takeaway, null, null, Now);
        order.AddItem(Ayran, 1, null);
        order.AddItem(Ayran, 2, " ");
        order.AddItem(Ayran, 1, "buzlu");

        Assert.Equal(2, order.Items.Count);
        Assert.Equal(3, order.Items[0].Quantity);
    }

    [Fact]
    public void Percent_discount_follows_added_items()
    {
        var order = Order.Open(OrderChannel.Takeaway, null, null, Now);
        order.AddItem(Kebap, 1, null);
        order.ApplyDiscount(DiscountKind.Percent, 10);
        Assert.Equal(342m, order.Total);

        order.AddItem(Kebap, 1, null);

        Assert.Equal(76m, order.DiscountAmount);
        Assert.Equal(684m, order.Total);
    }

    [Fact]
    public void Amount_discount_cannot_exceed_subtotal()
    {
        var order = Order.Open(OrderChannel.Takeaway, null, null, Now);
        order.AddItem(Ayran, 1, null);

        Assert.Throws<DomainException>(() => order.ApplyDiscount(DiscountKind.Amount, 50m));
    }

    [Fact]
    public void Complimentary_item_is_free_and_reported()
    {
        var order = Order.Open(OrderChannel.Takeaway, null, null, Now);
        var ayran = order.AddItem(Ayran, 2, null);

        order.SetComplimentary(ayran.Id, true);
        order.AddItem(Kebap, 1, null);

        Assert.Equal(380m, order.Total);
        Assert.Equal(80m, order.ComplimentaryAmount);
    }

    [Fact]
    public void Fully_complimentary_order_is_closed_without_payment()
    {
        var order = Order.Open(OrderChannel.Takeaway, null, null, Now);
        var ayran = order.AddItem(Ayran, 1, null);
        order.SetComplimentary(ayran.Id, true);

        Assert.Throws<DomainException>(() => order.AddPayment(1m, PaymentMethod.Cash, Now));
        order.CloseWithoutPayment(Now);

        Assert.Equal(OrderStatus.Paid, order.Status);
    }

    [Fact]
    public void Discount_cannot_push_total_below_paid_amount()
    {
        var order = Order.Open(OrderChannel.Takeaway, null, null, Now);
        order.AddItem(Kebap, 1, null);
        order.AddPayment(300m, PaymentMethod.Cash, Now);

        Assert.Throws<DomainException>(() => order.ApplyDiscount(DiscountKind.Percent, 50));
        Assert.Null(order.DiscountKind);
        Assert.Equal(380m, order.Total);
    }

    [Fact]
    public void Remove_one_decrements_then_cancels_line()
    {
        var order = Order.Open(OrderChannel.Takeaway, null, null, Now);
        order.AddItem(Ayran, 2, null);

        order.RemoveOneOf(Ayran.Id);
        Assert.Equal(1, order.Items[0].Quantity);

        order.RemoveOneOf(Ayran.Id);
        Assert.True(order.Items[0].IsCancelled);
        Assert.Throws<DomainException>(() => order.RemoveOneOf(Ayran.Id));
    }

    [Fact]
    public void Quantity_change_is_relative()
    {
        var order = Order.Open(OrderChannel.Takeaway, null, null, Now);
        var ayran = order.AddItem(Ayran, 1, null);

        order.ChangeItemQuantity(ayran.Id, +1);
        order.ChangeItemQuantity(ayran.Id, +1);

        Assert.Equal(3, ayran.Quantity);
        Assert.Throws<DomainException>(() => order.ChangeItemQuantity(ayran.Id, -3));
    }

    [Fact]
    public void Kitchen_changes_contain_only_unsent_difference()
    {
        var order = Order.Open(OrderChannel.Takeaway, null, null, Now);
        var ayran = order.AddItem(Ayran, 2, null);
        Assert.Equal(2, order.UnsentCount);

        order.MarkSentToKitchen();
        Assert.Empty(order.KitchenChanges);

        order.AddItem(Ayran, 1, null);
        Assert.Equal(1, ayran.KitchenDelta);

        order.MarkSentToKitchen();
        order.RemoveOneOf(Ayran.Id);
        Assert.Equal(-1, ayran.KitchenDelta);
        Assert.Equal(0, order.UnsentCount);
    }

    [Fact]
    public void Cancelled_order_reports_sent_items_as_kitchen_cancellations()
    {
        var order = Order.Open(OrderChannel.Takeaway, null, null, Now);
        var kebap = order.AddItem(Kebap, 2, null);
        order.MarkSentToKitchen();

        order.Cancel(Now);

        Assert.Equal(-2, kebap.KitchenDelta);
    }

    [Fact]
    public void Order_with_payment_cannot_be_cancelled()
    {
        var order = Order.Open(OrderChannel.Takeaway, null, null, Now);
        order.AddItem(Kebap, 1, null);
        order.AddPayment(100m, PaymentMethod.Cash, Now);

        Assert.Throws<DomainException>(() => order.Cancel(Now));
    }

    // --- Ürüne göre öde (hesap bölme). Birim testte kalemler kayıtlı değil, hepsinin Id'si 0 olduğundan tek kalemle denenir.

    [Fact]
    public void Paying_items_one_by_one_collects_equal_shares_and_closes_the_order()
    {
        var order = Order.Open(OrderChannel.Takeaway, null, null, Now);
        var kebap = order.AddItem(Kebap, 3, null);

        var first = order.PayItems([(kebap.Id, 1)], PaymentMethod.Cash, Now);
        Assert.Equal(380m, first.Amount);
        Assert.Equal(1, kebap.SettledQuantity);
        Assert.Equal(OrderStatus.Open, order.Status);

        order.PayItems([(kebap.Id, 1)], PaymentMethod.Card, Now);
        var last = order.PayItems([(kebap.Id, 1)], PaymentMethod.Cash, Now);

        Assert.Equal(380m, last.Amount);
        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Equal(0m, order.Remaining);
    }

    [Fact]
    public void Item_payment_follows_the_discount_and_never_leaves_a_cent_behind()
    {
        var order = Order.Open(OrderChannel.Takeaway, null, null, Now);
        var item = order.AddItem(new Product { Id = 9, Name = "Çay", Price = 100m }, 3, null);
        order.ApplyDiscount(DiscountKind.Amount, 10m); // toplam 290

        var a = order.PayItems([(item.Id, 1)], PaymentMethod.Cash, Now).Amount;
        var b = order.PayItems([(item.Id, 1)], PaymentMethod.Cash, Now).Amount;
        var c = order.PayItems([(item.Id, 1)], PaymentMethod.Cash, Now).Amount;

        Assert.Equal(96.67m, a);
        Assert.Equal(96.67m, b);
        Assert.Equal(96.66m, c); // son pay kuruş farkını kapatır
        Assert.Equal(290m, a + b + c);
        Assert.Equal(OrderStatus.Paid, order.Status);
    }

    [Fact]
    public void Item_payment_after_a_plain_partial_payment_shares_only_the_remainder()
    {
        var order = Order.Open(OrderChannel.Takeaway, null, null, Now);
        var item = order.AddItem(Kebap, 2, null); // 760
        order.AddPayment(160m, PaymentMethod.Cash, Now); // kalan 600

        var payment = order.PayItems([(item.Id, 1)], PaymentMethod.Cash, Now);

        Assert.Equal(300m, payment.Amount);
    }

    [Fact]
    public void Settled_items_cannot_be_cancelled_reduced_below_paid_or_made_complimentary()
    {
        var order = Order.Open(OrderChannel.Takeaway, null, null, Now);
        var item = order.AddItem(Kebap, 3, null);
        order.PayItems([(item.Id, 2)], PaymentMethod.Cash, Now); // 3 adetten 2'si ödendi

        Assert.Throws<DomainException>(() => order.CancelItem(item.Id));
        Assert.Throws<DomainException>(() => order.SetComplimentary(item.Id, true));
        Assert.Throws<DomainException>(() => order.ChangeItemQuantity(item.Id, -2)); // ödenmiş 2 adedin altına inemez

        order.ChangeItemQuantity(item.Id, -1); // ödenmemiş adedi azaltmak serbest (3 → 2, ikisi de ödenmiş)
        Assert.Equal(2, item.Quantity);
        order.ChangeItemQuantity(item.Id, 2); // artırmak da serbest
        Assert.Equal(4, item.Quantity);
    }

    [Fact]
    public void Invalid_item_selections_are_rejected_without_taking_money()
    {
        var order = Order.Open(OrderChannel.Takeaway, null, null, Now);
        var item = order.AddItem(Kebap, 2, null);

        Assert.Throws<DomainException>(() => order.PayItems([], PaymentMethod.Cash, Now));
        Assert.Throws<DomainException>(() => order.PayItems([(item.Id, 3)], PaymentMethod.Cash, Now));
        Assert.Throws<DomainException>(() => order.PayItems([(item.Id, 1)], PaymentMethod.Debt, Now)); // müşteri yok
        Assert.Empty(order.Payments);
        Assert.Equal(0, item.SettledQuantity);
    }
}
