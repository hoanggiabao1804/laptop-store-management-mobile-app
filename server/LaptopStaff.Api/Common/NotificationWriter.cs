using LaptopStaff.Api.Data;

namespace LaptopStaff.Api.Common;

public sealed class NotificationWriter(StoreDbContext db, TimeProvider clock)
{
    /// <summary>Adds a notification to the current unit of work; saved with the business change.</summary>
    public void Add(Guid userId, NotificationType type, string title, string body, Guid? orderId = null, Guid? approvalRequestId = null)
    {
        db.Notifications.Add(new Notification
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Type = type,
            Title = title.Length > 200 ? title[..200] : title,
            Body = body.Length > 1000 ? body[..1000] : body,
            OrderId = orderId,
            ApprovalRequestId = approvalRequestId,
            CreatedAt = clock.GetUtcNow(),
        });
    }
}
