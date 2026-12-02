using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LaptopStaff.Api.Common;
using LaptopStaff.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LaptopStaff.Api.Modules.Orders;

/// <summary>
/// Order state machine. Every state change runs in one database transaction that first locks the order
/// row (SELECT … FOR UPDATE), so payment, cancel, confirm and fulfill on the same order are serialized.
/// Stock is changed with conditional UPDATEs so two orders can never reserve the last unit twice.
/// </summary>
public sealed partial class OrderService(StoreDbContext db, AuditWriter audit, NotificationWriter notify, TimeProvider clock)
{
    public const int MaxLines = 50;
    public const int MaxQuantity = 99;

    /// <summary>Raised inside a mutation when changes must be committed before returning an error (price refresh).</summary>
    private sealed class CommitThenFail(ApiException error) : Exception(error.Message)
    {
        public ApiException Error { get; } = error;
    }

    public async Task<OrderDto> CreateDraftAsync(Actor actor, CreateDraftRequest request, CancellationToken ct)
    {
        var lines = await ResolveLinesAsync(request.Items, ct);
        var customerId = await ResolveCustomerAsync(request.CustomerId, ct);
        var now = clock.GetUtcNow();
        var order = new Order
        {
            Id = Guid.NewGuid(),
            StoreId = actor.StoreId,
            CreatedById = actor.UserId,
            SalesStaffId = actor.UserId,
            CustomerId = customerId,
            Status = OrderStatus.Draft,
            PaymentStatus = PaymentStatus.Unpaid,
            Version = 1,
            CreatedAt = now,
            UpdatedAt = now,
        };
        ReplaceLines(order, lines);
        db.Orders.Add(order);
        audit.Add(actor.UserId, "order", order.Id, "DRAFT_CREATED");
        await db.SaveChangesAsync(ct);
        return await GetAsync(actor, order.Id, ct);
    }

    public async Task<string> UpdateDraftAsync(Actor actor, Guid orderId, UpdateDraftRequest request, CancellationToken ct)
    {
        var lines = await ResolveLinesAsync(request.Items, ct);
        var customerId = await ResolveCustomerAsync(request.CustomerId, ct);
        return await ExecuteAsync(actor, orderId, request.Version, null, null, null, order =>
        {
            RequireStatus(order, OrderStatus.Draft, "Chỉ sửa được đơn nháp.");
            order.CustomerId = customerId;
            ReplaceLines(order, lines);
            CloseOpenApprovals(order, ApprovalStatus.Invalidated, "Đơn nháp đã được sửa sau khi gửi yêu cầu.");
            audit.Add(actor.UserId, "order", order.Id, "DRAFT_UPDATED");
            return Task.CompletedTask;
        }, ct);
    }

