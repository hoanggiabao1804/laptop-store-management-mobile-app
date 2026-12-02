using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LaptopStaff.Api.Common;

public static class Json
{
    public static readonly JsonSerializerOptions Options = Configure(new JsonSerializerOptions(JsonSerializerDefaults.Web));

    public static JsonSerializerOptions Configure(JsonSerializerOptions options)
    {
        options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        if (!options.Converters.Any(c => c is JsonStringEnumConverter))
        {
            options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper, allowIntegerValues: false));
        }
        return options;
    }
}

/// <summary>Enum text shared by JSON and the database: <c>PendingVerification</c> ⇄ <c>PENDING_VERIFICATION</c>.</summary>
public static class EnumText
{
    private static readonly ConcurrentDictionary<(Type, string), object> ParseCache = new();

    public static string ToText<TEnum>(TEnum value) where TEnum : struct, Enum =>
        JsonNamingPolicy.SnakeCaseUpper.ConvertName(value.ToString());

    public static TEnum Parse<TEnum>(string text) where TEnum : struct, Enum =>
        (TEnum)ParseCache.GetOrAdd((typeof(TEnum), text), static key =>
        {
            foreach (var value in Enum.GetValues(key.Item1))
            {
                if (JsonNamingPolicy.SnakeCaseUpper.ConvertName(value.ToString()!) == key.Item2) return value;
            }
            throw new InvalidOperationException($"Unknown {key.Item1.Name} value '{key.Item2}'.");
        });

    public static bool TryParse<TEnum>(string? text, out TEnum value) where TEnum : struct, Enum
    {
        value = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        foreach (var candidate in Enum.GetValues<TEnum>())
        {
            if (string.Equals(ToText(candidate), text.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                value = candidate;
                return true;
            }
        }
        return false;
    }
}
