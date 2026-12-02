using System.Security.Claims;
using LaptopStaff.Api.Common;
using LaptopStaff.Api.Data;
using LaptopStaff.Api.Modules.Catalog;
using LaptopStaff.Api.Modules.Orders;
using Microsoft.EntityFrameworkCore;

namespace LaptopStaff.Api.Modules.Customers;

public sealed record CustomerDto(Guid Id, string FullName, string Phone, string? Email, DateTimeOffset CreatedAt);
public sealed record CreateCustomerRequest(string? FullName, string? Phone, string? Email);

/// <summary>
/// Shared, minimal customer data for selling: look up by phone and create. No edit, delete or full
/// export in this release; purchase history only lists orders the caller may see.
/// </summary>
public static class CustomerEndpoints
{
    private const int MinLookupDigits = 4;
    private const int MaxLookupResults = 10;

    public static void MapCustomers(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/customers").WithTags("Customers");

        group.MapGet("/lookup", async (string? phone, StoreDbContext db, CancellationToken ct) =>
        {
            var digits = Validator.DigitsOnly(phone);
            if (digits.StartsWith("84") && digits.Length == 11) digits = "0" + digits[2..];
            if (digits.Length < MinLookupDigits)
            {
                throw ApiException.Field("phone", $"Nhập ít nhất {MinLookupDigits} chữ số điện thoại.");
            }
            var exact = Validator.NormalizePhone(digits);
            var query = db.Customers.AsNoTracking();
            query = exact is not null
                ? query.Where(c => c.Phone == exact)
                : query.Where(c => EF.Functions.Like(c.Phone, Like.Prefix(digits)));
            var items = await query.OrderBy(c => c.Phone).Take(MaxLookupResults)
                .Select(c => new CustomerDto(c.Id, c.FullName, c.Phone, c.Email, c.CreatedAt)).ToListAsync(ct);
            return new { items };
        }).WithSummary("Tra khách theo số điện thoại (đủ số hoặc tối thiểu 4 số đầu, tối đa 10 kết quả).");

        group.MapPost("/", async (CreateCustomerRequest request, ClaimsPrincipal principal, StoreDbContext db,
            AuditWriter audit, TimeProvider clock, CancellationToken ct) =>
        {
            var actor = Actor.From(principal);
            var name = request.FullName?.Trim();
            var phone = Validator.NormalizePhone(request.Phone);
            var email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim().ToLowerInvariant();
            new Validator()
                .Require(!string.IsNullOrEmpty(name) && name.Length <= 200, "fullName", "Nhập họ tên (tối đa 200 ký tự).")
                .Require(phone is not null, "phone", "Số điện thoại di động Việt Nam không hợp lệ.")
                .Require(email is null || (Validator.IsEmail(email) && email.Length <= 200), "email", "Email không hợp lệ.")
                .ThrowIfInvalid();

            var existing = await db.Customers.AsNoTracking().SingleOrDefaultAsync(c => c.Phone == phone, ct);
            if (existing is not null)
            {
                throw ApiException.Conflict("CUSTOMER_EXISTS", "Số điện thoại đã có hồ sơ khách hàng.",
                    new CustomerDto(existing.Id, existing.FullName, existing.Phone, existing.Email, existing.CreatedAt));
            }

            var customer = new Customer
            {
                Id = Guid.NewGuid(), FullName = name!, Phone = phone!, Email = email,
                CreatedAt = clock.GetUtcNow(), CreatedById = actor.UserId,
            };
            db.Customers.Add(customer);
            audit.Add(actor.UserId, "customer", customer.Id, "CREATED");
            await db.SaveChangesAsync(ct);
            var dto = new CustomerDto(customer.Id, customer.FullName, customer.Phone, customer.Email, customer.CreatedAt);
            return Results.Created($"/customers/{customer.Id}", dto);
        });

        group.MapGet("/{id:guid}", async (Guid id, StoreDbContext db, CancellationToken ct) =>
            await db.Customers.AsNoTracking().Where(c => c.Id == id)
                .Select(c => new CustomerDto(c.Id, c.FullName, c.Phone, c.Email, c.CreatedAt))
                .SingleOrDefaultAsync(ct) ?? throw ApiException.NotFound("Không tìm thấy khách hàng."));

        group.MapGet("/{id:guid}/orders", async (Guid id, ClaimsPrincipal principal, StoreDbContext db, CancellationToken ct) =>
        {
            var actor = Actor.From(principal);
            if (!await db.Customers.AnyAsync(c => c.Id == id, ct)) throw ApiException.NotFound("Không tìm thấy khách hàng.");
            var orders = await OrderAccess.Visible(db.Orders.AsNoTracking(), actor)
                .Where(o => o.CustomerId == id)
                .OrderByDescending(o => o.CreatedAt).Take(50)
                .Include(o => o.Customer).Include(o => o.Lines).ThenInclude(l => l.Serials).Include(o => o.Payments)
                .Include(o => o.ApprovalRequests)
                .AsSplitQuery()
                .ToListAsync(ct);
            return new { items = orders.Select(OrderMapper.ToDto).ToList() };
        }).WithSummary("Lịch sử mua của khách, chỉ gồm đơn người gọi được phép xem.");
    }
}
