namespace Restoran.Api.Domain;

public enum OrderChannel { DineIn, Takeaway, Trendyol }

public enum OrderStatus { Open, Paid, Cancelled }

/// <summary>Debt: borca yaz (veresiye) — tutar müşterinin cari hesabına geçer. Online: platformda (Trendyol) önceden ödenmiş.</summary>
public enum PaymentMethod { Cash, Card, Iban, Debt, Online }

public enum DiscountKind { Percent, Amount }

/// <summary>
/// Bir masanın ya da paket siparişin adisyonu. Kalem ekleme, ikram, indirim, iptal
/// ve ödeme kuralları burada tutulur; endpoint'ler sadece bu metotları çağırır.
/// </summary>
public class Order
{
    private readonly List<OrderItem> _items = [];
    private readonly List<Payment> _payments = [];

    private Order() { }

    public int Id { get; private set; }
    public OrderChannel Channel { get; private set; }
    public int? TableId { get; private set; }
    public DiningTable? Table { get; private set; }
    public OrderStatus Status { get; private set; } = OrderStatus.Open;
    public string? Note { get; private set; }
    public DateTime OpenedAt { get; private set; }
    public DateTime? ClosedAt { get; private set; }

    /// <summary>Yüzde indirim ürün eklendikçe yeniden hesaplanır; tutar indirimi sabittir.</summary>
    public DiscountKind? DiscountKind { get; private set; }
    public decimal DiscountValue { get; private set; }

    /// <summary>Trendyol gibi dış platformdan geldiyse platform bilgileri.</summary>
    public ExternalOrder? External { get; private set; }

    public IReadOnlyList<OrderItem> Items => _items;
    public IReadOnlyList<Payment> Payments => _payments;

    /// <summary>İkram ve iptaller hariç ürün toplamı (indirim öncesi).</summary>
    public decimal Subtotal => _items.Sum(i => i.LineTotal);

    public decimal ComplimentaryAmount => _items
        .Where(i => i.IsComplimentary && !i.IsCancelled)
        .Sum(i => i.UnitPrice * i.Quantity);

    public decimal DiscountAmount => DiscountKind switch
    {
        Domain.DiscountKind.Percent => Math.Round(Subtotal * DiscountValue / 100, 2),
        Domain.DiscountKind.Amount => Math.Min(DiscountValue, Subtotal),
        _ => 0,
    };

    public decimal Total => Subtotal - DiscountAmount;
    public decimal PaidAmount => _payments.Sum(p => p.Amount);
    public decimal Remaining => Total - PaidAmount;

    /// <summary>Mutfağa gidecek değişiklikler (yeni eklenenler ve gönderildikten sonra iptal edilenler).</summary>
    public IReadOnlyList<OrderItem> KitchenChanges => _items.Where(i => i.KitchenDelta != 0).ToList();

    /// <summary>Mutfağa gönderilmemiş yeni ürün adedi.</summary>
    public int UnsentCount => _items.Sum(i => Math.Max(0, i.KitchenDelta));

    public static Order Open(OrderChannel channel, int? tableId, string? note, DateTime now)
    {
        if (channel == OrderChannel.DineIn && tableId is null)
            throw new DomainException("Masa siparişi için masa seçilmelidir.");
        if (channel != OrderChannel.DineIn && tableId is not null)
            throw new DomainException("Sadece masa siparişine masa atanabilir.");

        return new Order { Channel = channel, TableId = tableId, Note = note, OpenedAt = now };
    }

    /// <summary>Dış platform siparişi: platform bilgisi eklenir.</summary>
    public void AttachExternal(ExternalOrder external) => External = external;

