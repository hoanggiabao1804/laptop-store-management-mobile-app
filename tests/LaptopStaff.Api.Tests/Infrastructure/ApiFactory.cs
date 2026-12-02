using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LaptopStaff.Api.Data;
using LaptopStaff.Api.Modules.Auth;
using LaptopStaff.Api.Seed;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LaptopStaff.Api.Tests.Infrastructure;

/// <summary>
/// Runs the real API against a throw-away PostgreSQL database (migrations + demo seed).
/// Connection: env LAPTOPSTAFF_TEST_DB (admin connection string), otherwise built from infra/.env.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string Password = DemoSeeder.DefaultDemoPassword;
    private readonly string _connectionString;

    public ApiFactory()
    {
        var builder = new NpgsqlConnectionStringBuilder(BaseConnectionString())
        {
            Database = $"laptop_staff_test_{Guid.NewGuid():N}"[..40],
            IncludeErrorDetail = true,
        };
        _connectionString = builder.ConnectionString;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Store", _connectionString);
        builder.UseSetting("Jwt:SigningKey", "integration-tests-signing-key-0123456789abcdef");
        builder.UseSetting("Jwt:RefreshReuseGraceSeconds", "0");
        builder.UseSetting("Logging:LogLevel:Default", "Warning");
        builder.UseSetting("Logging:LogLevel:Microsoft.EntityFrameworkCore", "Warning");
    }

    public async Task InitializeAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<DemoSeeder>().SeedAsync();
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        using (var scope = Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<StoreDbContext>().Database.EnsureDeletedAsync();
        }
        await base.DisposeAsync();
    }

    public async Task<T> WithDb<T>(Func<StoreDbContext, Task<T>> action)
    {
        using var scope = Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<StoreDbContext>());
    }

    public Task WithDb(Func<StoreDbContext, Task> action) => WithDb(async db => { await action(db); return true; });

    public async Task<ApiClient> LoginAsync(string username, string password = Password)
    {
        var client = new ApiClient(CreateClient());
        var res = await client.Send(HttpMethod.Post, "/auth/login", new { username, password });
        Assert.True(res.Status == HttpStatusCode.OK, $"Login {username} failed: {res.Raw}");
        client.Token = res.Json.GetProperty("accessToken").GetString();
        client.RefreshToken = res.Json.GetProperty("refreshToken").GetString();
        client.UserId = res.Json.GetProperty("user").GetProperty("id").GetGuid();
        return client;
    }

    public ApiClient Anonymous() => new(CreateClient());

    /// <summary>Creates an isolated SKU (with stock and serials) so concurrency tests do not share seed stock.</summary>
    public Task<TestSku> CreateSkuAsync(int stock, bool serialTracked, long price = 1_000_000) => WithDb(async db =>
    {
        var category = await db.Categories.FirstAsync();
        var tag = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var product = new Product { Id = Guid.NewGuid(), CategoryId = category.Id, Name = $"Test product {tag}", Brand = "Test" };
        var sku = new Sku
        {
            Id = Guid.NewGuid(), ProductId = product.Id, Code = $"T-{tag}", Name = $"Test SKU {tag}", PriceVnd = price,
            CostVnd = price / 2, WarrantyMonths = 12, SerialTracked = serialTracked,
        };
        db.Products.Add(product);
        db.Skus.Add(sku);
        db.StockLevels.Add(new StockLevel { StoreId = DemoSeeder.StoreId, SkuId = sku.Id, OnHand = stock });
        var serials = new List<string>();
        if (serialTracked)
        {
            for (var i = 1; i <= stock; i++)
            {
                var serial = $"TS{tag}{i:D3}";
                serials.Add(serial);
                db.SerialUnits.Add(new SerialUnit { Id = Guid.NewGuid(), SkuId = sku.Id, StoreId = DemoSeeder.StoreId, Serial = serial });
            }
        }
        await db.SaveChangesAsync();
        return new TestSku(sku.Id, sku.Code, price, serials);
    });

    public Task<StockLevel> StockAsync(Guid skuId) => WithDb(db =>
        db.StockLevels.AsNoTracking().SingleAsync(l => l.StoreId == DemoSeeder.StoreId && l.SkuId == skuId));

    public Task<Guid> CreateStaffAsync(string username) => WithDb(async db =>
    {
        var hasher = new PasswordHasher<StaffUser>();
        var user = new StaffUser
        {
            Id = Guid.NewGuid(), Username = username, DisplayName = username, Role = StaffRole.Staff, StoreId = DemoSeeder.StoreId,
            PasswordHash = "", SecurityStamp = AuthService.NewSecurityStamp(), CreatedAt = DateTimeOffset.UtcNow,
        };
        user.PasswordHash = hasher.HashPassword(user, Password);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    });

    private static string BaseConnectionString()
    {
        if (Environment.GetEnvironmentVariable("LAPTOPSTAFF_TEST_DB") is { Length: > 0 } fromEnv) return fromEnv;
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "LaptopStaff.slnx"))) dir = dir.Parent;
        var envFile = dir is null ? null : Path.Combine(dir.FullName, "infra", ".env");
        if (envFile is null || !File.Exists(envFile))
        {
            throw new InvalidOperationException("Set LAPTOPSTAFF_TEST_DB or create infra/.env and start PostgreSQL (see README).");
        }
        var values = File.ReadAllLines(envFile).Where(l => l.Contains('=') && !l.TrimStart().StartsWith('#'))
            .Select(l => l.Split('=', 2)).ToDictionary(p => p[0].Trim(), p => p[1].Trim());
        return new NpgsqlConnectionStringBuilder
        {
            Host = "127.0.0.1",
            Port = int.Parse(values.GetValueOrDefault("POSTGRES_PORT", "5433")),
            Username = values.GetValueOrDefault("POSTGRES_USER", "laptop_staff"),
            Password = values["POSTGRES_PASSWORD"],
            Database = "postgres",
        }.ConnectionString;
    }
}

