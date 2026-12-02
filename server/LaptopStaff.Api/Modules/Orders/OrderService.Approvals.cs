using LaptopStaff.Api.Common;
using LaptopStaff.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LaptopStaff.Api.Modules.Orders;

public sealed record DiscountRequestInput(int? Version, long? DiscountVnd, string? Reason);
public sealed record ReviewApprovalInput(int? OrderVersion, long? DiscountVnd, string? Note);

public sealed record ApprovalDto(Guid Id, Guid OrderId, string OrderCode, ApprovalStatus Status, int OrderVersion,
    long SubtotalVnd, long DiscountVnd, long ProposedTotalVnd, decimal DiscountPercent, string Reason,
    Guid RequestedById, string? RequestedByName, DateTimeOffset CreatedAt,
    Guid? ReviewedById, string? ReviewedByName, DateTimeOffset? ReviewedAt, string? ReviewNote,
    DateTimeOffset? ClosedAt, string? CloseReason, IReadOnlyList<string> Lines);

/// <summary>
/// F16 — discount approval (simplified scope from the plan): a staff member asks for a discount on a saved
/// draft; a different manager approves the exact discount for the exact order version; the discount is
/// applied once at confirmation; any change to the order invalidates the request.
/// </summary>
public sealed partial class OrderService
{
    public const int MaxDiscountPercent = 30;

    public async Task<ApprovalDto> RequestDiscountAsync(Actor actor, Guid orderId, DiscountRequestInput input, CancellationToken ct)
    {
        var reason = input.Reason?.Trim();
        new Validator()
            .Require(input.Version is > 0, "version", "Thiếu phiên bản đơn (version).")
            .Require(input.DiscountVnd is > 0, "discountVnd", "Mức giảm phải lớn hơn 0.")
            .Require(reason is { Length: >= 3 and <= 500 }, "reason", "Nhập lý do giảm giá (3–500 ký tự).")
            .ThrowIfInvalid();

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var order = await LockVisibleOrderAsync(actor, orderId, ct);
        RequireStatus(order, OrderStatus.Draft, "Chỉ xin giảm giá cho đơn nháp.");
        if (order.Version != input.Version)
        {
            throw ApiException.Conflict("VERSION_CONFLICT", "Đơn đã được cập nhật ở nơi khác. Hãy tải lại đơn.",
                new { currentVersion = order.Version });
        }
        if (order.Lines.Count == 0) throw new ApiException(422, "EMPTY_ORDER", "Đơn chưa có sản phẩm.");
        var maxDiscount = order.SubtotalVnd * MaxDiscountPercent / 100;
        if (input.DiscountVnd > maxDiscount)
        {
            throw ApiException.Field("discountVnd", $"Mức giảm tối đa {MaxDiscountPercent}% ({maxDiscount} VND) của tổng đơn.");
        }

        // A new request replaces the previous open one.
        if (CloseOpenApprovals(order, ApprovalStatus.Cancelled, "Thay bằng yêu cầu mới.") > 0)
        {
            await db.SaveChangesAsync(ct);
        }

        var now = clock.GetUtcNow();
        var request = new DiscountApprovalRequest
        {
            Id = Guid.NewGuid(),
            OrderId = order.Id,
            StoreId = order.StoreId,
            RequestedById = actor.UserId,
            OrderVersion = order.Version,
            SubtotalVnd = order.SubtotalVnd,
            DiscountVnd = input.DiscountVnd!.Value,
            Reason = reason!,
            Status = ApprovalStatus.Pending,
            CreatedAt = now,
        };
        db.ApprovalRequests.Add(request);
        order.ApprovalRequests.Add(request);

        var managers = await db.Users.Where(u => u.StoreId == order.StoreId && u.IsActive && u.Id != actor.UserId &&
                (u.Role == StaffRole.Manager || u.Role == StaffRole.Admin))
            .Select(u => u.Id).ToListAsync(ct);
        foreach (var managerId in managers)
        {
            notify.Add(managerId, NotificationType.ApprovalRequested, $"Yêu cầu giảm giá đơn {order.Code}",
                $"Giảm {request.DiscountVnd:N0} đ trên tổng {request.SubtotalVnd:N0} đ. Lý do: {request.Reason}", order.Id, request.Id);
        }
        audit.Add(actor.UserId, "approval", request.Id, "APPROVAL_REQUESTED", reason,
            new { orderId = order.Id, order.Version, request.SubtotalVnd, request.DiscountVnd });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await GetApprovalAsync(request.Id, ct);
    }