    /// <summary>
    /// Dış platformdan gelen satırı olduğu gibi ekler (ürün adı ve fiyatı platformdan; menüdeki ürünle eşleşmişse ProductId dolar).
    /// Aynı ad, seçenek, not ve fiyat varsa adet artırılır.
    /// </summary>
    public OrderItem AddExternalItem(string name, int quantity, decimal unitPrice, string? options, string? note, int? productId)
    {
        EnsureOpen();
        if (quantity < 1)
            throw new DomainException("Adet en az 1 olmalıdır.");

        note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        options = string.IsNullOrWhiteSpace(options) ? null : options.Trim();
        var existing = _items.FirstOrDefault(i =>
            i.ProductName == name && i.Options == options && i.Note == note && i.UnitPrice == unitPrice && !i.IsCancelled);
        if (existing is not null)
        {
            existing.ChangeQuantity(existing.Quantity + quantity);
            return existing;
        }

        var item = new OrderItem(name, quantity, unitPrice, options, note, productId);
        _items.Add(item);
        return item;
    }

    /// <summary>
    /// Aynı ürün aynı not, aynı seçenekler ve aynı fiyatla zaten varsa adedi artırılır, yoksa yeni satır açılır.
    /// Seçeneklerin fiyat farkı birim fiyata eklenir (ör. Yarım porsiyon −40 ₺).
    /// </summary>
    public OrderItem AddItem(Product product, int quantity, string? note, IReadOnlyList<ChosenOption>? options = null)
    {
        EnsureOpen();
        if (!product.IsAvailable)
            throw new DomainException($"{product.Name} şu an tükendi.");
        if (quantity < 1)
            throw new DomainException("Adet en az 1 olmalıdır.");

        note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        options ??= [];
        var unitPrice = Math.Max(0, product.Price + options.Sum(o => o.PriceDelta));
        var optionsText = options.Count == 0 ? null : string.Join(", ", options.Select(o => o.Name));

        var existing = _items.FirstOrDefault(i =>
            i.ProductId == product.Id && i.Note == note && i.Options == optionsText && i.UnitPrice == unitPrice
            && !i.IsCancelled && !i.IsComplimentary);

        if (existing is not null)
        {
            existing.ChangeQuantity(existing.Quantity + quantity);
            return existing;
        }

        var item = new OrderItem(product, quantity, note, unitPrice, optionsText);
        _items.Add(item);
        return item;
    }

    /// <summary>Adedi verilen fark kadar değiştirir (+1 / -1). Fark kullanılır ki hızlı dokunuşlar birbirini ezmesin.</summary>
    public void ChangeItemQuantity(int itemId, int change)
    {
        EnsureOpen();
        var item = FindActiveItem(itemId);
        var previous = item.Quantity;
        if (previous + change < 1)
            throw new DomainException("Adet en az 1 olmalıdır. Ürünü kaldırmak için iptal edin.");
        if (previous + change < item.SettledQuantity)
            throw new DomainException($"{item.ProductName}: {item.SettledQuantity} adedi ödenmiş, daha aza düşürülemez.");

        ChangeKeepingPaidAmount(() => item.ChangeQuantity(previous + change), () => item.ChangeQuantity(previous));
    }

    /// <summary>
    /// Menüdeki "−" butonu: ürünün en son eklenen satırından bir adet düşer,
    /// satırda tek adet kaldıysa satır iptal edilir.
    /// </summary>
    public void RemoveOneOf(int productId)
    {
        EnsureOpen();
        var candidates = _items.Where(i => i.ProductId == productId && !i.IsCancelled).ToList();
        if (candidates.Count == 0)
            throw new DomainException("Bu ürün adisyonda yok.");
        // Ödenmiş adetler çıkarılamaz: önce henüz ödenmemiş bir satır aranır.
        var item = candidates.LastOrDefault(i => !i.IsComplimentary && i.UnsettledQuantity > 0)
            ?? candidates.LastOrDefault(i => i.UnsettledQuantity > 0)
            ?? throw new DomainException("Bu ürünün tamamı ödenmiş, çıkarılamaz.");

        if (item.Quantity > 1)
            ChangeItemQuantity(item.Id, -1);
        else
            ChangeKeepingPaidAmount(item.Cancel, item.Restore);
    }

    public void SetItemNote(int itemId, string? note)
    {
        EnsureOpen();
        FindActiveItem(itemId).SetNote(string.IsNullOrWhiteSpace(note) ? null : note.Trim());
    }

