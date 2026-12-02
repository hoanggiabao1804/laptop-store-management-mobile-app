using System.Security.Claims;
using LaptopStaff.Api.Common;
using LaptopStaff.Api.Data;
using LaptopStaff.Api.Modules.Catalog;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LaptopStaff.Api.Modules.Orders;

public sealed record ReceiptLineDto(string ProductName, string SkuName, string SkuCode, int Quantity, long UnitPriceVnd,
    long LineTotalVnd, IReadOnlyList<string> Serials, int WarrantyMonths, DateTimeOffset? WarrantyEndsAt, string? WarrantyPolicy);

public sealed record ReceiptPaymentDto(PaymentMethod Method, long AmountVnd, string? ConfirmedBy, DateTimeOffset? ConfirmedAt,
    bool ManualConfirmation);

public sealed record ReceiptDto(Guid OrderId, string OrderCode, string StoreName, string? StoreAddress, string SalesStaffName,
    string CustomerName, string? CustomerPhoneMasked, DateTimeOffset CreatedAt, DateTimeOffset? CompletedAt,
    IReadOnlyList<ReceiptLineDto> Lines, long SubtotalVnd, long DiscountVnd, long TotalVnd, ReceiptPaymentDto? Payment, string Note);

public static class OrderEndpoints
{
    private const string IdempotencyHeader = "Idempotency-Key";

