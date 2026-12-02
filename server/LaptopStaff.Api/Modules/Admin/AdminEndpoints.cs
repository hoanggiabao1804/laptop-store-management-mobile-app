using System.Security.Claims;
using LaptopStaff.Api.Common;
using LaptopStaff.Api.Data;
using LaptopStaff.Api.Modules.Auth;
using LaptopStaff.Api.Modules.Orders;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LaptopStaff.Api.Modules.Admin;

public sealed record AdminUserDto(Guid Id, string Username, string DisplayName, StaffRole Role, bool IsActive,
    DateTimeOffset? LockoutEnd, DateTimeOffset CreatedAt);
public sealed record LockUserRequest(string? Reason);
public sealed record ResetPasswordRequest(string? NewPassword);
public sealed record AssignOrderRequest(Guid? StaffId, int? Version);
public sealed record StaleOrderDto(Guid Id, string Code, Guid CreatedById, string CreatedByName, Guid? AssignedToId,
    long TotalVnd, PaymentStatus PaymentStatus, DateTimeOffset? ConfirmedAt, double HoursSinceConfirmed);
public sealed record StockRowDto(Guid SkuId, string SkuCode, bool SerialTracked, int OnHand, int Reserved,
    int ExpectedReserved, int? InStockSerials, bool Consistent);
public sealed record AuditDto(long Id, Guid? ActorId, DateTimeOffset At, string EntityType, string EntityId, string Action,
    string? Reason, string? Data);