    public void CancelItem(int itemId)
    {
        EnsureOpen();
        var item = FindActiveItem(itemId);
        if (item.SettledQuantity > 0)
            throw new DomainException($"{item.ProductName}: ödenmiş ürün iptal edilemez.");
        ChangeKeepingPaidAmount(item.Cancel, item.Restore);
    }

    public void SetComplimentary(int itemId, bool isComplimentary)
    {
        EnsureOpen();
        var item = FindActiveItem(itemId);
        if (item.SettledQuantity > 0)
            throw new DomainException($"{item.ProductName}: ödenmiş ürünün ikram durumu değiştirilemez.");
        var previous = item.IsComplimentary;
        ChangeKeepingPaidAmount(() => item.SetComplimentary(isComplimentary), () => item.SetComplimentary(previous));
    }

    public void ApplyDiscount(DiscountKind kind, decimal value)
    {
        EnsureOpen();
        if (value < 0)
            throw new DomainException("İndirim negatif olamaz.");
        if (kind == Domain.DiscountKind.Percent && value > 100)
            throw new DomainException("İndirim yüzdesi 100'den büyük olamaz.");
        if (kind == Domain.DiscountKind.Amount && value > Subtotal)
            throw new DomainException("İndirim, adisyon tutarından büyük olamaz.");

        var previousKind = DiscountKind;
        var previousValue = DiscountValue;
        ChangeKeepingPaidAmount(
            () => SetDiscount(value == 0 ? null : kind, value),
            () => SetDiscount(previousKind, previousValue));
    }

    private void SetDiscount(DiscountKind? kind, decimal value)
    {
        DiscountKind = kind;
        DiscountValue = kind is null ? 0 : value;
    }

    public void RemoveDiscount() => ApplyDiscount(Domain.DiscountKind.Amount, 0);

    /// <summary>Paket siparişin müşterisi (bilgiler kopyalanır; müşteri kaydı sonradan değişse de fiş aynı kalır).</summary>
    public int? CustomerId { get; private set; }
    public string? CustomerName { get; private set; }
    public string? CustomerPhone { get; private set; }
    public string? DeliveryAddress { get; private set; }
    public int? CourierId { get; private set; }
    public string? CourierName { get; private set; }

    /// <summary>Kurye siparişi aldığında (yola çıktı).</summary>
    public DateTime? DispatchedAt { get; private set; }

    public void SetCustomer(Customer customer)
    {
        if (Channel != OrderChannel.Takeaway)
            throw new DomainException("Müşteri yalnızca paket siparişe eklenir.");
        if (Status == OrderStatus.Cancelled)
            throw new DomainException("İptal edilmiş siparişe müşteri eklenemez.");
        CustomerId = customer.Id;
        CustomerName = customer.Name;
        CustomerPhone = customer.Phone;
        DeliveryAddress = string.IsNullOrWhiteSpace(customer.FullAddress) ? null : customer.FullAddress;
    }

    /// <summary>Kurye atanınca sipariş "yolda" sayılır; kurye kaldırılırsa geri alınır.</summary>
    public void AssignCourier(Courier? courier, DateTime now)
    {
        if (Channel != OrderChannel.Takeaway)
            throw new DomainException("Kurye yalnızca paket siparişe atanır.");
        if (Status == OrderStatus.Cancelled)
            throw new DomainException("İptal edilmiş siparişe kurye atanamaz.");
        CourierId = courier?.Id;
        CourierName = courier?.Name;
        DispatchedAt = courier is null ? null : now;
    }

    public void MoveToTable(int tableId)
    {
        EnsureOpen();
        if (Channel != OrderChannel.DineIn)
            throw new DomainException("Sadece masa siparişi taşınabilir.");

        TableId = tableId;
    }