    public Task<string> ConfirmAsync(Actor actor, Guid orderId, ConfirmRequest request, string? idempotencyKey, CancellationToken ct) =>
        ExecuteAsync(actor, orderId, request.Version, "confirm", idempotencyKey, new { request.AcceptedTotalVnd }, async order =>
        {
            RequireStatus(order, OrderStatus.Draft, "Chỉ xác nhận được đơn nháp.");
            if (order.Lines.Count == 0) throw new ApiException(422, "EMPTY_ORDER", "Đơn chưa có sản phẩm.");

            var skuIds = order.Lines.Select(l => l.SkuId).ToList();
            var skus = await db.Skus.Include(s => s.Product).Where(s => skuIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct);
            var unavailable = order.Lines.Where(l => !skus.TryGetValue(l.SkuId, out var s) || !s.IsActive || !s.Product!.IsActive)
                .Select(l => new { l.SkuId, l.SkuCode, l.ProductName }).ToList();
            if (unavailable.Count > 0)
            {
                throw ApiException.Conflict("SKU_UNAVAILABLE", "Có sản phẩm đã ngừng bán. Hãy bỏ khỏi đơn rồi xác nhận lại.", unavailable);
            }

            // The server price is authoritative; a draft never fixes the price.
            var previousTotal = order.SubtotalVnd;
            var changed = false;
            foreach (var line in order.Lines)
            {
                var sku = skus[line.SkuId];
                if (line.UnitPriceVnd != sku.PriceVnd) changed = true;
                Snapshot(line, sku, line.Quantity);
            }
            order.SubtotalVnd = Total(order.Lines);
            order.DiscountVnd = 0;
            order.TotalVnd = order.SubtotalVnd;
            if (changed && request.AcceptedTotalVnd != order.SubtotalVnd)
            {
                // Persist the refreshed prices so GET /orders/{id} shows the new total to confirm.
                // An approved discount was made for the old prices and no longer applies.
                order.Version++;
                order.UpdatedAt = clock.GetUtcNow();
                CloseOpenApprovals(order, ApprovalStatus.Invalidated, "Giá sản phẩm đã thay đổi trước khi xác nhận.");
                audit.Add(actor.UserId, "order", order.Id, "PRICE_REFRESHED", null, new { previousTotal, newTotal = order.SubtotalVnd });
                throw new CommitThenFail(ApiException.Conflict("PRICE_CHANGED",
                    "Giá đã thay đổi. Kiểm tra tổng tiền mới rồi xác nhận lại.",
                    new { previousTotalVnd = previousTotal, newTotalVnd = order.SubtotalVnd, version = order.Version }));
            }

            // Apply an approved discount once, only if it was approved for exactly this order version and subtotal.
            var approval = order.ApprovalRequests.SingleOrDefault(a => a.Status == ApprovalStatus.Approved);
            if (approval is not null && approval.OrderVersion == order.Version && approval.SubtotalVnd == order.SubtotalVnd)
            {
                order.DiscountVnd = approval.DiscountVnd;
                order.TotalVnd = order.SubtotalVnd - approval.DiscountVnd;
                order.AppliedApprovalId = approval.Id;
                approval.Status = ApprovalStatus.Applied;
                approval.ClosedAt = clock.GetUtcNow();
            }
            CloseOpenApprovals(order, ApprovalStatus.Invalidated, "Đơn đã được xác nhận trước khi yêu cầu được duyệt hoặc nội dung đơn đã thay đổi.");

            // acceptedTotalVnd may be either the catalog subtotal or the discounted total the staff member saw.
            if (request.AcceptedTotalVnd is { } accepted && accepted != order.SubtotalVnd && accepted != order.TotalVnd)
            {
                throw ApiException.Conflict("PRICE_CHANGED", "Tổng tiền không khớp. Tải lại đơn và kiểm tra trước khi xác nhận.",
                    new { previousTotalVnd = accepted, newTotalVnd = order.TotalVnd, version = order.Version });
            }

            // Reserve every line or none: any failure rolls the whole transaction back.
            var shortages = new List<object>();
            foreach (var line in order.Lines.OrderBy(l => l.SkuId))
            {
                var qty = line.Quantity;
                var updated = await db.StockLevels
                    .Where(l => l.StoreId == order.StoreId && l.SkuId == line.SkuId && l.OnHand - l.Reserved >= qty)
                    .ExecuteUpdateAsync(s => s.SetProperty(l => l.Reserved, l => l.Reserved + qty), ct);
                if (updated == 0)
                {
                    var level = await db.StockLevels.AsNoTracking()
                        .SingleOrDefaultAsync(l => l.StoreId == order.StoreId && l.SkuId == line.SkuId, ct);
                    shortages.Add(new { line.SkuId, line.SkuCode, line.ProductName, requested = qty,
                        available = level is null ? 0 : level.OnHand - level.Reserved });
                }
            }
            if (shortages.Count > 0)
            {
                throw ApiException.Conflict("OUT_OF_STOCK", "Không đủ hàng khả dụng cho một số sản phẩm.", shortages);
            }

            order.Status = OrderStatus.Confirmed;
            order.ConfirmedAt = clock.GetUtcNow();
            audit.Add(actor.UserId, "order", order.Id, "CONFIRMED", null,
                new { order.SubtotalVnd, order.DiscountVnd, order.TotalVnd, approvalId = order.AppliedApprovalId });
        }, ct);

