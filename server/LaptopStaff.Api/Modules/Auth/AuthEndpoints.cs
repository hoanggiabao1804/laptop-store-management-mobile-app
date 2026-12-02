using System.Security.Claims;
using LaptopStaff.Api.Common;
using LaptopStaff.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LaptopStaff.Api.Modules.Auth;

public sealed record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);

public static class AuthEndpoints
{
    public static void MapAuth(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/auth").WithTags("Auth");

        auth.MapPost("/login", (LoginRequest request, AuthService service, CancellationToken ct) =>
            service.LoginAsync(request, ct))
            .AllowAnonymous()
            .WithSummary("Đăng nhập bằng tài khoản nhân viên; trả access token ngắn hạn và refresh token.");

        auth.MapPost("/refresh", (RefreshRequest request, AuthService service, CancellationToken ct) =>
            service.RefreshAsync(request, ct))
            .AllowAnonymous()
            .WithSummary("Đổi refresh token (xoay vòng) lấy cặp token mới.");

        auth.MapPost("/logout", async (HttpContext http, AuthService service, CancellationToken ct) =>
        {
            LogoutRequest? body = null;
            if (http.Request.ContentLength > 0 || http.Request.Headers.TransferEncoding.Count > 0)
            {
                body = await http.Request.ReadFromJsonAsync<LogoutRequest>(Json.Options, ct);
            }
            var authResult = await http.AuthenticateAsync();
            Guid? userId = authResult.Succeeded && Guid.TryParse(authResult.Principal.FindFirstValue(AppClaims.Subject), out var id) ? id : null;
            await service.LogoutAsync(userId, body?.RefreshToken, ct);
            return Results.NoContent();
        })
            .AllowAnonymous()
            .WithSummary("Thu hồi refresh token gửi kèm; nếu không gửi, thu hồi mọi phiên của người dùng đang đăng nhập.");

        var me = app.MapGroup("/me").WithTags("Me");

        me.MapGet("/", async (ClaimsPrincipal principal, StoreDbContext db, CancellationToken ct) =>
        {
            var actor = Actor.From(principal);
            var user = await db.Users.AsNoTracking().Include(u => u.Store)
                .SingleOrDefaultAsync(u => u.Id == actor.UserId, ct) ?? throw ApiException.NotFound();
            return AuthService.ToDto(user);
        }).WithSummary("Hồ sơ của chính người đăng nhập. Không có API xem hồ sơ đồng nghiệp.");

        me.MapPost("/change-password", (ChangePasswordRequest request, ClaimsPrincipal principal, AuthService service, CancellationToken ct) =>
            service.ChangePasswordAsync(Actor.From(principal), request.CurrentPassword, request.NewPassword, ct))
            .WithSummary("Đổi mật khẩu; thu hồi mọi phiên cũ và trả cặp token mới cho thiết bị hiện tại.");
    }

    private static Task<Microsoft.AspNetCore.Authentication.AuthenticateResult> AuthenticateAsync(this HttpContext http) =>
        Microsoft.AspNetCore.Authentication.AuthenticationHttpContextExtensions.AuthenticateAsync(http);
}