    public Payment AddPayment(decimal amount, PaymentMethod method, DateTime now, int? accountId = null, string? takenBy = null)
    {
        EnsureOpen();
        if (method == PaymentMethod.Debt && accountId is null)
            throw new DomainException("Borca yazmak için müşteri seçilmelidir.");
        if (method != PaymentMethod.Debt && accountId is not null)
            throw new DomainException("Müşteri sadece borca yazarken seçilir.");
        if (Remaining <= 0)
            throw new DomainException("Bu adisyonda ödenecek tutar yok.");
        if (amount <= 0)
            throw new DomainException("Ödeme tutarı sıfırdan büyük olmalıdır.");
        if (amount > Remaining)
            throw new DomainException($"Ödeme, kalan tutardan ({Remaining:0.00} ₺) fazla olamaz.");

        var payment = new Payment(amount, method, now, accountId, takenBy);
        _payments.Add(payment);

        if (Remaining == 0)
            MarkPaid(now);

        return payment;
    }

    /// <summary>
    /// Seçilen ürünlerin (kalem + adet) hesabını ayrı öder. Tutar sunucuda hesaplanır: kalan tutar,
    /// henüz ödenmemiş ürünlerin değerine oranla paylaştırılır; böylece indirim ve önceden alınmış kısmi
    /// ödemelerle tutarlı kalır. Son ürünler seçilince tutarın tamamı (kuruş farkı kalmadan) alınır.
    /// </summary>
    public Payment PayItems(IEnumerable<(int ItemId, int Quantity)> selection, PaymentMethod method, DateTime now,
        int? accountId = null, string? takenBy = null)
    {
        EnsureOpen();
        var wanted = selection
            .GroupBy(s => s.ItemId)
            .Select(g => (Item: FindActiveItem(g.Key), Quantity: g.Sum(x => x.Quantity)))
            .ToList();
        if (wanted.Count == 0)
            throw new DomainException("Ödenecek ürün seçilmedi.");

        foreach (var (item, quantity) in wanted)
        {
            if (quantity < 1)
                throw new DomainException("Adet en az 1 olmalıdır.");
            if (item.IsComplimentary)
                throw new DomainException($"{item.ProductName} ikram, ödenmez.");
            if (quantity > item.UnsettledQuantity)
                throw new DomainException($"{item.ProductName}: ödenmemiş {item.UnsettledQuantity} adet var, {quantity} seçilemez.");
        }

        var amount = AmountForItems(wanted.Select(w => (w.Item.Id, w.Quantity)));
        var payment = AddPayment(amount, method, now, accountId, takenBy);
        foreach (var (item, quantity) in wanted)
            item.Settle(quantity);
        return payment;
    }

    /// <summary>Seçilen ürünler için alınacak tutar (arayüzdeki önizleme de aynı kuralı kullanır).</summary>
    public decimal AmountForItems(IEnumerable<(int ItemId, int Quantity)> selection)
    {
        var unsettledValue = _items.Where(i => !i.IsCancelled && !i.IsComplimentary).Sum(i => i.UnitPrice * i.UnsettledQuantity);
        if (unsettledValue <= 0 || Remaining <= 0)
            throw new DomainException("Bu adisyonda ödenecek ürün yok.");

        var selectedValue = selection.Sum(s => FindActiveItem(s.ItemId).UnitPrice * s.Quantity);
        if (selectedValue >= unsettledValue)
            return Remaining;

        var amount = Math.Min(Remaining, Math.Round(Remaining * selectedValue / unsettledValue, 2, MidpointRounding.AwayFromZero));
        if (amount <= 0)
            throw new DomainException("Seçilen ürünlerin tutarı sıfır.");
        return amount;
    }

    /// <summary>Tamamı ikram edilmiş ya da %100 indirimli adisyonu ödemesiz kapatır.</summary>
    public void CloseWithoutPayment(DateTime now)
    {
        EnsureOpen();
        if (_items.All(i => i.IsCancelled))
            throw new DomainException("Adisyonda ürün yok; kapatmak yerine iptal edin.");
        if (Remaining != 0)
            throw new DomainException("Kalan tutar ödenmeden adisyon kapatılamaz.");

        MarkPaid(now);
    }

    private void MarkPaid(DateTime now)
    {
        Status = OrderStatus.Paid;
        ClosedAt = now;
    }

    public void Cancel(DateTime now)
    {
        EnsureOpen();
        if (_payments.Count > 0)
            throw new DomainException("Ödeme alınmış sipariş iptal edilemez.");

        // Kalemler de iptal sayılır: mutfağa gönderilmiş olanlar için İPTAL fişi çıkabilsin.
        foreach (var item in _items)
            item.Cancel();

        Status = OrderStatus.Cancelled;
        ClosedAt = now;
    }