    public Task<string> CancelAsync(Actor actor, Guid orderId, CancelRequest request, CancellationToken ct)
    {
        var reason = request.Reason?.Trim();
        new Validator().Require(reason is { Length: >= 3 and <= 500 }, "reason", "Nhập lý do hủy (3–500 ký tự).").ThrowIfInvalid();
        return ExecuteAsync(actor, orderId, request.Version, null, null, null, async order =>
        {
            switch (order.Status, order.PaymentStatus)
            {
                case (OrderStatus.Draft, _):
                    break;
                case (OrderStatus.Confirmed, PaymentStatus.Unpaid):
                    await ReleaseReservationAsync(order, ct);
                    break;
                case (OrderStatus.Confirmed, _):
                    // No refund process in this release: an order with money attached cannot be cancelled.
                    throw ApiException.Conflict("ORDER_HAS_PAYMENT",
                        "Đơn đã có thanh toán hoặc đang chờ xác minh chuyển khoản nên không thể hủy.");
                default:
                    throw ApiException.Conflict("INVALID_STATE", "Đơn đã hoàn tất hoặc đã hủy.");
            }
            var now = clock.GetUtcNow();
            order.Status = OrderStatus.Cancelled;
            order.CancelledAt = now;
            order.CancelledById = actor.UserId;
            order.CancelReason = reason;
            CloseOpenApprovals(order, ApprovalStatus.Invalidated, "Đơn đã bị hủy.");
            audit.Add(actor.UserId, "order", order.Id, "CANCELLED", reason);
        }, ct);
    }

    public Task<string> PayAsync(Actor actor, Guid orderId, PaymentRequest request, string? idempotencyKey, CancellationToken ct)
    {
        if (!EnumText.TryParse<PaymentMethod>(request.Method, out var method))
        {
            throw ApiException.Field("method", "Phương thức thanh toán phải là CASH hoặc BANK_TRANSFER.");
        }
        return ExecuteAsync(actor, orderId, request.Version, "payment", idempotencyKey, new { method, request.AmountVnd }, order =>
        {
            RequireStatus(order, OrderStatus.Confirmed, "Chỉ thanh toán được đơn đã xác nhận.");
            if (order.PaymentStatus != PaymentStatus.Unpaid)
            {
                throw ApiException.Conflict("PAYMENT_EXISTS", "Đơn đã thanh toán hoặc đang chờ xác minh chuyển khoản.");
            }
            // Full payment, once: partial or excess amounts are rejected.
            if (request.AmountVnd is { } amount && amount != order.TotalVnd)
            {
                throw new ApiException(422, "AMOUNT_MISMATCH", "Số tiền phải đúng bằng tổng đơn.",
                    new Dictionary<string, string[]> { ["amountVnd"] = [$"Tổng đơn là {order.TotalVnd} VND."] });
            }
            var now = clock.GetUtcNow();
            var payment = new Payment
            {
                Id = Guid.NewGuid(),
                OrderId = order.Id,
                Method = method,
                AmountVnd = order.TotalVnd,
                CreatedById = actor.UserId,
                CreatedAt = now,
            };
            if (method == PaymentMethod.Cash)
            {
                // Cash: the staff member confirms the full amount was received; recorded as manual confirmation.
                payment.Status = PaymentRecordStatus.Succeeded;
                payment.VerifiedById = actor.UserId;
                payment.VerifiedAt = now;
                order.PaymentStatus = PaymentStatus.Paid;
            }
            else
            {
                // A QR code or screenshot never marks an order PAID; it waits for manual verification.
                payment.Status = PaymentRecordStatus.Pending;
                order.PaymentStatus = PaymentStatus.PendingVerification;
            }
            order.Payments.Add(payment);
            db.Payments.Add(payment);
            audit.Add(actor.UserId, "order", order.Id, method == PaymentMethod.Cash ? "PAID_CASH" : "TRANSFER_RECORDED",
                null, new { paymentId = payment.Id, payment.AmountVnd });
            return Task.CompletedTask;
        }, ct);
    }

