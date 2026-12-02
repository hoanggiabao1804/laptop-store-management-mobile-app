using System.Security.Claims;
using LaptopStaff.Api.Common;
using LaptopStaff.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LaptopStaff.Api.Modules.Notifications;

public sealed record NotificationDto(Guid Id, NotificationType Type, string Title, string Body, Guid? OrderId,
    Guid? ApprovalRequestId, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt);

public sealed record NotificationPage(IReadOnlyList<NotificationDto> Items, int Page, int PageSize, int Total, int UnreadCount,
    DateTimeOffset ServerTime);

/// <summary>
/// F17 — internal inbox for assignments and approval results. The app polls it (no push in this release).
/// Notifications are written in the same transaction as the business change that caused them, and only to
/// people who can already see the order, so they never leak data.
/// </summary>
public static class NotificationEndpoints
{
    public static void MapNotifications(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/me/notifications").WithTags("Notifications");

        group.MapGet("/", async (ClaimsPrincipal principal, StoreDbContext db, TimeProvider clock, bool? unreadOnly,
            DateTimeOffset? after, int? page, int? pageSize, CancellationToken ct) =>
        {
            var actor = Actor.From(principal);
            var (p, size) = Paging.Normalize(page, pageSize);
            var mine = db.Notifications.AsNoTracking().Where(n => n.UserId == actor.UserId);
            var query = mine;
            if (unreadOnly == true) query = query.Where(n => n.ReadAt == null);
            if (after is { } since)
            {
                var sinceUtc = since.ToUniversalTime();
                query = query.Where(n => n.CreatedAt > sinceUtc);
            }
            var total = await query.CountAsync(ct);
            var items = await query.OrderByDescending(n => n.CreatedAt).ThenBy(n => n.Id).Skip((p - 1) * size).Take(size)
                .Select(n => new NotificationDto(n.Id, n.Type, n.Title, n.Body, n.OrderId, n.ApprovalRequestId, n.CreatedAt, n.ReadAt))
                .ToListAsync(ct);
            var unread = await mine.CountAsync(n => n.ReadAt == null, ct);
            return new NotificationPage(items, p, size, total, unread, clock.GetUtcNow());
        }).WithSummary("Hộp thông báo của chính mình; dùng `after=serverTime` lần trước để polling.");

        group.MapPost("/{id:guid}/read", async (Guid id, ClaimsPrincipal principal, StoreDbContext db, TimeProvider clock,
            CancellationToken ct) =>
        {
            var actor = Actor.From(principal);
            var now = clock.GetUtcNow();
            var exists = await db.Notifications.AnyAsync(n => n.Id == id && n.UserId == actor.UserId, ct);
            if (!exists) throw ApiException.NotFound("Không tìm thấy thông báo.");
            await db.Notifications.Where(n => n.Id == id && n.UserId == actor.UserId && n.ReadAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now), ct);
            return Results.NoContent();
        });

        group.MapPost("/read-all", async (ClaimsPrincipal principal, StoreDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var actor = Actor.From(principal);
            var now = clock.GetUtcNow();
            var count = await db.Notifications.Where(n => n.UserId == actor.UserId && n.ReadAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now), ct);
            return new { marked = count };
        });
    }
}
