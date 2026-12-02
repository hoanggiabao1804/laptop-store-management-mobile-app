using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;

namespace LaptopStaff.Api.Common;

/// <summary>
/// Business error with a stable code. Status policy: 400 malformed input, 401 not signed in,
/// 403 role not allowed, 404 missing or outside the caller's scope, 409 version/stock/state conflict,
/// 422 validation failure.
/// </summary>
public sealed class ApiException(int status, string code, string message,
    IReadOnlyDictionary<string, string[]>? fieldErrors = null, object? details = null) : Exception(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public IReadOnlyDictionary<string, string[]>? FieldErrors { get; } = fieldErrors;
    public object? Details { get; } = details;

    public static ApiException NotFound(string what = "Không tìm thấy dữ liệu.") => new(404, "NOT_FOUND", what);
    public static ApiException Conflict(string code, string message, object? details = null) => new(409, code, message, details: details);
    public static ApiException Forbidden(string message = "Bạn không có quyền thực hiện thao tác này.") => new(403, "FORBIDDEN", message);
    public static ApiException BadRequest(string code, string message) => new(400, code, message);
    public static ApiException Validation(IReadOnlyDictionary<string, string[]> errors, string message = "Dữ liệu không hợp lệ.") =>
        new(422, "VALIDATION_FAILED", message, errors);
    public static ApiException Field(string field, string message) =>
        Validation(new Dictionary<string, string[]> { [field] = [message] }, message);
}

public static class ErrorResponses
{
    /// <summary>
    /// JSON error body: <c>code</c>, <c>message</c>, optional <c>fieldErrors</c> (also mirrored as
    /// <c>errors</c> for the current mobile client), optional <c>details</c> and <c>traceId</c>. Never a stack trace.
    /// </summary>
    public static Task Write(HttpContext http, int status, string code, string message,
        IReadOnlyDictionary<string, string[]>? fieldErrors = null, object? details = null)
    {
        http.Response.StatusCode = status;
        http.Response.ContentType = "application/json; charset=utf-8";
        var body = new Dictionary<string, object?>
        {
            ["code"] = code,
            ["message"] = message,
            ["traceId"] = http.TraceIdentifier,
        };
        if (fieldErrors is { Count: > 0 })
        {
            body["fieldErrors"] = fieldErrors;
            body["errors"] = fieldErrors;
        }
        if (details is not null) body["details"] = details;
        return http.Response.WriteAsync(JsonSerializer.Serialize(body, Json.Options));
    }
}

public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        switch (exception)
        {
            case ApiException api:
                await ErrorResponses.Write(http, api.Status, api.Code, api.Message, api.FieldErrors, api.Details);
                return true;
            case BadHttpRequestException bad:
                await ErrorResponses.Write(http, 400, "BAD_REQUEST",
                    bad.InnerException is JsonException ? "Dữ liệu JSON không hợp lệ." : "Yêu cầu không hợp lệ.");
                return true;
            case Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException:
                await ErrorResponses.Write(http, 409, "VERSION_CONFLICT", "Dữ liệu đã thay đổi. Hãy tải lại và thử lại.");
                return true;
            case Microsoft.EntityFrameworkCore.DbUpdateException { InnerException: Npgsql.PostgresException pg }
                when pg.SqlState is Npgsql.PostgresErrorCodes.UniqueViolation or Npgsql.PostgresErrorCodes.CheckViolation:
                logger.LogWarning("Database constraint {Constraint} rejected a write.", pg.ConstraintName);
                await ErrorResponses.Write(http, 409, "CONSTRAINT_CONFLICT", "Thao tác xung đột với dữ liệu hiện có. Hãy tải lại và thử lại.");
                return true;
            case Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.SerializationFailure or Npgsql.PostgresErrorCodes.DeadlockDetected }:
                await ErrorResponses.Write(http, 409, "CONCURRENT_UPDATE", "Có thao tác khác đang xử lý cùng dữ liệu. Hãy thử lại.");
                return true;
            default:
                logger.LogError(exception, "Unhandled error");
                await ErrorResponses.Write(http, 500, "INTERNAL_ERROR", "Máy chủ gặp lỗi. Vui lòng thử lại sau.");
                return true;
        }
    }
}