public sealed record TestSku(Guid Id, string Code, long Price, List<string> Serials);

public sealed record ApiResponse(HttpStatusCode Status, JsonElement Json, string Raw)
{
    public string? Code => Json.ValueKind == JsonValueKind.Object && Json.TryGetProperty("code", out var c) ? c.GetString() : null;
    public string Str(string name) => Json.GetProperty(name).GetString()!;
    public int Int(string name) => Json.GetProperty(name).GetInt32();
    public long Long(string name) => Json.GetProperty(name).GetInt64();
    public Guid Id => Json.GetProperty("id").GetGuid();
}

public sealed class ApiClient(HttpClient http)
{
    public string? Token { get; set; }
    public string? RefreshToken { get; set; }
    public Guid UserId { get; set; }

    public async Task<ApiResponse> Send(HttpMethod method, string path, object? body = null, string? idempotencyKey = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (Token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        if (idempotencyKey is not null) request.Headers.Add("Idempotency-Key", idempotencyKey);
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await http.SendAsync(request);
        var raw = await response.Content.ReadAsStringAsync();
        var json = string.IsNullOrEmpty(raw) ? default : JsonDocument.Parse(raw).RootElement.Clone();
        return new ApiResponse(response.StatusCode, json, raw);
    }

    public Task<ApiResponse> Get(string path) => Send(HttpMethod.Get, path);
    public Task<ApiResponse> Post(string path, object? body = null, string? key = null) => Send(HttpMethod.Post, path, body, key);

    public static string NewKey() => Guid.NewGuid().ToString("N");

    // Order flow helpers -------------------------------------------------------------------------
    public async Task<ApiResponse> Draft(Guid skuId, int quantity = 1, Guid? customerId = null)
    {
        var res = await Post("/orders", new { customerId, items = new[] { new { skuId, quantity } } });
        Assert.True(res.Status == HttpStatusCode.Created, res.Raw);
        return res;
    }

    public Task<ApiResponse> Confirm(ApiResponse order, long? acceptedTotalVnd = null, string? key = null) =>
        Post($"/orders/{order.Id}/confirm", new { version = order.Int("version"), acceptedTotalVnd }, key ?? NewKey());

    public Task<ApiResponse> Pay(ApiResponse order, string method = "CASH", long? amountVnd = null, string? key = null) =>
        Post($"/orders/{order.Id}/payments", new { version = order.Int("version"), method, amountVnd }, key ?? NewKey());

    public Task<ApiResponse> Cancel(ApiResponse order, string reason = "Khách đổi ý") =>
        Post($"/orders/{order.Id}/cancel", new { version = order.Int("version"), reason });

    public Task<ApiResponse> Fulfill(ApiResponse order, Guid skuId, IEnumerable<string> serials, string? key = null) =>
        Post($"/orders/{order.Id}/fulfill", new { version = order.Int("version"), lines = new[] { new { skuId, serials } } }, key ?? NewKey());

    public async Task<ApiResponse> Ok(Task<ApiResponse> call)
    {
        var res = await call;
        Assert.True(res.Status == HttpStatusCode.OK, $"Expected 200, got {(int)res.Status}: {res.Raw}");
        return res;
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}