    public static void MapOrders(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/orders").WithTags("Orders");

        group.MapGet("/", async (ClaimsPrincipal principal, StoreDbContext db, CancellationToken ct,
            string? status, string? paymentStatus, string? search, Guid? customerId, int? page, int? pageSize) =>
        {
            var actor = Actor.From(principal);
            var (p, size) = Paging.Normalize(page, pageSize);
            var query = OrderAccess.Visible(db.Orders.AsNoTracking(), actor);
            if (!string.IsNullOrWhiteSpace(status))
            {
                if (!EnumText.TryParse<OrderStatus>(status, out var s)) throw ApiException.Field("status", "Trạng thái đơn không hợp lệ.");
                query = query.Where(o => o.Status == s);
            }
            if (!string.IsNullOrWhiteSpace(paymentStatus))
            {
                if (!EnumText.TryParse<PaymentStatus>(paymentStatus, out var ps)) throw ApiException.Field("paymentStatus", "Trạng thái thanh toán không hợp lệ.");
                query = query.Where(o => o.PaymentStatus == ps);
            }
            if (customerId is { } cid) query = query.Where(o => o.CustomerId == cid);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                var digits = Validator.DigitsOnly(term);
                long? number = digits.Length > 0 && long.TryParse(digits, out var n) ? n : null;
                var pattern = Like.Contains(term);
                query = query.Where(o => (number != null && o.Number == number) ||
                    (o.Customer != null && (EF.Functions.ILike(o.Customer.FullName, pattern) ||
                        (digits.Length >= 4 && o.Customer.Phone.Contains(digits)))));
            }

            // Permission filter is applied above, before counting and paging.
            var total = await query.CountAsync(ct);
            var orders = await query.OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Number)
                .Skip((p - 1) * size).Take(size)
                .Include(o => o.Customer).Include(o => o.Lines).ThenInclude(l => l.Serials).Include(o => o.Payments)
                .Include(o => o.ApprovalRequests)
                .AsSplitQuery()
                .ToListAsync(ct);
            return new PagedResult<OrderDto>(orders.Select(OrderMapper.ToDto).ToList(), p, size, total);
        }).WithSummary("Đơn do mình tạo hoặc được giao; quản lý thấy toàn cửa hàng.");

        group.MapGet("/{id:guid}", (Guid id, ClaimsPrincipal principal, OrderService service, CancellationToken ct) =>
            service.GetAsync(Actor.From(principal), id, ct))
            .WithSummary("Chi tiết đơn; đơn ngoài phạm vi quyền trả 404.");

        group.MapPost("/", async (CreateDraftRequest request, ClaimsPrincipal principal, OrderService service, CancellationToken ct) =>
        {
            var order = await service.CreateDraftAsync(Actor.From(principal), request, ct);
            return Results.Created($"/orders/{order.Id}", order);
        }).WithSummary("Tạo đơn nháp. Người tạo, cửa hàng và giá do server quyết định; nháp chưa giữ hàng.");

        group.MapPatch("/{id:guid}", async (Guid id, UpdateDraftRequest request, ClaimsPrincipal principal, OrderService service, CancellationToken ct) =>
            Json(await service.UpdateDraftAsync(Actor.From(principal), id, request, ct)))
            .WithSummary("Sửa khách/dòng hàng của đơn nháp; cần version hiện tại.");

        group.MapPost("/{id:guid}/confirm", async (Guid id, ConfirmRequest request, [FromHeader(Name = IdempotencyHeader)] string? key,
            ClaimsPrincipal principal, OrderService service, CancellationToken ct) =>
            Json(await service.ConfirmAsync(Actor.From(principal), id, request, key, ct)))
            .WithSummary("Xác nhận: lấy lại giá server, giữ toàn bộ hàng hoặc rollback. 409 PRICE_CHANGED kèm tổng mới.");

        group.MapPost("/{id:guid}/cancel", async (Guid id, CancelRequest request, ClaimsPrincipal principal, OrderService service, CancellationToken ct) =>
            Json(await service.CancelAsync(Actor.From(principal), id, request, ct)))
            .WithSummary("Hủy đơn nháp hoặc đơn xác nhận chưa có thanh toán; trả hàng giữ đúng một lần.");

        group.MapPost("/{id:guid}/payments", async (Guid id, PaymentRequest request, [FromHeader(Name = IdempotencyHeader)] string? key,
            ClaimsPrincipal principal, OrderService service, CancellationToken ct) =>
            Json(await service.PayAsync(Actor.From(principal), id, request, key, ct)))
            .WithSummary("CASH → PAID (xác nhận thủ công đã nhận đủ); BANK_TRANSFER → PENDING_VERIFICATION.");

        group.MapPost("/{id:guid}/payments/verify", async (Guid id, VerifyPaymentRequest request, [FromHeader(Name = IdempotencyHeader)] string? key,
            ClaimsPrincipal principal, OrderService service, CancellationToken ct) =>
            Json(await service.VerifyPaymentAsync(Actor.From(principal), id, request, key, ct)))
            .WithSummary("Xác minh thủ công chuyển khoản: PAID, hoặc về UNPAID kèm lý do.");

        group.MapPost("/{id:guid}/fulfill", async (Guid id, FulfillRequest request, [FromHeader(Name = IdempotencyHeader)] string? key,
            ClaimsPrincipal principal, OrderService service, CancellationToken ct) =>
            Json(await service.FulfillAsync(Actor.From(principal), id, request, key, ct)))
            .WithSummary("Bàn giao đủ serial đúng SKU; giảm onHand/reserved và hoàn tất đơn.");

        group.MapGet("/{id:guid}/receipt", async (Guid id, ClaimsPrincipal principal, StoreDbContext db, CancellationToken ct) =>
        {
            var actor = Actor.From(principal);
            var order = await OrderAccess.Visible(db.Orders.AsNoTracking(), actor)
                .Include(o => o.Store).Include(o => o.SalesStaff).Include(o => o.Customer)
                .Include(o => o.Lines).ThenInclude(l => l.Serials).Include(o => o.Payments)
                .AsSplitQuery()
                .SingleOrDefaultAsync(o => o.Id == id, ct) ?? throw ApiException.NotFound("Không tìm thấy đơn hàng.");
            if (order.Status != OrderStatus.Completed)
            {
                throw ApiException.Conflict("RECEIPT_NOT_READY", "Phiếu bán hàng chỉ có sau khi đơn hoàn tất bàn giao.");
            }
            var payment = order.Payments.SingleOrDefault(p => p.Status == PaymentRecordStatus.Succeeded);
            var confirmer = payment?.VerifiedById is { } vid
                ? await db.Users.AsNoTracking().Where(u => u.Id == vid).Select(u => u.DisplayName).SingleOrDefaultAsync(ct)
                : null;
            return new ReceiptDto(order.Id, order.Code, order.Store!.Name, order.Store.Address, order.SalesStaff!.DisplayName,
                order.Customer?.FullName ?? OrderMapper.WalkInCustomer, MaskPhone(order.Customer?.Phone),
                order.CreatedAt, order.CompletedAt,
                order.Lines.OrderBy(l => l.Position).Select(l =>
                {
                    var delivered = l.Serials.Select(s => s.DeliveredAt).DefaultIfEmpty(order.CompletedAt ?? order.UpdatedAt).Min();
                    return new ReceiptLineDto(l.ProductName, l.SkuName, l.SkuCode, l.Quantity, l.UnitPriceVnd, l.LineTotalVnd,
                        l.Serials.OrderBy(s => s.Serial).Select(s => s.Serial).ToList(), l.WarrantyMonths,
                        l.WarrantyMonths > 0 ? delivered.ToOffset(Me.SalesAndWarrantyEndpoints.StoreOffset).AddMonths(l.WarrantyMonths) : null, l.WarrantyPolicy);
                }).ToList(),
                order.SubtotalVnd, order.DiscountVnd, order.TotalVnd,
                payment is null ? null : new ReceiptPaymentDto(payment.Method, payment.AmountVnd, confirmer, payment.VerifiedAt, true),
                "Phiếu bán hàng nội bộ, không thay thế hóa đơn điện tử.");
        }).WithSummary("Phiếu bán hàng nội bộ (không phải hóa đơn điện tử).");

        group.MapGet("/{id:guid}/approval-requests", async (Guid id, ClaimsPrincipal principal, OrderService service, CancellationToken ct) =>
            new { items = await service.ListOrderApprovalsAsync(Actor.From(principal), id, ct) })
            .WithSummary("Lịch sử yêu cầu giảm giá của đơn.");

        group.MapPost("/{id:guid}/approval-requests", async (Guid id, DiscountRequestInput request, ClaimsPrincipal principal,
            OrderService service, CancellationToken ct) =>
        {
            var approval = await service.RequestDiscountAsync(Actor.From(principal), id, request, ct);
            return Results.Created($"/orders/{id}/approval-requests/{approval.Id}", approval);
        }).WithSummary("F16: xin quản lý duyệt giảm giá cho đơn nháp (tối đa 30%); gửi version đơn đang xem.");

        group.MapPost("/{id:guid}/approval-requests/{requestId:guid}/cancel", (Guid id, Guid requestId, ClaimsPrincipal principal,
            OrderService service, CancellationToken ct) =>
            service.CancelDiscountRequestAsync(Actor.From(principal), id, requestId, ct))
            .WithSummary("Rút yêu cầu giảm giá đang chờ hoặc đã duyệt nhưng chưa áp dụng.");
    }

    private static IResult Json(string json) => Results.Content(json, "application/json; charset=utf-8");

    public static string? MaskPhone(string? phone) =>
        phone is { Length: >= 7 } ? $"{phone[..3]}****{phone[^3..]}" : phone;
}
