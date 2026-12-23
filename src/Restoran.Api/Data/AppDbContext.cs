using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Restoran.Api.Domain;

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
