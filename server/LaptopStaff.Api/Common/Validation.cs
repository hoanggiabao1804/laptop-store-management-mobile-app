using System.Text.RegularExpressions;

namespace LaptopStaff.Api.Common;

/// <summary>Collects field errors and throws one 422 response with all of them.</summary>
public sealed partial class Validator
{
    private readonly Dictionary<string, List<string>> _errors = [];

    public Validator Add(string field, string message)
    {
        if (!_errors.TryGetValue(field, out var list)) _errors[field] = list = [];
        list.Add(message);
        return this;
    }

    public Validator Require(bool condition, string field, string message) => condition ? this : Add(field, message);

    public bool HasErrors => _errors.Count > 0;

    public void ThrowIfInvalid()
    {
        if (HasErrors)
        {
            throw ApiException.Validation(_errors.ToDictionary(e => e.Key, e => e.Value.ToArray()));
        }
    }

    /// <summary>Normalizes a Vietnamese mobile number to 0xxxxxxxxx; returns null when invalid.</summary>
    public static string? NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        if (phone.TrimStart().StartsWith('+') && digits.StartsWith("84")) digits = "0" + digits[2..];
        else if (digits.StartsWith("84") && digits.Length == 11) digits = "0" + digits[2..];
        return VietnamPhone().IsMatch(digits) ? digits : null;
    }

    public static string DigitsOnly(string? value) => new((value ?? "").Where(char.IsDigit).ToArray());

    public static bool IsEmail(string? email) => !string.IsNullOrWhiteSpace(email) && EmailPattern().IsMatch(email.Trim());

    [GeneratedRegex("^0[35789][0-9]{8}$")]
    private static partial Regex VietnamPhone();

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailPattern();
}

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);

public static class Paging
{
    public static (int Page, int PageSize) Normalize(int? page, int? pageSize, int defaultSize = 20, int maxSize = 100) =>
        (Math.Max(1, page ?? 1), Math.Clamp(pageSize ?? defaultSize, 1, maxSize));
}
