using LaptopStaff.Api.Common;
using LaptopStaff.Api.Data;

namespace LaptopStaff.Api.Modules.Orders;

public sealed record OrderItemInput(Guid? SkuId, int? Quantity);
public sealed record CreateDraftRequest(Guid? CustomerId, List<OrderItemInput>? Items);
public sealed record UpdateDraftRequest(Guid? CustomerId, List<OrderItemInput>? Items, int? Version);
public sealed record ConfirmRequest(int? Version, long? AcceptedTotalVnd);
public sealed record CancelRequest(int? Version, string? Reason);
public sealed record PaymentRequest(int? Version, string? Method, long? AmountVnd);
public sealed record VerifyPaymentRequest(int? Version, bool? Approved, string? Reason);
public sealed record FulfillLineInput(Guid? SkuId, List<string>? Serials);
public sealed record FulfillRequest(int? Version, List<FulfillLineInput>? Lines);

public sealed record OrderLineDto(Guid Id, Guid SkuId, string SkuCode, string SkuName, string ProductName, int Quantity,
    long UnitPriceVnd, long LineTotalVnd, bool SerialTracked, int WarrantyMonths, IReadOnlyList<string> Serials);

public sealed record PaymentDto(Guid Id, PaymentMethod Method, PaymentRecordStatus Status, long AmountVnd,
    DateTimeOffset CreatedAt, Guid CreatedById, Guid? VerifiedById, DateTimeOffset? VerifiedAt, string? RejectReason,
    bool ManualConfirmation);

public sealed record ApprovalSummaryDto(Guid Id, ApprovalStatus Status, int OrderVersion, long DiscountVnd, long ProposedTotalVnd,
    string? ReviewNote, string? CloseReason);

public sealed record OrderDto(
    Guid Id, string Code, int Version, OrderStatus Status, PaymentStatus PaymentStatus,
    Guid? CustomerId, string CustomerName, string? CustomerPhone,
    IReadOnlyList<OrderLineDto> Items, long SubtotalVnd, long DiscountVnd, long TotalVnd, ApprovalSummaryDto? Approval,
    Guid CreatedById, Guid SalesStaffId, Guid? AssignedToId,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, DateTimeOffset? ConfirmedAt, DateTimeOffset? CompletedAt,
    DateTimeOffset? CancelledAt, string? CancelReason, IReadOnlyList<PaymentDto> Payments);

public static class OrderAccess
{
    /// <summary>
    /// Object-level rule applied to every order read (list, detail, search, receipt, summary, warranty):
    /// same store, and created by or assigned to the caller. Managers see their whole store.
    /// Filtering happens before paging and counting.
    /// </summary>
    public static IQueryable<Order> Visible(IQueryable<Order> orders, Actor actor) =>
        actor.IsManager
            ? orders.Where(o => o.StoreId == actor.StoreId)
            : orders.Where(o => o.StoreId == actor.StoreId && (o.CreatedById == actor.UserId || o.AssignedToId == actor.UserId));

    public static bool CanSee(Order order, Actor actor) =>
        order.StoreId == actor.StoreId && (actor.IsManager || order.CreatedById == actor.UserId || order.AssignedToId == actor.UserId);
}

public static class OrderMapper
{
    public const string WalkInCustomer = "Khách lẻ";

    public static OrderDto ToDto(Order o) => new(
        o.Id, o.Code, o.Version, o.Status, o.PaymentStatus,
        o.CustomerId, o.Customer?.FullName ?? WalkInCustomer, o.Customer?.Phone,
        o.Lines.OrderBy(l => l.Position).Select(l => new OrderLineDto(
            l.Id, l.SkuId, l.SkuCode, l.SkuName, l.ProductName, l.Quantity, l.UnitPriceVnd, l.LineTotalVnd,
            l.SerialTracked, l.WarrantyMonths, l.Serials.OrderBy(s => s.Serial).Select(s => s.Serial).ToList())).ToList(),
        o.SubtotalVnd, o.DiscountVnd, o.TotalVnd,
        o.ApprovalRequests.OrderByDescending(a => a.CreatedAt).Select(a => new ApprovalSummaryDto(
            a.Id, a.Status, a.OrderVersion, a.DiscountVnd, a.ProposedTotalVnd, a.ReviewNote, a.CloseReason)).FirstOrDefault(),
        o.CreatedById, o.SalesStaffId, o.AssignedToId,
        o.CreatedAt, o.UpdatedAt, o.ConfirmedAt, o.CompletedAt, o.CancelledAt, o.CancelReason,
        o.Payments.OrderBy(p => p.CreatedAt).Select(p => new PaymentDto(
            p.Id, p.Method, p.Status, p.AmountVnd, p.CreatedAt, p.CreatedById, p.VerifiedById, p.VerifiedAt,
            p.RejectReason, ManualConfirmation: true)).ToList());
}