/// <summary>
/// Minimal store-manager tool (via Swagger/HTTP client). Staff accounts never get these rights.
/// </summary>
public static class AdminEndpoints
{
    public static void MapAdmin(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/admin").WithTags("Admin").RequireAuthorization(AuthSetup.ManagerPolicy);

        admin.MapGet("/users", async (ClaimsPrincipal principal, StoreDbContext db, CancellationToken ct) =>
        {
            var actor = Actor.From(principal);
            return new
            {
                items = await db.Users.AsNoTracking().Where(u => u.StoreId == actor.StoreId).OrderBy(u => u.Username)
                    .Select(u => new AdminUserDto(u.Id, u.Username, u.DisplayName, u.Role, u.IsActive, u.LockoutEnd, u.CreatedAt))
                    .ToListAsync(ct),
            };
        });

        admin.MapPost("/users/{id:guid}/lock", async (Guid id, LockUserRequest request, ClaimsPrincipal principal,
            StoreDbContext db, AuthService auth, AuditWriter audit, TimeProvider clock, CancellationToken ct) =>
        {
            var actor = Actor.From(principal);
            var reason = request.Reason?.Trim();
            new Validator().Require(reason is { Length: >= 3 and <= 500 }, "reason", "Nhập lý do khóa (3–500 ký tự).").ThrowIfInvalid();
            if (id == actor.UserId) throw ApiException.Conflict("CANNOT_LOCK_SELF", "Không thể tự khóa tài khoản của mình.");
            var user = await FindStoreUser(db, actor, id, ct);
            user.IsActive = false;
            await auth.RevokeAllSessionsAsync(user.Id, clock.GetUtcNow(), ct);
            audit.Add(actor.UserId, "user", user.Id, "DISABLED", reason);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        admin.MapPost("/users/{id:guid}/unlock", async (Guid id, ClaimsPrincipal principal, StoreDbContext db,
            AuditWriter audit, CancellationToken ct) =>
        {
            var actor = Actor.From(principal);
            var user = await FindStoreUser(db, actor, id, ct);
            user.IsActive = true;
            user.LockoutEnd = null;
            user.FailedLoginCount = 0;
            audit.Add(actor.UserId, "user", user.Id, "ENABLED");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        admin.MapPost("/users/{id:guid}/reset-password", async (Guid id, ResetPasswordRequest request, ClaimsPrincipal principal,
            StoreDbContext db, AuthService auth, IPasswordHasher<StaffUser> hasher, AuditWriter audit, TimeProvider clock,
            CancellationToken ct) =>
        {
            var actor = Actor.From(principal);
            var v = new Validator();
            AuthService.ValidateNewPassword(v, request.NewPassword);
            v.ThrowIfInvalid();
            var user = await FindStoreUser(db, actor, id, ct);
            user.PasswordHash = hasher.HashPassword(user, request.NewPassword!);
            user.PasswordChangedAt = clock.GetUtcNow();
            await auth.RevokeAllSessionsAsync(user.Id, clock.GetUtcNow(), ct);
            audit.Add(actor.UserId, "user", user.Id, "PASSWORD_RESET");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        admin.MapGet("/orders/stale", async (ClaimsPrincipal principal, StoreDbContext db, TimeProvider clock,
            int? olderThanHours, CancellationToken ct) =>
        {
            var actor = Actor.From(principal);
            var now = clock.GetUtcNow();
            var cutoff = now.AddHours(-Math.Clamp(olderThanHours ?? 24, 0, 24 * 90));
            var rows = await db.Orders.AsNoTracking()
                .Where(o => o.StoreId == actor.StoreId && o.Status == OrderStatus.Confirmed && o.ConfirmedAt <= cutoff)
                .OrderBy(o => o.ConfirmedAt)
                .Select(o => new { o.Id, o.Number, o.CreatedById, Name = o.CreatedBy!.DisplayName, o.AssignedToId, o.TotalVnd,
                    o.PaymentStatus, o.ConfirmedAt })
                .ToListAsync(ct);
            return new
            {
                items = rows.Select(o => new StaleOrderDto(o.Id, $"DH{o.Number:D6}", o.CreatedById, o.Name, o.AssignedToId, o.TotalVnd,
                    o.PaymentStatus, o.ConfirmedAt, Math.Round((now - o.ConfirmedAt!.Value).TotalHours, 1))).ToList(),
            };
        }).WithSummary("Đơn đã xác nhận còn giữ hàng lâu (mặc định > 24 giờ) để kiểm tra/hủy thủ công.");

        admin.MapPost("/orders/{id:guid}/assign", async (Guid id, AssignOrderRequest request, ClaimsPrincipal principal,
            OrderService service, CancellationToken ct) =>
            Results.Content(await service.AssignAsync(Actor.From(principal), id, request.StaffId, request.Version, ct),
                "application/json; charset=utf-8"))
            .WithSummary("Giao người xử lý đơn; không đổi người tạo hay người được ghi nhận doanh số.");

        admin.MapGet("/approval-requests", (ClaimsPrincipal principal, OrderService service, string? status, int? page, int? pageSize,
            CancellationToken ct) =>
        {
            ApprovalStatus? filter = null;
            if (!string.IsNullOrWhiteSpace(status))
            {
                if (!EnumText.TryParse<ApprovalStatus>(status, out var parsed)) throw ApiException.Field("status", "Trạng thái không hợp lệ.");
                filter = parsed;
            }
            return service.ListStoreApprovalsAsync(Actor.From(principal), filter, page, pageSize, ct);
        }).WithSummary("F16: yêu cầu giảm giá của cửa hàng (lọc status=PENDING để duyệt).");

        admin.MapPost("/approval-requests/{id:guid}/approve", (Guid id, ReviewApprovalInput request, ClaimsPrincipal principal,
            OrderService service, CancellationToken ct) =>
            service.ReviewDiscountAsync(Actor.From(principal), id, true, request, ct))
            .WithSummary("Duyệt: gửi lại orderVersion và discountVnd đã xem; đơn đổi sau khi gửi yêu cầu → 409 APPROVAL_STALE.");

        admin.MapPost("/approval-requests/{id:guid}/reject", (Guid id, ReviewApprovalInput request, ClaimsPrincipal principal,
            OrderService service, CancellationToken ct) =>
            service.ReviewDiscountAsync(Actor.From(principal), id, false, request, ct))
            .WithSummary("Từ chối kèm ghi chú bắt buộc.");

        admin.MapGet("/stock/reconciliation", async (ClaimsPrincipal principal, StoreDbContext db, bool? onlyMismatches,
            CancellationToken ct) =>
        {
            var actor = Actor.From(principal);
            var levels = await db.StockLevels.AsNoTracking().Where(l => l.StoreId == actor.StoreId)
                .Select(l => new { l.SkuId, l.Sku!.Code, l.Sku.SerialTracked, l.OnHand, l.Reserved }).ToListAsync(ct);
            var expectedReserved = await db.OrderLines.AsNoTracking()
                .Join(db.Orders, l => l.OrderId, o => o.Id, (l, o) => new { l.SkuId, l.Quantity, o.Status, o.StoreId })
                .Where(x => x.StoreId == actor.StoreId && x.Status == OrderStatus.Confirmed)
                .GroupBy(x => x.SkuId).Select(g => new { SkuId = g.Key, Qty = g.Sum(x => x.Quantity) })
                .ToDictionaryAsync(x => x.SkuId, x => x.Qty, ct);
            var serials = await db.SerialUnits.AsNoTracking()
                .Where(s => s.StoreId == actor.StoreId && s.Status == SerialStatus.InStock)
                .GroupBy(s => s.SkuId).Select(g => new { SkuId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.SkuId, x => x.Count, ct);
            var rows = levels.Select(l =>
            {
                var expected = expectedReserved.GetValueOrDefault(l.SkuId);
                int? inStock = l.SerialTracked ? serials.GetValueOrDefault(l.SkuId) : null;
                var ok = l.Reserved == expected && (inStock is null || inStock == l.OnHand);
                return new StockRowDto(l.SkuId, l.Code, l.SerialTracked, l.OnHand, l.Reserved, expected, inStock, ok);
            }).Where(r => onlyMismatches != true || !r.Consistent).OrderBy(r => r.SkuCode).ToList();
            return new { consistent = rows.All(r => r.Consistent), items = rows };
        }).WithSummary("Đối soát: reserved = tổng đơn CONFIRMED; onHand = số serial còn trong kho (SKU có serial).");

        admin.MapGet("/audit", async (StoreDbContext db, string? entityType, string? entityId, int? take, CancellationToken ct) =>
        {
            var query = db.AuditLogs.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(entityType)) query = query.Where(a => a.EntityType == entityType);
            if (!string.IsNullOrWhiteSpace(entityId)) query = query.Where(a => a.EntityId == entityId);
            return new
            {
                items = await query.OrderByDescending(a => a.Id).Take(Math.Clamp(take ?? 100, 1, 500))
                    .Select(a => new AuditDto(a.Id, a.ActorId, a.At, a.EntityType, a.EntityId, a.Action, a.Reason, a.DataJson))
                    .ToListAsync(ct),
            };
        });
    }

    private static async Task<StaffUser> FindStoreUser(StoreDbContext db, Actor actor, Guid id, CancellationToken ct)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == id && u.StoreId == actor.StoreId, ct)
            ?? throw ApiException.NotFound("Không tìm thấy nhân viên.");
        if (user.Role == StaffRole.Admin && actor.Role != StaffRole.Admin) throw ApiException.Forbidden();
        return user;
    }
}
