namespace LaptopStaff.Api.Data;

public enum StaffRole { Staff, Manager, Admin }

public enum OrderStatus { Draft, Confirmed, Completed, Cancelled }

public enum PaymentStatus { Unpaid, PendingVerification, Paid }

public enum PaymentMethod { Cash, BankTransfer }

public enum PaymentRecordStatus { Pending, Succeeded, Rejected }

public enum SerialStatus { InStock, Sold }

public enum ApprovalStatus { Pending, Approved, Rejected, Cancelled, Invalidated, Applied }

public enum NotificationType { ApprovalRequested, ApprovalApproved, ApprovalRejected, OrderAssigned, OrderUnassigned }

public sealed class Store
{
    public Guid Id { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public string? Address { get; set; }
}

public sealed class StaffUser
{
    public Guid Id { get; set; }
    public required string Username { get; set; }
    public required string DisplayName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public required string PasswordHash { get; set; }
    public StaffRole Role { get; set; }
    public Guid StoreId { get; set; }
    public Store? Store { get; set; }
    public bool IsActive { get; set; } = true;
    public int FailedLoginCount { get; set; }
    public DateTimeOffset? LockoutEnd { get; set; }
    public required string SecurityStamp { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? PasswordChangedAt { get; set; }
}

public sealed class RefreshToken
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public StaffUser? User { get; set; }
    public required string TokenHash { get; set; }
    public Guid FamilyId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public Guid? ReplacedById { get; set; }
}

public sealed class Category
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required string Slug { get; set; }
}

public sealed class Product
{
    public Guid Id { get; set; }
    public Guid CategoryId { get; set; }
    public Category? Category { get; set; }
    public required string Name { get; set; }
    public string? Brand { get; set; }
    public string? Description { get; set; }
    public string? ImageUrl { get; set; }
    public string? ImageAlt { get; set; }
    public string? ImageSourceUrl { get; set; }
    public bool IsActive { get; set; } = true;
    public List<Sku> Skus { get; set; } = [];
}

public sealed class Sku
{
    public Guid Id { get; set; }
    public Guid ProductId { get; set; }
    public Product? Product { get; set; }
    public required string Code { get; set; }
    public string? Barcode { get; set; }
    public required string Name { get; set; }
    public Dictionary<string, string> Specs { get; set; } = [];
    /// <summary>Final selling price in VND (list price = selling price in the demo data).</summary>
    public long PriceVnd { get; set; }
    /// <summary>Purchase cost. Internal only: never serialized to staff responses.</summary>
    public long CostVnd { get; set; }
    public int WarrantyMonths { get; set; }
    public string? WarrantyPolicy { get; set; }
    public bool SerialTracked { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class StockLevel
{
    public Guid StoreId { get; set; }
    public Guid SkuId { get; set; }
    public Sku? Sku { get; set; }
    public int OnHand { get; set; }
    public int Reserved { get; set; }
}

public sealed class SerialUnit
{
    public Guid Id { get; set; }
    public Guid SkuId { get; set; }
    public Sku? Sku { get; set; }
    public Guid StoreId { get; set; }
    public required string Serial { get; set; }
    public SerialStatus Status { get; set; }
    public DateTimeOffset? SoldAt { get; set; }
}

public sealed class Customer
{
    public Guid Id { get; set; }
    public required string FullName { get; set; }
    public required string Phone { get; set; }
    public string? Email { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? CreatedById { get; set; }
}

public sealed class Order
{
    public Guid Id { get; set; }
    public long Number { get; set; }
    public Guid StoreId { get; set; }
    public Store? Store { get; set; }
    public Guid CreatedById { get; set; }
    public StaffUser? CreatedBy { get; set; }
    public Guid? AssignedToId { get; set; }
    public Guid SalesStaffId { get; set; }
    public StaffUser? SalesStaff { get; set; }
    public Guid? CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public OrderStatus Status { get; set; }
    public PaymentStatus PaymentStatus { get; set; }
    /// <summary>Sum of line totals at current/snapshotted prices.</summary>
    public long SubtotalVnd { get; set; }
    /// <summary>Manager-approved discount, applied once at confirmation.</summary>
    public long DiscountVnd { get; set; }
    /// <summary>Amount to pay: SubtotalVnd − DiscountVnd.</summary>
    public long TotalVnd { get; set; }
    public Guid? AppliedApprovalId { get; set; }
    public int Version { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? ConfirmedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public Guid? CancelledById { get; set; }
    public string? CancelReason { get; set; }
    public List<OrderLine> Lines { get; set; } = [];
    public List<Payment> Payments { get; set; } = [];
    public List<DiscountApprovalRequest> ApprovalRequests { get; set; } = [];

    public string Code => $"DH{Number:D6}";
}

public sealed class OrderLine
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public int Position { get; set; }
    public Guid SkuId { get; set; }
    public Sku? Sku { get; set; }
    public required string SkuCode { get; set; }
    public required string SkuName { get; set; }
    public required string ProductName { get; set; }
    public int Quantity { get; set; }
    public long UnitPriceVnd { get; set; }
    public long LineTotalVnd { get; set; }
    public bool SerialTracked { get; set; }
    public int WarrantyMonths { get; set; }
    public string? WarrantyPolicy { get; set; }
    public List<OrderLineSerial> Serials { get; set; } = [];
}

public sealed class OrderLineSerial
{
    public Guid Id { get; set; }
    public Guid OrderLineId { get; set; }
    public OrderLine? OrderLine { get; set; }
    public Guid SerialUnitId { get; set; }
    public required string Serial { get; set; }
    public DateTimeOffset DeliveredAt { get; set; }
}

public sealed class Payment
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public PaymentMethod Method { get; set; }
    public PaymentRecordStatus Status { get; set; }
    public long AmountVnd { get; set; }
    public Guid CreatedById { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? VerifiedById { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public string? RejectReason { get; set; }
}

public sealed class IdempotencyRecord
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public required string Operation { get; set; }
    public required string Key { get; set; }
    public required string RequestHash { get; set; }
    public int StatusCode { get; set; }
    public required string ResponseJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class AuditLog
{
    public long Id { get; set; }
    public Guid? ActorId { get; set; }
    public DateTimeOffset At { get; set; }
    public required string EntityType { get; set; }
    public required string EntityId { get; set; }
    public required string Action { get; set; }
    public string? Reason { get; set; }
    public string? DataJson { get; set; }
}

/// <summary>
/// Discount request on a draft. Bound to the order version and subtotal it was made for: any later
/// change to the order invalidates it, and an approved request is applied once, at confirmation.
/// </summary>
public sealed class DiscountApprovalRequest
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public Order? Order { get; set; }
    public Guid StoreId { get; set; }
    public Guid RequestedById { get; set; }
    public StaffUser? RequestedBy { get; set; }
    public int OrderVersion { get; set; }
    public long SubtotalVnd { get; set; }
    public long DiscountVnd { get; set; }
    public required string Reason { get; set; }
    public ApprovalStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? ReviewedById { get; set; }
    public StaffUser? ReviewedBy { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? ReviewNote { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public string? CloseReason { get; set; }

    public long ProposedTotalVnd => SubtotalVnd - DiscountVnd;
}

public sealed class Notification
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public NotificationType Type { get; set; }
    public required string Title { get; set; }
    public required string Body { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? ApprovalRequestId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
}
