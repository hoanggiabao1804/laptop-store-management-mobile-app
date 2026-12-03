using System.Text.Json;
using LaptopStaff.Api.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace LaptopStaff.Api.Data;

public sealed class StoreDbContext(DbContextOptions<StoreDbContext> options) : DbContext(options)
{
    public DbSet<Store> Stores => Set<Store>();
    public DbSet<StaffUser> Users => Set<StaffUser>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Sku> Skus => Set<Sku>();
    public DbSet<StockLevel> StockLevels => Set<StockLevel>();
    public DbSet<SerialUnit> SerialUnits => Set<SerialUnit>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderLine> OrderLines => Set<OrderLine>();
    public DbSet<OrderLineSerial> OrderLineSerials => Set<OrderLineSerial>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<DiscountApprovalRequest> ApprovalRequests => Set<DiscountApprovalRequest>();
    public DbSet<Notification> Notifications => Set<Notification>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<StaffRole>().HaveConversion<UpperSnakeEnumConverter<StaffRole>>().HaveMaxLength(32);
        builder.Properties<OrderStatus>().HaveConversion<UpperSnakeEnumConverter<OrderStatus>>().HaveMaxLength(32);
        builder.Properties<PaymentStatus>().HaveConversion<UpperSnakeEnumConverter<PaymentStatus>>().HaveMaxLength(32);
        builder.Properties<PaymentMethod>().HaveConversion<UpperSnakeEnumConverter<PaymentMethod>>().HaveMaxLength(32);
        builder.Properties<PaymentRecordStatus>().HaveConversion<UpperSnakeEnumConverter<PaymentRecordStatus>>().HaveMaxLength(32);
        builder.Properties<SerialStatus>().HaveConversion<UpperSnakeEnumConverter<SerialStatus>>().HaveMaxLength(32);
        builder.Properties<ApprovalStatus>().HaveConversion<UpperSnakeEnumConverter<ApprovalStatus>>().HaveMaxLength(32);
        builder.Properties<NotificationType>().HaveConversion<UpperSnakeEnumConverter<NotificationType>>().HaveMaxLength(32);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasSequence<long>("order_number_seq").StartsAt(1001);

