using System.Text.Json;
using System.Text.Json.Serialization;

namespace Devolutions.Now.Policy.Api.V2;

/// <summary>
/// Reads and writes an enum as its member name, matching exact characters only: no other case,
/// no integers, no comma lists, no surrounding whitespace.
/// </summary>
internal sealed class StrictEnumConverter<TEnum> : JsonConverter<TEnum>
    where TEnum : struct, Enum
{
    private static readonly Dictionary<string, TEnum> s_byName = CreateMap();

    public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException($"Expected a string for {typeof(TEnum).Name}.");
        }

        string? name = reader.GetString();
        if (name is null || !s_byName.TryGetValue(name, out TEnum value))
        {
            throw new JsonException($"'{name}' is not a {typeof(TEnum).Name} value.");
        }

        return value;
    }

    public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options)
    {
        string name = Enum.GetName(value)
            ?? throw new JsonException($"{value} is not a defined {typeof(TEnum).Name} value.");
        writer.WriteStringValue(name);
    }

    private static Dictionary<string, TEnum> CreateMap()
    {
        var map = new Dictionary<string, TEnum>(StringComparer.Ordinal);
        foreach (TEnum value in Enum.GetValues<TEnum>())
        {
            map.Add(Enum.GetName(value)!, value);
        }

        return map;
    }
}

/// <summary>
/// Reads an integer that is spelled without a fraction or an exponent: <c>1.0</c> and <c>1e3</c>
/// do not bind, although the library's own integer parsing might accept a spelling of them.
/// </summary>
internal sealed class StrictInt32Converter : JsonConverter<int>
{
    public override int Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        ReadStrict(ref reader);

    public override void Write(Utf8JsonWriter writer, int value, JsonSerializerOptions options) =>
        writer.WriteNumberValue(value);

    internal static int ReadStrict(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.Number)
        {
            throw new JsonException("Expected an integer.");
        }

        ReadOnlySpan<byte> spelling = reader.HasValueSequence ? System.Buffers.BuffersExtensions.ToArray(reader.ValueSequence) : reader.ValueSpan;
        if (spelling.IndexOfAny((byte)'.', (byte)'e', (byte)'E') >= 0)
        {
            throw new JsonException("Expected an integer written without a fraction or an exponent.");
        }

        if (!reader.TryGetInt32(out int value))
        {
            throw new JsonException("The integer is outside the range of a 32-bit signed integer.");
        }

        return value;
    }
}

/// <summary>The <see cref="StrictInt32Converter"/> for an optional integer member.</summary>
internal sealed class StrictNullableInt32Converter : JsonConverter<int?>
{
    public override int? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        StrictInt32Converter.ReadStrict(ref reader);

    public override void Write(Utf8JsonWriter writer, int? value, JsonSerializerOptions options)
    {
        if (value is int number)
        {
            writer.WriteNumberValue(number);
        }
        else
        {
            writer.WriteNullValue();
        }
    }
}

/// <summary>Reads and writes a <see cref="Timestamp"/> as the string it holds.</summary>
internal sealed class TimestampConverter : JsonConverter<Timestamp>
{
    public override Timestamp Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException("Expected a timestamp string.");
        }

        string text = reader.GetString()!;
        return Timestamp.TryParse(text, out Timestamp? timestamp)
            ? timestamp
            : throw new JsonException($"'{text}' is not a timestamp.");
    }

    public override void Write(Utf8JsonWriter writer, Timestamp value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Text);
}