    public Task<string> VerifyPaymentAsync(Actor actor, Guid orderId, VerifyPaymentRequest request, string? idempotencyKey, CancellationToken ct)
    {
        var reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
        new Validator()
            .Require(request.Approved is not null, "approved", "Chọn xác nhận hoặc từ chối.")
            .Require(request.Approved != false || reason is { Length: >= 3 }, "reason", "Nhập lý do từ chối (tối thiểu 3 ký tự).")
            .Require(reason is null || reason.Length <= 500, "reason", "Lý do tối đa 500 ký tự.")
            .ThrowIfInvalid();
        var approved = request.Approved!.Value;
        return ExecuteAsync(actor, orderId, request.Version, "verify", idempotencyKey, new { approved, reason }, order =>
        {
            RequireStatus(order, OrderStatus.Confirmed, "Đơn không ở trạng thái chờ thanh toán.");
            var pending = order.Payments.SingleOrDefault(p => p.Status == PaymentRecordStatus.Pending);
            if (order.PaymentStatus != PaymentStatus.PendingVerification || pending is null)
            {
                throw ApiException.Conflict("NO_PENDING_TRANSFER", "Đơn không có chuyển khoản chờ xác minh.");
            }
            var now = clock.GetUtcNow();
            pending.VerifiedById = actor.UserId;
            pending.VerifiedAt = now;
            if (approved)
            {
                pending.Status = PaymentRecordStatus.Succeeded;
                order.PaymentStatus = PaymentStatus.Paid;
            }
            else
            {
                pending.Status = PaymentRecordStatus.Rejected;
                pending.RejectReason = reason;
                order.PaymentStatus = PaymentStatus.Unpaid;
            }
            audit.Add(actor.UserId, "order", order.Id, approved ? "TRANSFER_VERIFIED" : "TRANSFER_REJECTED", reason,
                new { paymentId = pending.Id });
            return Task.CompletedTask;
        }, ct);
    }

