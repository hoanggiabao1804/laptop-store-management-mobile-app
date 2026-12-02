using System.Net;
using LaptopStaff.Api.Seed;
using LaptopStaff.Api.Tests.Infrastructure;

namespace LaptopStaff.Api.Tests;

[Collection(ApiCollection.Name)]
public sealed class AuthTests(ApiFactory api)
{
    [Fact(DisplayName = "AUTH-01 chưa đăng nhập bị 401, sai mật khẩu bị từ chối")]
    public async Task Unauthenticated_and_wrong_password_are_rejected()
    {
        var anon = api.Anonymous();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.Get("/me")).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.Get("/orders")).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.Get("/products")).Status);

        var wrong = await anon.Post("/auth/login", new { username = "staff.a", password = "wrong-password1" });
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.Status);
        Assert.Equal("INVALID_CREDENTIALS", wrong.Code);

        var unknown = await anon.Post("/auth/login", new { username = "nobody", password = "wrong-password1" });
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.Status);
        Assert.Equal("INVALID_CREDENTIALS", unknown.Code); // same answer: usernames are not revealed

        var tampered = api.Anonymous();
        tampered.Token = "eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJ4In0.invalid";
        Assert.Equal(HttpStatusCode.Unauthorized, (await tampered.Get("/me")).Status);
    }

    [Fact(DisplayName = "AUTH-02 refresh xoay vòng, dùng lại token cũ thu hồi cả phiên")]
    public async Task Refresh_rotates_and_reuse_revokes_family()
    {
        var a = await api.LoginAsync("staff.a");
        var first = a.RefreshToken!;
        var anon = api.Anonymous();

        var rotated = await anon.Post("/auth/refresh", new { refreshToken = first });
        Assert.Equal(HttpStatusCode.OK, rotated.Status);
        var second = rotated.Str("refreshToken");
        Assert.NotEqual(first, second);

        var reuse = await anon.Post("/auth/refresh", new { refreshToken = first });
        Assert.Equal(HttpStatusCode.Unauthorized, reuse.Status);
        Assert.Equal("REFRESH_TOKEN_REUSED", reuse.Code);

        // The whole family is revoked, including the newest token.
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.Post("/auth/refresh", new { refreshToken = second })).Status);
    }

    [Fact(DisplayName = "AUTH-02 logout thu hồi refresh và access token")]
    public async Task Logout_revokes_sessions()
    {
        var a = await api.LoginAsync("staff.a");
        Assert.Equal(HttpStatusCode.NoContent, (await a.Post("/auth/logout")).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await a.Get("/me")).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Anonymous().Post("/auth/refresh", new { refreshToken = a.RefreshToken })).Status);
    }

    [Fact(DisplayName = "AUTH-02 sai mật khẩu 5 lần thì tạm khóa")]
    public async Task Repeated_failures_lock_the_account()
    {
        await api.CreateStaffAsync("lockout.user");
        var anon = api.Anonymous();
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await anon.Post("/auth/login", new { username = "lockout.user", password = "bad-pass-123" })).Status);
        }
        var locked = await anon.Post("/auth/login", new { username = "lockout.user", password = ApiFactory.Password });
        Assert.Equal(HttpStatusCode.Forbidden, locked.Status);
        Assert.Equal("ACCOUNT_LOCKED", locked.Code);
    }

    [Fact(DisplayName = "AUTH-02 quản lý khóa tài khoản: token đang dùng và đăng nhập mới đều bị chặn")]
    public async Task Disabled_account_is_blocked_immediately()
    {
        var id = await api.CreateStaffAsync("disabled.user");
        var user = await api.LoginAsync("disabled.user");
        var manager = await api.LoginAsync("manager");

        Assert.Equal(HttpStatusCode.NoContent, (await manager.Post($"/admin/users/{id}/lock", new { reason = "Nghỉ việc" })).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await user.Get("/me")).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Anonymous().Post("/auth/refresh", new { refreshToken = user.RefreshToken })).Status);
        var login = await api.Anonymous().Post("/auth/login", new { username = "disabled.user", password = ApiFactory.Password });
        Assert.Equal(HttpStatusCode.Forbidden, login.Status);
        Assert.Equal("ACCOUNT_DISABLED", login.Code);

        Assert.Equal(HttpStatusCode.NoContent, (await manager.Post($"/admin/users/{id}/unlock")).Status);
        await api.LoginAsync("disabled.user");
    }

    [Fact(DisplayName = "F02 đổi mật khẩu: kiểm tra mật khẩu cũ, thu hồi phiên cũ")]
    public async Task Change_password_revokes_old_sessions()
    {
        await api.CreateStaffAsync("pw.user");
        var oldSession = await api.LoginAsync("pw.user");

        var wrong = await oldSession.Post("/me/change-password", new { currentPassword = "nope-1234", newPassword = "NewPass123" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, wrong.Status);
        Assert.True(wrong.Json.GetProperty("fieldErrors").TryGetProperty("currentPassword", out _));

        var weak = await oldSession.Post("/me/change-password", new { currentPassword = ApiFactory.Password, newPassword = "short" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, weak.Status);

        var ok = await oldSession.Post("/me/change-password", new { currentPassword = ApiFactory.Password, newPassword = "NewPass123" });
        Assert.Equal(HttpStatusCode.OK, ok.Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await oldSession.Get("/me")).Status);

        var fresh = api.Anonymous();
        fresh.Token = ok.Str("accessToken");
        Assert.Equal(HttpStatusCode.OK, (await fresh.Get("/me")).Status);
        await api.LoginAsync("pw.user", "NewPass123");
    }

    [Fact(DisplayName = "ACL-01 /me chỉ trả hồ sơ của chính mình; staff không vào công cụ quản trị")]
    public async Task Me_returns_own_profile_only()
    {
        var a = await api.LoginAsync("staff.a");
        var b = await api.LoginAsync("staff.b");
        Assert.Equal(DemoSeeder.StaffAId, (await a.Get("/me")).Id);
        Assert.Equal(DemoSeeder.StaffBId, (await b.Get("/me")).Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await a.Get("/admin/users")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await a.Post($"/admin/users/{DemoSeeder.StaffBId}/lock", new { reason = "test" })).Status);
    }
}
