using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using LaptopStaff.Api.Common;
using LaptopStaff.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace LaptopStaff.Api.Modules.Auth;

public sealed class JwtOptions
{
    public string Issuer { get; set; } = "laptop-staff-api";
    public string Audience { get; set; } = "laptop-staff-mobile";
    /// <summary>HMAC key, at least 32 bytes. Configure per environment; never commit it.</summary>
    public string SigningKey { get; set; } = "";
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 7;
    public int MaxFailedLogins { get; set; } = 5;
    public int LockoutMinutes { get; set; } = 15;
    /// <summary>A refresh token rotated this recently may be presented again (parallel requests on a phone).</summary>
    public int RefreshReuseGraceSeconds { get; set; } = 30;

    public SymmetricSecurityKey Key() => new(Encoding.UTF8.GetBytes(SigningKey));
}

public sealed record UserDto(Guid Id, string Username, string DisplayName, StaffRole Role, Guid StoreId,
    string? StoreName, string? Email, string? Phone);

public sealed record LoginRequest(string? Username, string? Password);
public sealed record RefreshRequest(string? RefreshToken);
public sealed record LogoutRequest(string? RefreshToken);
public sealed record TokenResponse(string AccessToken, string RefreshToken, int ExpiresIn, string TokenType = "Bearer");
public sealed record LoginResponse(string AccessToken, string RefreshToken, int ExpiresIn, UserDto User, string TokenType = "Bearer");

