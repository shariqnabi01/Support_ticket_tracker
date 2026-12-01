using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using SupportTickets.Api.Domain;

namespace SupportTickets.Api.Infrastructure;

/// <summary>
/// Maps ticket enums to the wire values required by the API: open, in_progress, closed, low, medium, high.
/// The same mapping is used for JSON and for the strings stored in SQL Server.
/// </summary>
public static class WireFormat
{
    public static string ToWire<TEnum>(TEnum value) where TEnum : struct, Enum
        => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString());

    public static bool TryFromWire<TEnum>(string? raw, out TEnum value) where TEnum : struct, Enum
    {
        if (!string.IsNullOrWhiteSpace(raw))
        {
            foreach (var name in Enum.GetNames<TEnum>())
            {
                var parsed = Enum.Parse<TEnum>(name);
                if (string.Equals(ToWire(parsed), raw, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(name, raw, StringComparison.OrdinalIgnoreCase))
                {
                    value = parsed;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    public static ValueConverter<TEnum, string> Converter<TEnum>() where TEnum : struct, Enum
        => new(
            value => ToWire(value),
            value => ParseRequired<TEnum>(value));

    private static TEnum ParseRequired<TEnum>(string value) where TEnum : struct, Enum
    {
        if (TryFromWire<TEnum>(value, out var parsed))
            return parsed;

        throw new InvalidOperationException($"'{value}' is not a valid {typeof(TEnum).Name}.");
    }
}

public sealed class WireEnumJsonConverter<TEnum> : JsonConverter<TEnum> where TEnum : struct, Enum
{
    public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException($"{typeof(TEnum).Name} must be a string.");

        var raw = reader.GetString();
        if (!WireFormat.TryFromWire<TEnum>(raw, out var value))
        {
            throw new JsonException(
                $"'{raw}' is not a valid {typeof(TEnum).Name}. Expected {string.Join(", ", Names())}.");
        }

        return value;
    }

    public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options)
        => writer.WriteStringValue(WireFormat.ToWire(value));

    private static IEnumerable<string> Names()
        => Enum.GetValues<TEnum>().Select(WireFormat.ToWire);
}