        b.Entity<Store>(e =>
        {
            e.ToTable("stores");
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Code).HasMaxLength(32);
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Address).HasMaxLength(500);
        });

        b.Entity<StaffUser>(e =>
        {
            e.ToTable("staff_users");
            e.HasIndex(x => x.Username).IsUnique();
            e.Property(x => x.Username).HasMaxLength(64);
            e.Property(x => x.DisplayName).HasMaxLength(200);
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.Phone).HasMaxLength(20);
            e.Property(x => x.SecurityStamp).HasMaxLength(64);
            e.HasOne(x => x.Store).WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<RefreshToken>(e =>
        {
            e.ToTable("refresh_tokens");
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => x.FamilyId);
            e.Property(x => x.TokenHash).HasMaxLength(64);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Category>(e =>
        {
            e.ToTable("categories");
            e.HasIndex(x => x.Slug).IsUnique();
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Slug).HasMaxLength(100);
        });

        b.Entity<Product>(e =>
        {
            e.ToTable("products");
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Brand).HasMaxLength(100);
            e.Property(x => x.Description).HasMaxLength(2000);
            e.Property(x => x.ImageUrl).HasMaxLength(2048);
            e.Property(x => x.ImageAlt).HasMaxLength(300);
            e.Property(x => x.ImageSourceUrl).HasMaxLength(2048);
            e.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Sku>(e =>
        {
            e.ToTable("skus", t =>
            {
                t.HasCheckConstraint("ck_skus_price_non_negative", "price_vnd >= 0 AND cost_vnd >= 0");
                t.HasCheckConstraint("ck_skus_warranty_non_negative", "warranty_months >= 0");
            });
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => x.Barcode).IsUnique();
            e.Property(x => x.Code).HasMaxLength(64);
            e.Property(x => x.Barcode).HasMaxLength(64);
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.WarrantyPolicy).HasMaxLength(1000);
            e.Property(x => x.Specs).HasColumnType("jsonb").HasConversion(
                new ValueConverter<Dictionary<string, string>, string>(
                    v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                    v => JsonSerializer.Deserialize<Dictionary<string, string>>(v, (JsonSerializerOptions?)null) ?? new()),
                new ValueComparer<Dictionary<string, string>>(
                    (a, c) => JsonSerializer.Serialize(a, (JsonSerializerOptions?)null) == JsonSerializer.Serialize(c, (JsonSerializerOptions?)null),
                    v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null).GetHashCode(),
                    v => new Dictionary<string, string>(v)));
            e.HasOne(x => x.Product).WithMany(x => x.Skus).HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<StockLevel>(e =>
        {
            e.ToTable("stock_levels", t =>
            {
                t.HasCheckConstraint("ck_stock_on_hand_non_negative", "on_hand >= 0");
                t.HasCheckConstraint("ck_stock_reserved_range", "reserved >= 0 AND reserved <= on_hand");
            });
            e.HasKey(x => new { x.StoreId, x.SkuId });
            e.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Sku).WithMany().HasForeignKey(x => x.SkuId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<SerialUnit>(e =>
        {
            e.ToTable("serial_units");
            e.HasIndex(x => x.Serial).IsUnique();
            e.HasIndex(x => new { x.SkuId, x.Status });
            e.Property(x => x.Serial).HasMaxLength(100);
            e.HasOne(x => x.Sku).WithMany().HasForeignKey(x => x.SkuId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Customer>(e =>
        {
            e.ToTable("customers");
            e.HasIndex(x => x.Phone).IsUnique();
            e.Property(x => x.FullName).HasMaxLength(200);
            e.Property(x => x.Phone).HasMaxLength(20);
            e.Property(x => x.Email).HasMaxLength(200);
            e.HasOne<StaffUser>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<Order>(e =>
        {
            e.ToTable("orders", t =>
            {
                t.HasCheckConstraint("ck_orders_total_non_negative", "total_vnd >= 0");
                t.HasCheckConstraint("ck_orders_discount",
                    "discount_vnd >= 0 AND discount_vnd <= subtotal_vnd AND total_vnd = subtotal_vnd - discount_vnd");
                t.HasCheckConstraint("ck_orders_cancel_reason",
                    "status <> 'CANCELLED' OR (cancel_reason IS NOT NULL AND cancelled_at IS NOT NULL)");
                t.HasCheckConstraint("ck_orders_completed_paid", "status <> 'COMPLETED' OR payment_status = 'PAID'");
            });
            e.Ignore(x => x.Code);
            e.Property(x => x.Number).HasDefaultValueSql("nextval('order_number_seq')").ValueGeneratedOnAdd();
            e.HasIndex(x => x.Number).IsUnique();
            e.HasIndex(x => new { x.StoreId, x.CreatedById });
            e.HasIndex(x => new { x.StoreId, x.AssignedToId });
            e.HasIndex(x => new { x.SalesStaffId, x.Status });
            e.Property(x => x.Version).IsConcurrencyToken();
            e.Property(x => x.CancelReason).HasMaxLength(500);
            e.HasOne(x => x.Store).WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.SalesStaff).WithMany().HasForeignKey(x => x.SalesStaffId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<StaffUser>().WithMany().HasForeignKey(x => x.AssignedToId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<StaffUser>().WithMany().HasForeignKey(x => x.CancelledById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Payments).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.ApprovalRequests).WithOne(x => x.Order).HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<DiscountApprovalRequest>().WithMany().HasForeignKey(x => x.AppliedApprovalId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<DiscountApprovalRequest>(e =>
        {
            e.ToTable("discount_approval_requests", t =>
                t.HasCheckConstraint("ck_approval_discount_range", "discount_vnd > 0 AND discount_vnd < subtotal_vnd"));
            e.Ignore(x => x.ProposedTotalVnd);
            e.HasIndex(x => new { x.StoreId, x.Status });
            // At most one open (pending or approved) request per order.
            e.HasIndex(x => x.OrderId, "ux_approval_one_open_per_order").IsUnique().HasFilter("status IN ('PENDING', 'APPROVED')");
            e.HasIndex(x => x.OrderId);
            e.Property(x => x.Reason).HasMaxLength(500);
            e.Property(x => x.ReviewNote).HasMaxLength(500);
            e.Property(x => x.CloseReason).HasMaxLength(500);
            e.HasOne(x => x.RequestedBy).WithMany().HasForeignKey(x => x.RequestedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ReviewedBy).WithMany().HasForeignKey(x => x.ReviewedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Notification>(e =>
        {
            e.ToTable("notifications");
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.HasIndex(x => new { x.UserId, x.ReadAt });
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Body).HasMaxLength(1000);
            e.HasOne<StaffUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<DiscountApprovalRequest>().WithMany().HasForeignKey(x => x.ApprovalRequestId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<OrderLine>(e =>
        {
            e.ToTable("order_lines", t =>
            {
                t.HasCheckConstraint("ck_order_lines_quantity", "quantity > 0");
                t.HasCheckConstraint("ck_order_lines_amounts", "unit_price_vnd >= 0 AND line_total_vnd = unit_price_vnd * quantity");
            });
            e.HasIndex(x => new { x.OrderId, x.SkuId }).IsUnique();
            e.Property(x => x.SkuCode).HasMaxLength(64);
            e.Property(x => x.SkuName).HasMaxLength(200);
            e.Property(x => x.ProductName).HasMaxLength(200);
            e.Property(x => x.WarrantyPolicy).HasMaxLength(1000);
            e.HasOne(x => x.Sku).WithMany().HasForeignKey(x => x.SkuId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Serials).WithOne(x => x.OrderLine).HasForeignKey(x => x.OrderLineId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<OrderLineSerial>(e =>
        {
            e.ToTable("order_line_serials");
            // One device belongs to at most one delivery line (no returns in this release).
            e.HasIndex(x => x.SerialUnitId).IsUnique();
            e.HasIndex(x => x.Serial);
            e.Property(x => x.Serial).HasMaxLength(100);
            e.HasOne<SerialUnit>().WithMany().HasForeignKey(x => x.SerialUnitId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Payment>(e =>
        {
            e.ToTable("payments", t => t.HasCheckConstraint("ck_payments_amount_positive", "amount_vnd > 0"));
            e.HasIndex(x => x.OrderId);
            // At most one successful payment per order: full payment, once.
            e.HasIndex(x => x.OrderId, "ux_payments_one_succeeded_per_order").IsUnique().HasFilter("status = 'SUCCEEDED'");
            e.Property(x => x.RejectReason).HasMaxLength(500);
            e.HasOne<StaffUser>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<StaffUser>().WithMany().HasForeignKey(x => x.VerifiedById).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<IdempotencyRecord>(e =>
        {
            e.ToTable("idempotency_records");
            e.HasIndex(x => new { x.UserId, x.Operation, x.Key }).IsUnique();
            e.Property(x => x.Operation).HasMaxLength(64);
            e.Property(x => x.Key).HasMaxLength(200);
            e.Property(x => x.RequestHash).HasMaxLength(64);
            e.Property(x => x.ResponseJson).HasColumnType("jsonb");
        });

        b.Entity<AuditLog>(e =>
        {
            e.ToTable("audit_logs");
            e.HasIndex(x => new { x.EntityType, x.EntityId });
            e.HasIndex(x => x.At);
            e.Property(x => x.EntityType).HasMaxLength(64);
            e.Property(x => x.EntityId).HasMaxLength(64);
            e.Property(x => x.Action).HasMaxLength(64);
            e.Property(x => x.Reason).HasMaxLength(500);
            e.Property(x => x.DataJson).HasColumnType("jsonb");
        });

        SnakeCaseNames.Apply(b);
    }
}
