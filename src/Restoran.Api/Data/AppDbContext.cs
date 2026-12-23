using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Restoran.Api.Domain;
using Restoran.Api.Features.Stock;

namespace Restoran.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<OptionGroup> OptionGroups => Set<OptionGroup>();
    public DbSet<DiningTable> Tables => Set<DiningTable>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<AccountEntry> AccountEntries => Set<AccountEntry>();
    public DbSet<Setting> Settings => Set<Setting>();
    public DbSet<ExternalOrder> ExternalOrders => Set<ExternalOrder>();
    public DbSet<OrderAudit> OrderAudits => Set<OrderAudit>();
    public DbSet<CashSession> CashSessions => Set<CashSession>();
    public DbSet<CashMovement> CashMovements => Set<CashMovement>();
    public DbSet<Expense> Expenses => Set<Expense>();
    public DbSet<StaffActivity> StaffActivities => Set<StaffActivity>();
    public DbSet<StockItem> StockItems => Set<StockItem>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<KitchenTicket> KitchenTickets => Set<KitchenTicket>();
    public DbSet<RecipeLine> RecipeLines => Set<RecipeLine>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    /// <summary>
    /// Kapanmış adisyonda bir değişiklik kaydedilirken reçeteye göre stok tüketimi de aynı işlemde güncellenir
    /// (yeni adisyonun Id'si ilk kayıtta oluştuğu için iki aşamalı, tek transaction).
    /// </summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default)
    {
        var menuChanged = ChangeTracker.Entries().Any(e =>
            e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
            && e.Entity is Category or Product or OptionGroup or ProductOption);
        var touched = TouchedClosedOrders();
        if (touched.Count == 0)
        {
            var saved = await base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);
            if (menuChanged)
                Features.SiteMenu.MenuChangeSignal.Raise();
            return saved;
        }

        await using var transaction = Database.CurrentTransaction is null ? await Database.BeginTransactionAsync(ct) : null;
        var result = await base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);
        await StockConsumption.SyncAsync(this, touched, DateTime.UtcNow, ct);
        result += await base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);
        if (transaction is not null)
            await transaction.CommitAsync(ct);
        return result;
    }

    private List<Order> TouchedClosedOrders()
    {
        var changed = new HashSet<Order>();
        foreach (var entry in ChangeTracker.Entries<Order>())
            if (entry.State is EntityState.Added or EntityState.Modified)
                changed.Add(entry.Entity);
        foreach (var entry in ChangeTracker.Entries<OrderItem>())
            if (entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
                && Orders.Local.FirstOrDefault(o => o.Id == entry.Entity.OrderId) is { } owner)
                changed.Add(owner);
        return changed.Where(o => o.Status != OrderStatus.Open).ToList();
    }
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Courier> Couriers => Set<Courier>();
    public DbSet<TrendyolProductMap> TrendyolProductMaps => Set<TrendyolProductMap>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<string>().HaveMaxLength(200);
        builder.Properties<decimal>().HavePrecision(10, 2);
        builder.Properties<Enum>().HaveConversion<string>();

        // Tüm zamanlar UTC saklanır; SQLite tür bilgisini tutmadığı için okurken UTC olarak işaretlenir.
        builder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        builder.Properties<DateTime?>().HaveConversion<UtcDateTimeConverter>();
    }

    private class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
        toDb => toDb.ToUniversalTime(),
        fromDb => DateTime.SpecifyKind(fromDb, DateTimeKind.Utc));

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Category>(e =>
        {
            e.HasIndex(c => c.Name).IsUnique();
            e.HasMany(c => c.Products).WithOne(p => p.Category).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<DiningTable>(e =>
        {
            e.ToTable("Tables");
            e.HasIndex(t => t.Name).IsUnique();
        });

        model.Entity<Order>(e =>
        {
            e.HasOne(o => o.Table).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(o => o.CustomerId);
            e.Property(o => o.DeliveryAddress).HasMaxLength(620);
            e.HasMany(o => o.Items).WithOne().HasForeignKey(i => i.OrderId);
            e.HasMany(o => o.Payments).WithOne().HasForeignKey(p => p.OrderId);
            e.Ignore(o => o.KitchenChanges); // hesaplanan liste, tablo ilişkisi değil
            e.HasIndex(o => o.Status);

            // Bir masada aynı anda tek açık adisyon olabilir (iki tablet aynı anda açmaya çalışırsa da).
            e.HasIndex(o => o.TableId).IsUnique().HasFilter($"\"Status\" = '{nameof(OrderStatus.Open)}'");
            e.HasIndex(o => o.ClosedAt);
            e.HasOne(o => o.External).WithOne().HasForeignKey<ExternalOrder>(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<ExternalOrder>(e => e.HasIndex(x => new { x.Source, x.PackageId }).IsUnique());
        model.Entity<TrendyolProductMap>(e =>
        {
            e.HasIndex(m => m.ProductId).IsUnique();
            e.HasOne<Product>().WithMany().HasForeignKey(m => m.ProductId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<Product>(e =>
            e.HasMany(p => p.OptionGroups).WithOne().HasForeignKey(g => g.ProductId).OnDelete(DeleteBehavior.Cascade));

        model.Entity<OptionGroup>(e =>
            e.HasMany(g => g.Options).WithOne().HasForeignKey(o => o.OptionGroupId).OnDelete(DeleteBehavior.Cascade));

        model.Entity<OrderItem>(e =>
        {
            e.HasOne<Product>().WithMany().HasForeignKey(i => i.ProductId).OnDelete(DeleteBehavior.SetNull);
        });

        model.Entity<Payment>(e =>
        {
            e.HasIndex(p => p.PaidAt);
            e.HasOne<Account>().WithMany().HasForeignKey(p => p.AccountId).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<User>(e => e.HasIndex(u => u.Name).IsUnique());

        model.Entity<Account>(e =>
        {
            e.HasIndex(a => new { a.Kind, a.Name }).IsUnique();
            e.HasMany(a => a.Entries).WithOne().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<AccountEntry>(e => e.HasIndex(x => x.Date));
        model.Entity<CashSession>(e =>
        {
            e.HasIndex(x => x.OpenedAt);
            e.HasMany(x => x.Movements).WithOne().HasForeignKey(m => m.CashSessionId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.OpeningNote).HasMaxLength(300);
            e.Property(x => x.ClosingNote).HasMaxLength(300);
        });
        model.Entity<Customer>(e =>
        {
            e.HasIndex(x => x.Phone).IsUnique();
            e.Property(x => x.Phone).HasMaxLength(20);
            e.Property(x => x.Address).HasMaxLength(300);
            e.Property(x => x.Directions).HasMaxLength(300);
            e.Property(x => x.Note).HasMaxLength(300);
        });
        model.Entity<Courier>(e => e.Property(x => x.Phone).HasMaxLength(30));
        model.Entity<Reservation>(e =>
        {
            e.HasIndex(x => x.At);
            e.HasOne(x => x.Table).WithMany().HasForeignKey(x => x.TableId).OnDelete(DeleteBehavior.SetNull);
            e.Property(x => x.Phone).HasMaxLength(30);
            e.Property(x => x.Note).HasMaxLength(300);
        });
        model.Entity<KitchenTicket>(e =>
        {
            e.HasIndex(x => x.ReadyAt);
            e.HasIndex(x => x.OrderId);
            e.Property(x => x.Note).HasMaxLength(500);
            e.HasMany(x => x.Lines).WithOne().HasForeignKey(l => l.KitchenTicketId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<KitchenTicketLine>(e =>
        {
            e.Property(x => x.Options).HasMaxLength(500);
            e.Property(x => x.Note).HasMaxLength(500);
        });
        model.Entity<StockItem>(e =>
        {
            e.Property(x => x.Unit).HasMaxLength(20);
            e.Property(x => x.Quantity).HasPrecision(14, 3);
            e.Property(x => x.MinQuantity).HasPrecision(14, 3);
        });
        model.Entity<RecipeLine>(e =>
        {
            e.HasIndex(x => new { x.ProductId, x.StockItemId }).IsUnique();
            e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.StockItem).WithMany().HasForeignKey(x => x.StockItemId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Quantity).HasPrecision(14, 4);
        });
        model.Entity<StockMovement>(e =>
        {
            e.HasIndex(x => new { x.StockItemId, x.At });
            e.HasIndex(x => x.OrderId);
            e.HasOne<StockItem>().WithMany().HasForeignKey(x => x.StockItemId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Quantity).HasPrecision(14, 3);
        });
        model.Entity<StaffActivity>(e => { e.HasIndex(x => x.At); e.HasIndex(x => x.OrderId); });
        model.Entity<CashMovement>(e => e.Property(x => x.Reason).HasMaxLength(200));
        model.Entity<Expense>(e =>
        {
            e.HasIndex(x => x.Date);
            e.Property(x => x.Description).HasMaxLength(300);
        });
        model.Entity<OrderAudit>(e =>
        {
            e.HasIndex(x => x.OrderId);
            e.HasIndex(x => x.At);
            e.Property(x => x.Detail).HasMaxLength(300);
            e.Property(x => x.Reason).HasMaxLength(300);
        });

        model.Entity<Setting>(e => e.HasKey(s => s.Key));
    }
}