    public Task<string> FulfillAsync(Actor actor, Guid orderId, FulfillRequest request, string? idempotencyKey, CancellationToken ct)
    {
        var input = (request.Lines ?? []).Select(l => new
        {
            l.SkuId,
            Serials = (l.Serials ?? []).Select(NormalizeSerial).Where(s => s.Length > 0).ToList(),
        }).ToList();
        var hashPayload = input.OrderBy(l => l.SkuId).Select(l => new { l.SkuId, Serials = l.Serials.Order().ToList() }).ToList();

        return ExecuteAsync(actor, orderId, request.Version, "fulfill", idempotencyKey, hashPayload, async order =>
        {
            RequireStatus(order, OrderStatus.Confirmed, "Chỉ bàn giao được đơn đã xác nhận.");
            if (order.PaymentStatus != PaymentStatus.Paid)
            {
                throw ApiException.Conflict("NOT_PAID", "Đơn chưa thanh toán đủ nên chưa thể bàn giao.");
            }

            var v = new Validator();
            var bySku = new Dictionary<Guid, List<string>>();
            for (var i = 0; i < input.Count; i++)
            {
                var line = input[i];
                if (line.SkuId is not { } skuId || order.Lines.All(l => l.SkuId != skuId))
                {
                    v.Add($"lines[{i}].skuId", "SKU không thuộc đơn hàng.");
                    continue;
                }
                if (!bySku.TryAdd(skuId, line.Serials)) v.Add($"lines[{i}].skuId", "SKU bị lặp trong yêu cầu.");
            }
            var allSerials = bySku.Values.SelectMany(s => s).ToList();
            foreach (var dup in allSerials.GroupBy(s => s).Where(g => g.Count() > 1))
            {
                v.Add("serials", $"Serial {dup.Key} bị nhập trùng.");
            }
            foreach (var line in order.Lines)
            {
                var serials = bySku.GetValueOrDefault(line.SkuId) ?? [];
                if (line.SerialTracked && serials.Count != line.Quantity)
                {
                    v.Add($"serials.{line.SkuCode}", $"{line.SkuCode} cần đúng {line.Quantity} serial (đã nhập {serials.Count}).");
                }
                if (!line.SerialTracked && serials.Count > 0)
                {
                    v.Add($"serials.{line.SkuCode}", $"{line.SkuCode} không quản lý serial.");
                }
            }
            v.ThrowIfInvalid();

            // Lock the device rows, then check: exists, same SKU and store, not sold.
            var units = allSerials.Count == 0 ? [] : await db.SerialUnits
                .FromSql($"SELECT * FROM serial_units WHERE serial = ANY({allSerials.ToArray()}) ORDER BY serial FOR UPDATE")
                .ToDictionaryAsync(u => u.Serial, ct);
            var problems = new List<object>();
            foreach (var line in order.Lines.Where(l => l.SerialTracked))
            {
                foreach (var serial in bySku[line.SkuId])
                {
                    var reason = !units.TryGetValue(serial, out var unit) ? "NOT_FOUND"
                        : unit.SkuId != line.SkuId ? "WRONG_SKU"
                        : unit.StoreId != order.StoreId ? "WRONG_STORE"
                        : unit.Status != SerialStatus.InStock ? "ALREADY_SOLD"
                        : null;
                    if (reason is not null) problems.Add(new { serial, line.SkuCode, reason });
                }
            }
            if (problems.Count > 0)
            {
                throw new ApiException(422, "SERIAL_INVALID",
                    "Serial không hợp lệ: không tồn tại, sai SKU, khác cửa hàng hoặc đã bán.", details: problems);
            }

            var now = clock.GetUtcNow();
            foreach (var line in order.Lines.OrderBy(l => l.SkuId))
            {
                var qty = line.Quantity;
                var updated = await db.StockLevels
                    .Where(l => l.StoreId == order.StoreId && l.SkuId == line.SkuId && l.Reserved >= qty && l.OnHand >= qty)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(l => l.OnHand, l => l.OnHand - qty)
                        .SetProperty(l => l.Reserved, l => l.Reserved - qty), ct);
                if (updated == 0)
                {
                    throw ApiException.Conflict("STOCK_INCONSISTENT", $"Số tồn của {line.SkuCode} không khớp lượng đã giữ. Báo quản lý đối soát tồn.");
                }
                if (!line.SerialTracked) continue;
                foreach (var serial in bySku[line.SkuId])
                {
                    var unit = units[serial];
                    unit.Status = SerialStatus.Sold;
                    unit.SoldAt = now;
                    var delivered = new OrderLineSerial
                    {
                        Id = Guid.NewGuid(), OrderLineId = line.Id, SerialUnitId = unit.Id, Serial = serial, DeliveredAt = now,
                    };
                    line.Serials.Add(delivered);
                    db.OrderLineSerials.Add(delivered);
                }
            }
            order.Status = OrderStatus.Completed;
            order.CompletedAt = now;
            audit.Add(actor.UserId, "order", order.Id, "COMPLETED", null, new { serials = allSerials });
        }, ct);
    }

    /// <summary>
    /// Manager hands an order to another staff member. Only the handler changes: createdBy and the
    /// credited salesStaffId stay as they were.
    /// </summary>
    public async Task<string> AssignAsync(Actor actor, Guid orderId, Guid? staffId, int? version, CancellationToken ct)
    {
        if (!actor.IsManager) throw ApiException.Forbidden();
        if (staffId is { } id && !await db.Users.AnyAsync(u => u.Id == id && u.StoreId == actor.StoreId && u.IsActive, ct))
        {
            throw ApiException.Field("staffId", "Nhân viên không tồn tại hoặc không thuộc cửa hàng.");
        }
        return await ExecuteAsync(actor, orderId, version, null, null, null, order =>
        {
            if (order.Status is OrderStatus.Completed or OrderStatus.Cancelled)
            {
                throw ApiException.Conflict("INVALID_STATE", "Không giao lại đơn đã hoàn tất hoặc đã hủy.");
            }
            var previous = order.AssignedToId;
            order.AssignedToId = staffId;
            // The approval is bound to the order version, which this change bumps.
            CloseOpenApprovals(order, ApprovalStatus.Invalidated, "Đơn được giao lại sau khi gửi yêu cầu.");
            if (staffId is { } to && to != previous)
            {
                notify.Add(to, NotificationType.OrderAssigned, $"Bạn được giao đơn {order.Code}",
                    "Quản lý đã giao đơn này cho bạn xử lý.", order.Id);
            }
            if (previous is { } from && from != staffId)
            {
                notify.Add(from, NotificationType.OrderUnassigned, $"Đơn {order.Code} đã được giao cho người khác",
                    "Bạn không còn là người xử lý đơn này.", order.Id);
            }
            audit.Add(actor.UserId, "order", order.Id, "ASSIGNED", null, new { previous, assignedTo = staffId });
            return Task.CompletedTask;
        }, ct);
    }

    public async Task<OrderDto> GetAsync(Actor actor, Guid orderId, CancellationToken ct)
    {
        var order = await LoadAsync(OrderAccess.Visible(db.Orders.AsNoTracking(), actor), orderId, ct)
            ?? throw ApiException.NotFound("Không tìm thấy đơn hàng.");
        return OrderMapper.ToDto(order);
    }

    public static string NormalizeSerial(string? serial) => (serial ?? "").Trim().ToUpperInvariant();

    private async Task<string> ExecuteAsync(Actor actor, Guid orderId, int? version, string? operation, string? idempotencyKey,
        object? hashPayload, Func<Order, Task> mutate, CancellationToken ct)
    {
        new Validator().Require(version is > 0, "version", "Thiếu phiên bản đơn (version).").ThrowIfInvalid();
        string? requestHash = null;
        string? operationName = null;
        if (operation is not null)
        {
            var key = idempotencyKey?.Trim();
            if (key is null || key.Length is < 8 or > 200)
            {
                throw ApiException.BadRequest("IDEMPOTENCY_KEY_REQUIRED", "Thiếu header Idempotency-Key hợp lệ (8–200 ký tự).");
            }
            idempotencyKey = key;
            operationName = $"{operation}:{orderId}";
            requestHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(hashPayload, Json.Options))));
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM orders WHERE id = {orderId} FOR UPDATE", ct);
        var order = await LoadAsync(db.Orders, orderId, ct);
        if (order is null || !OrderAccess.CanSee(order, actor)) throw ApiException.NotFound("Không tìm thấy đơn hàng.");

        if (operationName is not null)
        {
            // Checked after taking the order lock, so a concurrent duplicate waits and then replays.
            var previous = await db.IdempotencyRecords.AsNoTracking().SingleOrDefaultAsync(r =>
                r.UserId == actor.UserId && r.Operation == operationName && r.Key == idempotencyKey, ct);
            if (previous is not null)
            {
                if (previous.RequestHash != requestHash)
                {
                    throw new ApiException(422, "IDEMPOTENCY_KEY_REUSED", "Idempotency-Key đã dùng cho một yêu cầu khác.");
                }
                return previous.ResponseJson;
            }
        }

        if (order.Version != version)
        {
            throw ApiException.Conflict("VERSION_CONFLICT", "Đơn đã được cập nhật ở nơi khác. Hãy tải lại đơn.",
                new { currentVersion = order.Version });
        }

        try
        {
            await mutate(order);
        }
        catch (CommitThenFail fail)
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            throw fail.Error;
        }

        order.Version++;
        order.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        var json = JsonSerializer.Serialize(OrderMapper.ToDto(order), Json.Options);
        if (operationName is not null)
        {
            // Stored in the same transaction as the business decision.
            db.IdempotencyRecords.Add(new IdempotencyRecord
            {
                Id = Guid.NewGuid(),
                UserId = actor.UserId,
                Operation = operationName,
                Key = idempotencyKey!,
                RequestHash = requestHash!,
                StatusCode = 200,
                ResponseJson = json,
                CreatedAt = clock.GetUtcNow(),
            });
            await db.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
        return json;
    }

    private static Task<Order?> LoadAsync(IQueryable<Order> orders, Guid id, CancellationToken ct) =>
        orders.Include(o => o.Customer)
            .Include(o => o.Lines).ThenInclude(l => l.Serials)
            .Include(o => o.Payments)
            .Include(o => o.ApprovalRequests)
            .AsSplitQuery()
            .SingleOrDefaultAsync(o => o.Id == id, ct);

    private async Task ReleaseReservationAsync(Order order, CancellationToken ct)
    {
        foreach (var line in order.Lines.OrderBy(l => l.SkuId))
        {
            var qty = line.Quantity;
            var updated = await db.StockLevels
                .Where(l => l.StoreId == order.StoreId && l.SkuId == line.SkuId && l.Reserved >= qty)
                .ExecuteUpdateAsync(s => s.SetProperty(l => l.Reserved, l => l.Reserved - qty), ct);
            if (updated == 0)
            {
                throw ApiException.Conflict("STOCK_INCONSISTENT", $"Lượng giữ của {line.SkuCode} không khớp. Báo quản lý đối soát tồn.");
            }
        }
    }

    private static void RequireStatus(Order order, OrderStatus expected, string message)
    {
        if (order.Status != expected) throw ApiException.Conflict("INVALID_STATE", message, new { status = order.Status });
    }

    private async Task<List<(Sku Sku, int Quantity)>> ResolveLinesAsync(List<OrderItemInput>? items, CancellationToken ct)
    {
        var v = new Validator();
        items ??= [];
        if (items.Count == 0) v.Add("items", "Đơn cần ít nhất một sản phẩm.");
        if (items.Count > MaxLines) v.Add("items", $"Tối đa {MaxLines} dòng sản phẩm.");
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i]?.SkuId is null) v.Add($"items[{i}].skuId", "Thiếu SKU.");
            if (items[i]?.Quantity is not (>= 1 and <= MaxQuantity)) v.Add($"items[{i}].quantity", $"Số lượng từ 1 đến {MaxQuantity}.");
        }
        foreach (var dup in items.Where(x => x?.SkuId is not null).GroupBy(x => x.SkuId).Where(g => g.Count() > 1))
        {
            v.Add("items", $"SKU {dup.Key} bị lặp; hãy gộp số lượng.");
        }
        v.ThrowIfInvalid();

        var ids = items.Select(x => x.SkuId!.Value).ToList();
        var skus = await db.Skus.Include(s => s.Product).Where(s => ids.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct);
        for (var i = 0; i < items.Count; i++)
        {
            if (!skus.TryGetValue(items[i].SkuId!.Value, out var sku) || !sku.IsActive || !sku.Product!.IsActive)
            {
                v.Add($"items[{i}].skuId", "SKU không tồn tại hoặc đã ngừng bán.");
            }
        }
        v.ThrowIfInvalid();
        return items.Select(x => (skus[x.SkuId!.Value], x.Quantity!.Value)).ToList();
    }

    private async Task<Guid?> ResolveCustomerAsync(Guid? customerId, CancellationToken ct)
    {
        if (customerId is null) return null; // walk-in customer
        if (!await db.Customers.AnyAsync(c => c.Id == customerId, ct))
        {
            throw ApiException.Field("customerId", "Khách hàng không tồn tại.");
        }
        return customerId;
    }

    private void ReplaceLines(Order order, List<(Sku Sku, int Quantity)> lines)
    {
        foreach (var old in order.Lines.ToList())
        {
            order.Lines.Remove(old);
            db.OrderLines.Remove(old);
        }
        var position = 0;
        foreach (var (sku, quantity) in lines)
        {
            var line = new OrderLine
            {
                Id = Guid.NewGuid(), OrderId = order.Id, Position = position++, SkuId = sku.Id,
                SkuCode = sku.Code, SkuName = sku.Name, ProductName = sku.Product!.Name,
            };
            Snapshot(line, sku, quantity);
            order.Lines.Add(line);
            if (db.Entry(order).State != EntityState.Added) db.OrderLines.Add(line);
        }
        order.SubtotalVnd = Total(order.Lines);
        order.DiscountVnd = 0;
        order.TotalVnd = order.SubtotalVnd;
    }

    /// <summary>Copies name, SKU, price and warranty into the line so catalog edits never rewrite history.</summary>
    private static void Snapshot(OrderLine line, Sku sku, int quantity)
    {
        line.SkuCode = sku.Code;
        line.SkuName = sku.Name;
        line.ProductName = sku.Product!.Name;
        line.Quantity = quantity;
        line.UnitPriceVnd = sku.PriceVnd;
        line.LineTotalVnd = checked(sku.PriceVnd * quantity);
        line.SerialTracked = sku.SerialTracked;
        line.WarrantyMonths = sku.WarrantyMonths;
        line.WarrantyPolicy = sku.WarrantyPolicy;
    }

    private static long Total(IEnumerable<OrderLine> lines) => lines.Aggregate(0L, (sum, l) => checked(sum + l.LineTotalVnd));
}