public sealed class AuthService(
    StoreDbContext db,
    IOptions<JwtOptions> options,
    IPasswordHasher<StaffUser> hasher,
    AuditWriter audit,
    TimeProvider clock)
{
    private readonly JwtOptions _options = options.Value;
    private static readonly StaffUser DummyUser = new() { Username = "", DisplayName = "", PasswordHash = "", SecurityStamp = "" };
    private static string? _dummyHash;

    public static string NewSecurityStamp() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    public async Task<LoginResponse> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        new Validator()
            .Require(!string.IsNullOrWhiteSpace(request.Username), "username", "Nhập tên đăng nhập.")
            .Require(!string.IsNullOrEmpty(request.Password), "password", "Nhập mật khẩu.")
            .ThrowIfInvalid();

        var username = request.Username!.Trim().ToLowerInvariant();
        var user = await db.Users.Include(u => u.Store).SingleOrDefaultAsync(u => u.Username == username, ct);
        var now = clock.GetUtcNow();

        if (user is null)
        {
            // Spend comparable time so response timing does not reveal which usernames exist.
            _dummyHash ??= hasher.HashPassword(DummyUser, "not-a-real-password");
            hasher.VerifyHashedPassword(DummyUser, _dummyHash, request.Password!);
            throw InvalidCredentials();
        }

        if (user.LockoutEnd is { } lockoutEnd && lockoutEnd > now)
        {
            throw new ApiException(403, "ACCOUNT_LOCKED",
                $"Tài khoản tạm khóa do đăng nhập sai nhiều lần. Thử lại sau {Math.Ceiling((lockoutEnd - now).TotalMinutes)} phút.");
        }

        var result = hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password!);
        if (result == PasswordVerificationResult.Failed)
        {
            user.FailedLoginCount++;
            if (user.FailedLoginCount >= _options.MaxFailedLogins)
            {
                user.FailedLoginCount = 0;
                user.LockoutEnd = now.AddMinutes(_options.LockoutMinutes);
                audit.Add(user.Id, "user", user.Id, "LOCKED_OUT", "Too many failed sign-in attempts");
            }
            await db.SaveChangesAsync(ct);
            throw InvalidCredentials();
        }

        if (!user.IsActive)
        {
            throw new ApiException(403, "ACCOUNT_DISABLED", "Tài khoản đã bị vô hiệu hóa. Liên hệ quản lý cửa hàng.");
        }

        if (result == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = hasher.HashPassword(user, request.Password!);
        }
        user.FailedLoginCount = 0;
        user.LockoutEnd = null;

        var (refresh, _) = AddRefreshToken(user.Id, Guid.NewGuid(), now);
        audit.Add(user.Id, "user", user.Id, "LOGIN");
        await db.SaveChangesAsync(ct);

        return new LoginResponse(CreateAccessToken(user), refresh, _options.AccessTokenMinutes * 60, ToDto(user));
    }

    public async Task<TokenResponse> RefreshAsync(RefreshRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken)) throw InvalidRefresh();
        var now = clock.GetUtcNow();
        var hash = Hash(request.RefreshToken);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var token = await db.RefreshTokens
            .FromSql($"SELECT * FROM refresh_tokens WHERE token_hash = {hash} FOR UPDATE")
            .Include(t => t.User)
            .SingleOrDefaultAsync(ct);
        if (token?.User is null) throw InvalidRefresh();
        var user = token.User;

        if (token.RevokedAt is { } revokedAt)
        {
            var benignRace = token.ReplacedById is not null && now - revokedAt <= TimeSpan.FromSeconds(_options.RefreshReuseGraceSeconds);
            if (!benignRace)
            {
                // A rotated token came back: treat the whole session family as stolen.
                await db.RefreshTokens.Where(t => t.FamilyId == token.FamilyId && t.RevokedAt == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
                audit.Add(user.Id, "user", user.Id, "REFRESH_TOKEN_REUSE", "Revoked token family");
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                throw new ApiException(401, "REFRESH_TOKEN_REUSED", "Phiên đăng nhập không còn hiệu lực. Vui lòng đăng nhập lại.");
            }
        }
        else if (token.ExpiresAt <= now)
        {
            throw new ApiException(401, "SESSION_EXPIRED", "Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.");
        }

        if (!user.IsActive || (user.LockoutEnd is { } lockout && lockout > now))
        {
            await db.RefreshTokens.Where(t => t.UserId == user.Id && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
            await tx.CommitAsync(ct);
            throw new ApiException(401, "ACCOUNT_DISABLED", "Tài khoản đã bị khóa. Vui lòng liên hệ quản lý.");
        }

        var (raw, entity) = AddRefreshToken(user.Id, token.FamilyId, now);
        if (token.RevokedAt is null)
        {
            token.RevokedAt = now;
            token.ReplacedById = entity.Id;
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new TokenResponse(CreateAccessToken(user), raw, _options.AccessTokenMinutes * 60);
    }

    /// <summary>
    /// Revokes the given refresh token's session. Without a token, revokes every session of the
    /// signed-in user and rotates the security stamp so live access tokens stop working too.
    /// </summary>
    public async Task LogoutAsync(Guid? userId, string? refreshToken, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (!string.IsNullOrWhiteSpace(refreshToken))
        {
            var hash = Hash(refreshToken);
            var token = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash, ct);
            if (token is not null && (userId is null || token.UserId == userId))
            {
                await db.RefreshTokens.Where(t => t.FamilyId == token.FamilyId && t.RevokedAt == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
                audit.Add(token.UserId, "user", token.UserId, "LOGOUT");
                await db.SaveChangesAsync(ct);
            }
            return;
        }

        if (userId is { } id)
        {
            await RevokeAllSessionsAsync(id, now, ct);
            audit.Add(id, "user", id, "LOGOUT", "All sessions");
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task<TokenResponse> ChangePasswordAsync(Actor actor, string? currentPassword, string? newPassword, CancellationToken ct)
    {
        var v = new Validator()
            .Require(!string.IsNullOrEmpty(currentPassword), "currentPassword", "Nhập mật khẩu hiện tại.");
        ValidateNewPassword(v, newPassword);
        if (!string.IsNullOrEmpty(currentPassword) && currentPassword == newPassword)
        {
            v.Add("newPassword", "Mật khẩu mới phải khác mật khẩu hiện tại.");
        }
        v.ThrowIfInvalid();

        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == actor.UserId, ct) ?? throw ApiException.NotFound();
        if (hasher.VerifyHashedPassword(user, user.PasswordHash, currentPassword!) == PasswordVerificationResult.Failed)
        {
            throw ApiException.Field("currentPassword", "Mật khẩu hiện tại không đúng.");
        }

        var now = clock.GetUtcNow();
        user.PasswordHash = hasher.HashPassword(user, newPassword!);
        user.PasswordChangedAt = now;
        await RevokeAllSessionsAsync(user.Id, now, ct);
        var (refresh, _) = AddRefreshToken(user.Id, Guid.NewGuid(), now);
        audit.Add(user.Id, "user", user.Id, "PASSWORD_CHANGED");
        await db.SaveChangesAsync(ct);
        return new TokenResponse(CreateAccessToken(user), refresh, _options.AccessTokenMinutes * 60);
    }

    public static void ValidateNewPassword(Validator v, string? password)
    {
        if (string.IsNullOrEmpty(password))
        {
            v.Add("newPassword", "Nhập mật khẩu mới.");
            return;
        }
        if (password.Length < 8 || password.Length > 128) v.Add("newPassword", "Mật khẩu mới dài 8–128 ký tự.");
        if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit)) v.Add("newPassword", "Mật khẩu mới cần có cả chữ và số.");
    }

    /// <summary>Revokes refresh tokens and rotates the stamp; caller saves changes.</summary>
    public async Task RevokeAllSessionsAsync(Guid userId, DateTimeOffset now, CancellationToken ct)
    {
        await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
        var user = await db.Users.SingleAsync(u => u.Id == userId, ct);
        user.SecurityStamp = NewSecurityStamp();
    }

    public static UserDto ToDto(StaffUser user) =>
        new(user.Id, user.Username, user.DisplayName, user.Role, user.StoreId, user.Store?.Name, user.Email, user.Phone);

    private string CreateAccessToken(StaffUser user)
    {
        var now = clock.GetUtcNow();
        var claims = new[]
        {
            new Claim(AppClaims.Subject, user.Id.ToString()),
            new Claim(AppClaims.Store, user.StoreId.ToString()),
            new Claim(AppClaims.Role, EnumText.ToText(user.Role)),
            new Claim(AppClaims.SecurityStamp, user.SecurityStamp),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
        };
        var token = new JwtSecurityToken(
            _options.Issuer,
            _options.Audience,
            claims,
            notBefore: now.UtcDateTime,
            expires: now.AddMinutes(_options.AccessTokenMinutes).UtcDateTime,
            signingCredentials: new SigningCredentials(_options.Key(), SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private (string Raw, RefreshToken Entity) AddRefreshToken(Guid userId, Guid familyId, DateTimeOffset now)
    {
        var raw = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
        var entity = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            FamilyId = familyId,
            TokenHash = Hash(raw),
            CreatedAt = now,
            ExpiresAt = now.AddDays(_options.RefreshTokenDays),
        };
        db.RefreshTokens.Add(entity);
        return (raw, entity);
    }

    private static string Hash(string raw) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));

    private static ApiException InvalidCredentials() =>
        new(401, "INVALID_CREDENTIALS", "Tên đăng nhập hoặc mật khẩu không đúng.");

    private static ApiException InvalidRefresh() =>
        new(401, "INVALID_REFRESH_TOKEN", "Phiên đăng nhập không hợp lệ. Vui lòng đăng nhập lại.");
}