    /* ------------------------------------------------------------------
     * Düzeltmeler (kasa/yönetici): yanlış alınan ödeme, yanlış kapatılan adisyon, iade.
     * Endpoint her birini gerekçesiyle işlem geçmişine (OrderAudit) yazar.
     * ------------------------------------------------------------------ */

    /// <summary>
    /// Ödemeyi siler. Adisyon kapanmışsa yeniden açılır (kalan tutar tekrar tahsil edilir).
    /// "Ürüne göre öde" işaretleri sıfırlanır: ödeme hangi ürünlere ait olduğunu saklamadığı için
    /// kalan ödemelerin hangi ürünleri karşıladığı bilinemez; tutarlar yine doğru kalır.
    /// </summary>
    public Payment RemovePayment(int paymentId)
    {
        EnsureEditableAfterClose();
        var payment = FindPayment(paymentId);
        _payments.Remove(payment);
        foreach (var item in _items)
            item.Unsettle();
        if (Status == OrderStatus.Paid)
            Reopen();
        return payment;
    }

    /// <summary>Yanlış seçilen ödeme türünü düzeltir (nakit ↔ kart ↔ IBAN). Veresiye için ödemeyi silip yeniden alın.</summary>
    public Payment ChangePaymentMethod(int paymentId, PaymentMethod method)
    {
        EnsureEditableAfterClose();
        var payment = FindPayment(paymentId);
        if (method is PaymentMethod.Debt or PaymentMethod.Online || payment.Method is PaymentMethod.Debt or PaymentMethod.Online)
            throw new DomainException("Veresiye ve online ödemelerin türü değiştirilemez. Ödemeyi silip yeniden alın.");
        if (payment.Method == method)
            throw new DomainException("Ödeme zaten bu türde.");
        payment.ChangeMethod(method);
        return payment;
    }

    /// <summary>Kapanmış adisyonu tekrar açar: ürün eklenebilir, ödeme alınabilir. Ödemeler yerinde kalır.</summary>
    public void Reopen()
    {
        if (Status != OrderStatus.Paid)
            throw new DomainException("Sadece kapanmış (ödenmiş) adisyon yeniden açılabilir.");
        EnsureNotExternal();
        Status = OrderStatus.Open;
        ClosedAt = null;
    }

    /// <summary>
    /// Siparişi iptal eder; alınmış ödemeler silinir (iade). Ödenmiş siparişin mutfağa yeniden
    /// bildirilmesi gerekmez, bu yüzden İPTAL fişi çıkmaz.
    /// </summary>
    public IReadOnlyList<Payment> CancelWithRefund(DateTime now)
    {
        if (Status == OrderStatus.Cancelled)
            throw new DomainException("Sipariş zaten iptal edilmiş.");
        EnsureNotExternal();

        var wasPaid = Status == OrderStatus.Paid;
        var refunded = _payments.ToList();
        _payments.Clear();
        foreach (var item in _items)
        {
            item.Unsettle();
            item.Cancel();
        }
        if (wasPaid)
            MarkSentToKitchen();

        Status = OrderStatus.Cancelled;
        ClosedAt = now;
        return refunded;
    }

    private Payment FindPayment(int paymentId) =>
        _payments.SingleOrDefault(p => p.Id == paymentId) ?? throw new DomainException("Ödeme bulunamadı.");

    private void EnsureEditableAfterClose()
    {
        if (Status == OrderStatus.Cancelled)
            throw new DomainException("İptal edilmiş siparişte değişiklik yapılamaz.");
        EnsureNotExternal();
    }

    /// <summary>Trendyol siparişlerinin ödemesi ve iadesi platform üzerinden yürür.</summary>
    private void EnsureNotExternal()
    {
        if (External is not null)
            throw new DomainException("Trendyol siparişleri burada düzeltilemez; iptal ve iade Trendyol üzerinden yapılır.");
    }

