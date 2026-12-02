using System.Security.Claims;
using LaptopStaff.Api.Common;
using LaptopStaff.Api.Data;
using LaptopStaff.Api.Modules.Orders;
using Microsoft.EntityFrameworkCore;

namespace LaptopStaff.Api.Modules.Me;

public sealed record SalesSummaryDto(DateTimeOffset From, DateTimeOffset To, int OrdersCompleted, int CompletedOrders,
    long RevenueVnd, int ItemsSold, long AverageOrderVnd, int ConfirmedOpen, int Drafts, int Cancelled);

public sealed record WarrantyDto(string Serial, string ProductName, string SkuName, string SkuCode, Guid OrderId, string OrderCode,
    string CustomerName, DateTimeOffset DeliveredAt, int WarrantyMonths, DateTimeOffset WarrantyEndsAt, string Status,
    int DaysRemaining, string? WarrantyPolicy);

public static class SalesAndWarrantyEndpoints
{
    /// <summary>Business day boundaries use Vietnam time (UTC+7, no daylight saving).</summary>
    public static readonly TimeSpan StoreOffset = TimeSpan.FromHours(7);

    public static void MapSalesAndWarranty(this IEndpointRouteBuilder app)
    {
        app.MapGet("/me/sales-summary", async (ClaimsPrincipal principal, StoreDbContext db, TimeProvider clock,
            DateOnly? from, DateOnly? to, CancellationToken ct) =>
        {
            var actor = Actor.From(principal);
            var localNow = clock.GetUtcNow().ToOffset(StoreOffset);
            var start = from ?? new DateOnly(localNow.Year, localNow.Month, 1);
            var endInclusive = to ?? DateOnly.FromDateTime(localNow.DateTime);
            if (endInclusive < start) throw ApiException.Field("to", "Ngày kết thúc phải sau ngày bắt đầu.");
            if (endInclusive.DayNumber - start.DayNumber > 366) throw ApiException.Field("from", "Khoảng thời gian tối đa 366 ngày.");
            // PostgreSQL timestamptz parameters must be UTC.
            var fromAt = new DateTimeOffset(start.ToDateTime(TimeOnly.MinValue), StoreOffset).ToUniversalTime();
            var toAt = new DateTimeOffset(endInclusive.AddDays(1).ToDateTime(TimeOnly.MinValue), StoreOffset).ToUniversalTime();

            // Only the caller's own results: credited sales staff, own store. Never other staff's orders.
            var mine = db.Orders.AsNoTracking().Where(o => o.StoreId == actor.StoreId && o.SalesStaffId == actor.UserId);
            var completed = mine.Where(o => o.Status == OrderStatus.Completed && o.CompletedAt >= fromAt && o.CompletedAt < toAt);
            var count = await completed.CountAsync(ct);
            var revenue = await completed.SumAsync(o => (long?)o.TotalVnd, ct) ?? 0;
            var items = await completed.SelectMany(o => o.Lines).SumAsync(l => (int?)l.Quantity, ct) ?? 0;
            var open = await mine.CountAsync(o => o.Status == OrderStatus.Confirmed, ct);
            var drafts = await mine.CountAsync(o => o.Status == OrderStatus.Draft, ct);
            var cancelled = await mine.CountAsync(o => o.Status == OrderStatus.Cancelled && o.CancelledAt >= fromAt && o.CancelledAt < toAt, ct);
            return new SalesSummaryDto(fromAt.ToOffset(StoreOffset), toAt.ToOffset(StoreOffset), count, count, revenue, items, count == 0 ? 0 : revenue / count, open, drafts, cancelled);
        }).WithTags("Me").WithSummary("Kết quả bán hàng cá nhân (mặc định tháng hiện tại, giờ Việt Nam).");

        app.MapGet("/warranties/lookup", async (string? serial, ClaimsPrincipal principal, StoreDbContext db, TimeProvider clock,
            CancellationToken ct) =>
        {
            var actor = Actor.From(principal);
            var value = OrderService.NormalizeSerial(serial);
            if (value.Length == 0) throw ApiException.Field("serial", "Nhập hoặc quét serial.");

            // Only serials delivered in orders the caller may see; anything else looks like "not found".
            var visible = OrderAccess.Visible(db.Orders.AsNoTracking(), actor);
            var hit = await (
                from s in db.OrderLineSerials.AsNoTracking()
                join l in db.OrderLines on s.OrderLineId equals l.Id
                join o in visible on l.OrderId equals o.Id
                where s.Serial == value
                select new
                {
                    s.Serial, l.ProductName, l.SkuName, l.SkuCode, OrderId = o.Id, o.Number,
                    CustomerName = o.Customer != null ? o.Customer.FullName : OrderMapper.WalkInCustomer,
                    s.DeliveredAt, l.WarrantyMonths, l.WarrantyPolicy,
                }).SingleOrDefaultAsync(ct)
                ?? throw ApiException.NotFound("Không tìm thấy serial trong các đơn bạn được phép xem.");

            var endsAt = hit.DeliveredAt.ToOffset(StoreOffset).AddMonths(hit.WarrantyMonths);
            var now = clock.GetUtcNow();
            var remaining = Math.Max(0, (int)Math.Ceiling((endsAt - now).TotalDays));
            return new WarrantyDto(hit.Serial, hit.ProductName, hit.SkuName, hit.SkuCode, hit.OrderId, $"DH{hit.Number:D6}",
                hit.CustomerName, hit.DeliveredAt, hit.WarrantyMonths, endsAt, endsAt > now ? "ACTIVE" : "EXPIRED", remaining,
                hit.WarrantyPolicy);
        }).WithTags("Warranty").WithSummary("Tra bảo hành theo serial trong các đơn được phép xem.");
    }
}