    public async Task<ApprovalDto> CancelDiscountRequestAsync(Actor actor, Guid orderId, Guid requestId, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var order = await LockVisibleOrderAsync(actor, orderId, ct);
        var request = order.ApprovalRequests.SingleOrDefault(a => a.Id == requestId) ?? throw ApiException.NotFound("Không tìm thấy yêu cầu.");
        if (request.Status is not (ApprovalStatus.Pending or ApprovalStatus.Approved))
        {
            throw ApiException.Conflict("APPROVAL_CLOSED", "Yêu cầu đã đóng.", new { status = request.Status });
        }
        Close(request, ApprovalStatus.Cancelled, "Nhân viên rút yêu cầu.");
        audit.Add(actor.UserId, "approval", request.Id, "APPROVAL_CANCELLED");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await GetApprovalAsync(request.Id, ct);
    }

    /// <summary>
    /// Manager decision. The manager must echo the order version and discount they reviewed, so they approve
    /// exactly what they saw. A request whose order changed in the meantime becomes INVALIDATED (409).
    /// </summary>
    public async Task<ApprovalDto> ReviewDiscountAsync(Actor actor, Guid requestId, bool approve, ReviewApprovalInput input, CancellationToken ct)
    {
        if (!actor.IsManager) throw ApiException.Forbidden();
        var note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim();
        new Validator()
            .Require(!approve || input.OrderVersion is > 0, "orderVersion", "Gửi phiên bản đơn đã xem.")
            .Require(!approve || input.DiscountVnd is > 0, "discountVnd", "Gửi mức giảm đã xem.")
            .Require(approve || note is { Length: >= 3 }, "note", "Nhập lý do từ chối (tối thiểu 3 ký tự).")
            .Require(note is null || note.Length <= 500, "note", "Ghi chú tối đa 500 ký tự.")
            .ThrowIfInvalid();

        var orderId = await db.ApprovalRequests.Where(a => a.Id == requestId && a.StoreId == actor.StoreId)
            .Select(a => (Guid?)a.OrderId).SingleOrDefaultAsync(ct) ?? throw ApiException.NotFound("Không tìm thấy yêu cầu.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var order = await LockVisibleOrderAsync(actor, orderId, ct);
        var request = order.ApprovalRequests.Single(a => a.Id == requestId);
        if (request.Status != ApprovalStatus.Pending)
        {
            throw ApiException.Conflict("APPROVAL_NOT_PENDING", "Yêu cầu không còn chờ duyệt.", new { status = request.Status });
        }
        if (request.RequestedById == actor.UserId)
        {
            throw ApiException.Forbidden("Không thể tự duyệt yêu cầu của chính mình.");
        }

        var now = clock.GetUtcNow();
        if (approve)
        {
            if (input.OrderVersion != request.OrderVersion || input.DiscountVnd != request.DiscountVnd)
            {
                throw ApiException.Conflict("APPROVAL_MISMATCH", "Thông tin duyệt không khớp yêu cầu. Tải lại yêu cầu rồi duyệt.",
                    new { request.OrderVersion, request.DiscountVnd });
            }
            if (order.Status != OrderStatus.Draft || order.Version != request.OrderVersion || order.SubtotalVnd != request.SubtotalVnd)
            {
                Close(request, ApprovalStatus.Invalidated, "Đơn đã thay đổi sau khi gửi yêu cầu.");
                audit.Add(actor.UserId, "approval", request.Id, "APPROVAL_INVALIDATED", request.CloseReason);
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                throw ApiException.Conflict("APPROVAL_STALE", "Đơn đã thay đổi sau khi gửi yêu cầu; yêu cầu mất hiệu lực.");
            }
        }

        request.Status = approve ? ApprovalStatus.Approved : ApprovalStatus.Rejected;
        request.ReviewedById = actor.UserId;
        request.ReviewedAt = now;
        request.ReviewNote = note;
        if (!approve) request.ClosedAt = now;
        notify.Add(request.RequestedById,
            approve ? NotificationType.ApprovalApproved : NotificationType.ApprovalRejected,
            approve ? $"Đã duyệt giảm giá đơn {order.Code}" : $"Từ chối giảm giá đơn {order.Code}",
            approve
                ? $"Giảm {request.DiscountVnd:N0} đ, tổng còn {request.ProposedTotalVnd:N0} đ. Áp dụng khi xác nhận đơn (không sửa đơn trước đó)."
                : $"Lý do: {note}",
            order.Id, request.Id);
        audit.Add(actor.UserId, "approval", request.Id, approve ? "APPROVAL_APPROVED" : "APPROVAL_REJECTED", note,
            new { orderId = order.Id, request.OrderVersion, request.DiscountVnd });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await GetApprovalAsync(request.Id, ct);
    }

    public async Task<IReadOnlyList<ApprovalDto>> ListOrderApprovalsAsync(Actor actor, Guid orderId, CancellationToken ct)
    {
        if (!await OrderAccess.Visible(db.Orders, actor).AnyAsync(o => o.Id == orderId, ct))
        {
            throw ApiException.NotFound("Không tìm thấy đơn hàng.");
        }
        var rows = await ApprovalQuery().Where(a => a.OrderId == orderId).OrderByDescending(a => a.CreatedAt).ToListAsync(ct);
        return rows.Select(ToDto).ToList();
    }

    public async Task<PagedResult<ApprovalDto>> ListStoreApprovalsAsync(Actor actor, ApprovalStatus? status, int? page, int? pageSize, CancellationToken ct)
    {
        if (!actor.IsManager) throw ApiException.Forbidden();
        var (p, size) = Paging.Normalize(page, pageSize);
        var query = ApprovalQuery().Where(a => a.StoreId == actor.StoreId);
        if (status is { } s) query = query.Where(a => a.Status == s);
        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(a => a.Status == ApprovalStatus.Pending ? 0 : 1).ThenByDescending(a => a.CreatedAt)
            .Skip((p - 1) * size).Take(size).ToListAsync(ct);
        return new PagedResult<ApprovalDto>(rows.Select(ToDto).ToList(), p, size, total);
    }

    /// <summary>Closes pending/approved requests of the order; caller saves. Returns how many were closed.</summary>
    private int CloseOpenApprovals(Order order, ApprovalStatus status, string reason)
    {
        var open = order.ApprovalRequests.Where(a => a.Status is ApprovalStatus.Pending or ApprovalStatus.Approved).ToList();
        foreach (var request in open)
        {
            Close(request, status, reason);
            audit.Add(null, "approval", request.Id, status == ApprovalStatus.Cancelled ? "APPROVAL_CANCELLED" : "APPROVAL_INVALIDATED", reason);
        }
        return open.Count;
    }

    private void Close(DiscountApprovalRequest request, ApprovalStatus status, string reason)
    {
        request.Status = status;
        request.ClosedAt = clock.GetUtcNow();
        request.CloseReason = reason;
    }

    private async Task<Order> LockVisibleOrderAsync(Actor actor, Guid orderId, CancellationToken ct)
    {
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM orders WHERE id = {orderId} FOR UPDATE", ct);
        var order = await LoadAsync(db.Orders, orderId, ct);
        if (order is null || !OrderAccess.CanSee(order, actor)) throw ApiException.NotFound("Không tìm thấy đơn hàng.");
        return order;
    }

    private async Task<ApprovalDto> GetApprovalAsync(Guid id, CancellationToken ct) =>
        ToDto(await ApprovalQuery().SingleAsync(a => a.Id == id, ct));

    private IQueryable<DiscountApprovalRequest> ApprovalQuery() => db.ApprovalRequests.AsNoTracking()
        .Include(a => a.Order).ThenInclude(o => o!.Lines)
        .Include(a => a.RequestedBy).Include(a => a.ReviewedBy)
        .AsSplitQuery();

    private static ApprovalDto ToDto(DiscountApprovalRequest a) => new(
        a.Id, a.OrderId, a.Order!.Code, a.Status, a.OrderVersion, a.SubtotalVnd, a.DiscountVnd, a.ProposedTotalVnd,
        a.SubtotalVnd == 0 ? 0 : Math.Round(a.DiscountVnd * 100m / a.SubtotalVnd, 1), a.Reason,
        a.RequestedById, a.RequestedBy?.DisplayName, a.CreatedAt,
        a.ReviewedById, a.ReviewedBy?.DisplayName, a.ReviewedAt, a.ReviewNote, a.ClosedAt, a.CloseReason,
        a.Order.Lines.OrderBy(l => l.Position).Select(l => $"{l.ProductName} ({l.SkuCode}) × {l.Quantity}").ToList());
}