    /// <summary>
    /// Mutfak fişi basıldıktan sonra çağrılır. Ödenmiş ya da iptal edilmiş siparişte de çalışır:
    /// peşin ödenen paket siparişin de, iptal edilen masanın da mutfağa bildirilmesi gerekir.
    /// </summary>
    public void MarkSentToKitchen()
    {
        foreach (var item in _items)
            item.MarkSentToKitchen();
    }

    private OrderItem FindActiveItem(int itemId)
    {
        var item = _items.SingleOrDefault(i => i.Id == itemId)
            ?? throw new DomainException("Sipariş kalemi bulunamadı.");
        if (item.IsCancelled)
            throw new DomainException("Bu kalem zaten iptal edilmiş.");
        return item;
    }

    /// <summary>
    /// Değişikliği uygular; toplam, alınmış ödemenin altına düşerse geri alıp hata verir.
    /// </summary>
    /// <summary>
    /// Ürün taşıma: seçilen ürünlerin ödenmemiş adetlerini başka bir açık adisyona aktarır.
    /// Mutfağa gitmiş adetler yeni adisyonda da gitmiş sayılır; tekrar fiş basılmaz, iptal fişi de çıkmaz.
    /// </summary>
    public void TransferItemsTo(Order target, IReadOnlyList<(int ItemId, int Quantity)> lines)
    {
        EnsureOpen();
        target.EnsureOpen();
        if (ReferenceEquals(this, target) || (Id != 0 && Id == target.Id))
            throw new DomainException("Ürünler aynı adisyona taşınamaz.");
        if (lines.Count == 0)
            throw new DomainException("Taşınacak ürün seçilmedi.");
        if (lines.Select(l => l.ItemId).Distinct().Count() != lines.Count)
            throw new DomainException("Aynı ürün iki kez seçilmiş.");

        var moves = lines.Select(l =>
        {
            var item = FindActiveItem(l.ItemId);
            if (l.Quantity < 1 || l.Quantity > item.UnsettledQuantity)
                throw new DomainException($"{item.ProductName}: en fazla {item.UnsettledQuantity} adet taşınabilir.");
            return (Item: item, l.Quantity);
        }).ToList();

        var totalBefore = Total;
        var movedValue = moves.Sum(m => m.Item.IsComplimentary ? 0 : m.Item.UnitPrice * m.Quantity);
        if (totalBefore - movedValue < PaidAmount - 0.001m)
            throw new DomainException("Bu adisyondan ödeme alınmış; taşıma sonrası toplam alınan ödemenin altına düşer.");

        foreach (var (item, quantity) in moves)
        {
            var sent = Math.Min(quantity, item.SentQuantity);
            var copy = new OrderItem(item.ProductName, quantity, item.UnitPrice, item.Options, item.Note, item.ProductId);
            copy.SetComplimentary(item.IsComplimentary);
            copy.SetSent(sent);
            target._items.Add(copy);

            if (quantity == item.Quantity && item.SettledQuantity == 0)
                _items.Remove(item);
            else
            {
                item.ChangeQuantity(item.Quantity - quantity);
                item.SetSent(item.SentQuantity - sent);
            }
        }
    }

    /// <summary>Masa birleştirme: tüm ürünler hedef adisyona geçer. Ödeme alınmış adisyon birleştirilemez.</summary>
    public void MergeInto(Order target)
    {
        if (_payments.Count > 0)
            throw new DomainException("Bu adisyondan ödeme alınmış; birleştirmeden önce ödemeleri hedef adisyonda alın ya da ürünleri tek tek taşıyın.");
        var lines = _items.Where(i => !i.IsCancelled && i.UnsettledQuantity > 0).Select(i => (i.Id, i.UnsettledQuantity)).ToList();
        if (lines.Count == 0)
            throw new DomainException("Bu adisyonda taşınacak ürün yok.");
        TransferItemsTo(target, lines);
    }

    /// <summary>Adisyonda açık ürün ve ödeme kalmadıysa (her şey taşındıysa) silinebilir.</summary>
    public bool IsEmpty => _payments.Count == 0 && _items.All(i => i.IsCancelled && i.SentQuantity == 0);

