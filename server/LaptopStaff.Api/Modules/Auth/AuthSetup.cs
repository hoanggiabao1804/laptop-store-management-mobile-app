using System.Security.Cryptography;
using LaptopStaff.Api.Common;
using LaptopStaff.Api.Data;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace LaptopStaff.Api.Modules.Auth;

public static class AuthSetup
{
    public const string ManagerPolicy = "Manager";

    public static IServiceCollection AddStaffAuth(this IServiceCollection services, IConfiguration config, IHostEnvironment env)
    {
        services.AddOptions<JwtOptions>().Bind(config.GetSection("Jwt")).PostConfigure(o =>
        {
            if (string.IsNullOrWhiteSpace(o.SigningKey) && env.IsDevelopment())
            {
                // Development fallback: tokens stop working after restart. Set Jwt:SigningKey in appsettings.Local.json.
                o.SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
            }
        }).Validate(o => System.Text.Encoding.UTF8.GetByteCount(o.SigningKey) >= 32,
            "Jwt:SigningKey must be configured with at least 32 bytes.").ValidateOnStart();

        services.AddScoped<IPasswordHasher<StaffUser>, PasswordHasher<StaffUser>>();
        services.AddScoped<AuthService>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((bearer, jwtOptions) =>
            {
                var jwt = jwtOptions.Value;
                bearer.MapInboundClaims = false;
                bearer.RequireHttpsMetadata = !env.IsDevelopment() && !env.IsEnvironment("Testing");
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = jwt.Issuer,
                    ValidAudience = jwt.Audience,
                    IssuerSigningKey = jwt.Key(),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = AppClaims.Subject,
                    RoleClaimType = AppClaims.Role,
                };
                bearer.Events = new JwtBearerEvents
                {
                    // Locked/disabled accounts and changed passwords invalidate access tokens immediately.
                    OnTokenValidated = async context =>
                    {
                        var principal = context.Principal!;
                        if (!Guid.TryParse(principal.FindFirst(AppClaims.Subject)?.Value, out var userId))
                        {
                            context.Fail("Missing subject.");
                            return;
                        }
                        var db = context.HttpContext.RequestServices.GetRequiredService<StoreDbContext>();
                        var clock = context.HttpContext.RequestServices.GetRequiredService<TimeProvider>();
                        var user = await db.Users.AsNoTracking()
                            .Where(u => u.Id == userId)
                            .Select(u => new { u.SecurityStamp, u.IsActive, u.LockoutEnd, u.StoreId })
                            .SingleOrDefaultAsync(context.HttpContext.RequestAborted);
                        var stamp = principal.FindFirst(AppClaims.SecurityStamp)?.Value;
                        if (user is null || !user.IsActive || user.SecurityStamp != stamp ||
                            user.StoreId.ToString() != principal.FindFirst(AppClaims.Store)?.Value ||
                            (user.LockoutEnd is { } end && end > clock.GetUtcNow()))
                        {
                            context.Fail("Session revoked.");
                        }
                    },
                    OnChallenge = async context =>
                    {
                        context.HandleResponse();
                        var expired = context.AuthenticateFailure is SecurityTokenExpiredException;
                        await ErrorResponses.Write(context.HttpContext, 401,
                            expired ? "TOKEN_EXPIRED" : "UNAUTHORIZED",
                            expired ? "Phiên đăng nhập đã hết hạn." : "Bạn cần đăng nhập để tiếp tục.");
                    },
                    OnForbidden = context => ErrorResponses.Write(context.HttpContext, 403, "FORBIDDEN",
                        "Bạn không có quyền thực hiện thao tác này."),
                };
            });

        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy(ManagerPolicy, p => p.RequireAuthenticatedUser()
                .RequireClaim(AppClaims.Role, EnumText.ToText(StaffRole.Manager), EnumText.ToText(StaffRole.Admin)));
        return services;
    }
}
