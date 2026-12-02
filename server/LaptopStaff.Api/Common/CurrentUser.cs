using System.Security.Claims;
using System.Text.Json;
using LaptopStaff.Api.Data;

namespace LaptopStaff.Api.Common;

public static class AppClaims
{
    public const string Subject = "sub";
    public const string Store = "store";
    public const string Role = "role";
    public const string SecurityStamp = "sstamp";
}

/// <summary>
/// Identity of the caller, taken only from the validated access token. Client-sent createdBy,
/// role or storeId values are never trusted.
/// </summary>
public sealed record Actor(Guid UserId, Guid StoreId, StaffRole Role)
{
    public bool IsManager => Role is StaffRole.Manager or StaffRole.Admin;

    public static Actor From(ClaimsPrincipal principal)
    {
        if (Guid.TryParse(principal.FindFirstValue(AppClaims.Subject), out var userId) &&
            Guid.TryParse(principal.FindFirstValue(AppClaims.Store), out var storeId) &&
            EnumText.TryParse<StaffRole>(principal.FindFirstValue(AppClaims.Role), out var role))
        {
            return new Actor(userId, storeId, role);
        }
        throw new ApiException(401, "UNAUTHORIZED", "Phiên đăng nhập không hợp lệ.");
    }
}

public sealed class AuditWriter(StoreDbContext db, TimeProvider clock)
{
    /// <summary>Adds an audit entry to the current unit of work; saved with the business change.</summary>
    public void Add(Guid? actorId, string entityType, object entityId, string action, string? reason = null, object? data = null)
    {
        db.AuditLogs.Add(new AuditLog
        {
            ActorId = actorId,
            At = clock.GetUtcNow(),
            EntityType = entityType,
            EntityId = entityId.ToString()!,
            Action = action,
            Reason = reason,
            DataJson = data is null ? null : JsonSerializer.Serialize(data, Json.Options),
        });
    }
}