    private void ChangeKeepingPaidAmount(Action change, Action undo)
    {
        change();
        if (Total < PaidAmount)
        {
            undo();
            throw new DomainException("Bu değişiklikle toplam, alınan ödemenin altına düşer.");
        }
    }

    private void EnsureOpen()
    {
        if (Status != OrderStatus.Open)
            throw new DomainException("Sipariş kapalı, değişiklik yapılamaz.");
    }
}

/// <summary>
/// Ürün adı ve fiyatı sipariş anında kopyalanır; menüde sonradan yapılan
/// fiyat değişikliği eski adisyonları etkilemez.
/// </summary>
public class OrderItem
{
    private OrderItem() { }

    internal OrderItem(string name, int quantity, decimal unitPrice, string? options, string? note, int? productId)
    {
        ProductId = productId;
        ProductName = name;
        UnitPrice = unitPrice;
        Quantity = quantity;
        Options = options;
        Note = note;
    }

    internal OrderItem(Product product, int quantity, string? note, decimal unitPrice, string? options)
    {
        ProductId = product.Id;
        ProductName = product.Name;
        UnitPrice = unitPrice;
        Quantity = quantity;
        Note = note;
        Options = options;
    }

    public int Id { get; private set; }
    public int OrderId { get; private set; }
    public int? ProductId { get; private set; }
    public string ProductName { get; private set; } = "";
    public decimal UnitPrice { get; private set; }
    public int Quantity { get; private set; }
    public string? Note { get; private set; }

    /// <summary>Seçilen seçeneklerin adları ("Yarım, Ekstra peynir"); sipariş anında kopyalanır.</summary>
    public string? Options { get; private set; }
    public bool IsCancelled { get; private set; }
    public bool IsComplimentary { get; private set; }

    /// <summary>Mutfağa fişle bildirilmiş adet.</summary>
    public int SentQuantity { get; private set; }

    /// <summary>"Ürüne göre öde" ile hesabı ayrı ödenmiş adet.</summary>
    public int SettledQuantity { get; private set; }

    /// <summary>Henüz ödenmemiş adet (iptal ve ikram dahil değil değerlendirilir, çağıran süzer).</summary>
    public int UnsettledQuantity => IsCancelled ? 0 : Quantity - SettledQuantity;

    /// <summary>Mutfağa henüz bildirilmemiş fark: artı ise yeni ürün, eksi ise iptal.</summary>
    public int KitchenDelta => (IsCancelled ? 0 : Quantity) - SentQuantity;

    /// <summary>Müşteriye yansıyan tutar: ikram ve iptal 0'dır.</summary>
    public decimal LineTotal => IsCancelled || IsComplimentary ? 0 : UnitPrice * Quantity;

    internal void ChangeQuantity(int quantity) => Quantity = quantity;
    internal void Settle(int quantity) => SettledQuantity += quantity;
    internal void Unsettle() => SettledQuantity = 0;
    internal void Cancel() => IsCancelled = true;
    internal void Restore() => IsCancelled = false;
    internal void SetComplimentary(bool value) => IsComplimentary = value;
    internal void SetNote(string? note) => Note = note;
    internal void MarkSentToKitchen() => SentQuantity = IsCancelled ? 0 : Quantity;
    internal void SetSent(int quantity) => SentQuantity = quantity;
}

public class Payment
{
    private Payment() { }

    internal Payment(decimal amount, PaymentMethod method, DateTime paidAt, int? accountId, string? takenBy)
    {
        Amount = amount;
        Method = method;
        PaidAt = paidAt;
        AccountId = accountId;
        TakenBy = takenBy;
    }

    public int Id { get; private set; }
    public int OrderId { get; private set; }
    public decimal Amount { get; private set; }
    public PaymentMethod Method { get; private set; }
    public DateTime PaidAt { get; private set; }

    /// <summary>Borca yazıldıysa müşterinin cari hesabı.</summary>
    public int? AccountId { get; private set; }

    /// <summary>Ödemeyi alan kullanıcının adı.</summary>
    public string? TakenBy { get; private set; }

    internal void ChangeMethod(PaymentMethod method) => Method = method;
}
