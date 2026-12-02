using LaptopStaff.Api.Common;
using LaptopStaff.Api.Data;
using LaptopStaff.Api.Modules.Admin;
using LaptopStaff.Api.Modules.Auth;
using LaptopStaff.Api.Modules.Catalog;
using LaptopStaff.Api.Modules.Customers;
using LaptopStaff.Api.Modules.Me;
using LaptopStaff.Api.Modules.Notifications;
using LaptopStaff.Api.Modules.Orders;
using LaptopStaff.Api.Seed;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
if (builder.Environment.IsDevelopment())
{
    builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true)
        .AddEnvironmentVariables();
}

builder.Services.AddOpenApi();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(o => Json.Configure(o.SerializerOptions));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDbContext<StoreDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Store")));
builder.Services.AddScoped<AuditWriter>();
builder.Services.AddScoped<NotificationWriter>();
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<DemoSeeder>();
builder.Services.AddStaffAuth(builder.Configuration, builder.Environment);
builder.Services.AddCors(options => options.AddPolicy("LocalWeb", policy =>
    policy.WithOrigins("http://localhost:8081").AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();

// Database commands: dotnet run --project server/LaptopStaff.Api -- db migrate|seed|reset
if (args is ["db", var command, ..])
{
    return await DatabaseCommands.RunAsync(app, command);
}

app.UseExceptionHandler();
app.UseStatusCodePages(async context =>
{
    var http = context.HttpContext;
    if (!http.Response.HasStarted && http.Response.ContentLength is null)
    {
        var (code, message) = http.Response.StatusCode switch
        {
            404 => ("NOT_FOUND", "Không tìm thấy tài nguyên."),
            405 => ("METHOD_NOT_ALLOWED", "Phương thức không được hỗ trợ."),
            415 => ("UNSUPPORTED_MEDIA_TYPE", "Hãy gửi dữ liệu JSON."),
            _ => ("HTTP_ERROR", "Yêu cầu không thành công."),
        };
        await ErrorResponses.Write(http, http.Response.StatusCode, code, message);
    }
});
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.UseCors("LocalWeb");
}
else if (!app.Environment.IsEnvironment("Testing"))
{
    app.UseHttpsRedirection();
}
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "Laptop Staff API" })).AllowAnonymous();
app.MapGet("/health/ready", async (StoreDbContext db, CancellationToken ct) =>
{
    try
    {
        return await db.Database.CanConnectAsync(ct)
            ? Results.Ok(new { status = "ready" })
            : Results.Problem("Database is unavailable.", statusCode: 503);
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
        return Results.Problem("Database is unavailable.", statusCode: 503);
    }
}).AllowAnonymous();

app.MapAuth();
app.MapCatalog();
app.MapCustomers();
app.MapOrders();
app.MapSalesAndWarranty();
app.MapNotifications();
app.MapAdmin();

if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    await DatabaseCommands.RunAsync(app, app.Configuration.GetValue<bool>("Database:SeedOnStartup") ? "seed" : "migrate");
}

app.Run();
return 0;

public partial class Program;
