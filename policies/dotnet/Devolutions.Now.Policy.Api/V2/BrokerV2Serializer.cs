using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Devolutions.Now.Policy.Api.V2;

/// <summary>
/// Serializes and deserializes the messages of the 2.0 wire contract.
/// Deserializing accepts exactly what the contract accepts and throws <see cref="JsonException"/> for anything else.
/// A request type rejects members the contract does not define and a response type ignores them entirely.
/// Both reject a repeated key and <c>null</c> among the members the contract defines, a string or integer
/// outside its domain, and a member whose presence disagrees with the contract.
/// Serializing writes optional members only when they are set and does not validate.
/// </summary>
// UNTESTED: nothing in V2/ references the 1.x types of this assembly or Devolutions.Now.Policy.Model, so a later
// release can delete them.
// No test checks it.
// When changing V2/, check every unqualified type name as well as using directives, because V2 code sees the 1.x
// types of the enclosing Devolutions.Now.Policy.Api namespace without one.
public static class BrokerV2Serializer
{
    private static readonly UTF8Encoding s_strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Writes a message as compact JSON.</summary>
    public static string Serialize<T>(T value)
        where T : notnull =>
        JsonSerializer.Serialize(value, TypeInfo<T>());

    /// <summary>Reads a message from the UTF-8 text of its body.</summary>
    /// <exception cref="JsonException">The body is not a message of type <typeparamref name="T"/> under the contract.</exception>
    public static T Deserialize<T>(string json)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(json);

        byte[] utf8;
        try
        {
            utf8 = s_strictUtf8.GetBytes(json);
        }
        catch (EncoderFallbackException e)
        {
            throw new JsonException("The text holds an unpaired surrogate.", e);
        }

        return Deserialize<T>(utf8);
    }

    /// <summary>Reads a message from its body, which must be UTF-8 without a byte order mark.</summary>
    /// <exception cref="JsonException">The body is not a message of type <typeparamref name="T"/> under the contract.</exception>
    public static T Deserialize<T>(ReadOnlySpan<byte> utf8Json)
        where T : notnull
    {
        JsonTypeInfo<T> typeInfo = TypeInfo<T>();
        try
        {
            JsonStructure.Check(utf8Json, Context<T>(), typeof(T));
            T? value = JsonSerializer.Deserialize(utf8Json, typeInfo);
            if (value is null)
            {
                throw new JsonException("The body is not a message.");
            }

            WireValidator.Validate(value);
            return value;
        }
        catch (Exception e) when (e is InvalidOperationException or FormatException)
        {
            throw new JsonException(e.Message, e);
        }
    }

    private static JsonSerializerContext Context<T>() =>
        typeof(IWireRequest).IsAssignableFrom(typeof(T))
            ? BrokerV2RequestContext.Default
            : BrokerV2ResponseContext.Default;

    private static JsonTypeInfo<T> TypeInfo<T>()
    {
        return Context<T>().GetTypeInfo(typeof(T)) as JsonTypeInfo<T>
            ?? throw new ArgumentException($"{typeof(T).Name} is not a message of the wire contract.");
    }
}

[JsonSourceGenerationOptions(
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    RespectNullableAnnotations = true,
    WriteIndented = false,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(EvaluationRequest))]
[JsonSerializable(typeof(ExecutionRequest))]
[JsonSerializable(typeof(BypassRequest))]
[JsonSerializable(typeof(ValidationRequest))]
[JsonSerializable(typeof(ReplacementRequest))]
internal sealed partial class BrokerV2RequestContext : JsonSerializerContext;

[JsonSourceGenerationOptions(
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    RespectNullableAnnotations = true,
    WriteIndented = false,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip)]
[JsonSerializable(typeof(HealthResponse))]
[JsonSerializable(typeof(CapabilitiesResponse))]
[JsonSerializable(typeof(EvaluationResponse))]
[JsonSerializable(typeof(ExecutionResponse))]
[JsonSerializable(typeof(BypassResponse))]
[JsonSerializable(typeof(StatusResponse))]
[JsonSerializable(typeof(CancelResponse))]
[JsonSerializable(typeof(ManagementResponse))]
[JsonSerializable(typeof(ValidationResponse))]
[JsonSerializable(typeof(ReplacementResponse))]
[JsonSerializable(typeof(ErrorResponse))]
internal sealed partial class BrokerV2ResponseContext : JsonSerializerContext;

/// <summary>The checks of a body's structure that the library's binding does not make.</summary>
internal static class JsonStructure
{
    /// <summary>
    /// Rejects a body whose top-level value is not an object, a defined key repeated within an object after
    /// escapes are decoded, <c>null</c>, and a number written <c>-0</c>, then leaves the rest to binding.
    /// The value of a member that the object's type does not define is skipped unexamined: a client ignores
    /// such a member in a response, and binding rejects it in a request
    /// (<see cref="JsonUnmappedMemberHandling.Disallow"/> on the request context).
    /// </summary>
    public static void Check(ReadOnlySpan<byte> utf8Json, JsonSerializerContext context, Type messageType)
    {
        var reader = new Utf8JsonReader(utf8Json, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Disallow });
        if (!reader.Read())
        {
            throw new JsonException("The body is empty.");
        }

        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("The body is not a JSON object.");
        }

        CheckValue(ref reader, context, messageType);

        // Reading past the top-level value rejects trailing content.
        if (reader.Read())
        {
            throw new JsonException("The body has content after the message.");
        }
    }

    // The reader is at the first token of the value, whose type is `type` or unknown when null.
    private static void CheckValue(ref Utf8JsonReader reader, JsonSerializerContext context, Type? type)
    {
        type = type is null ? null : Nullable.GetUnderlyingType(type) ?? type;
        switch (reader.TokenType)
        {
            case JsonTokenType.Null:
                throw new JsonException("null is not a value of the wire contract.");
            case JsonTokenType.Number:
                if (reader.ValueSpan.SequenceEqual("-0"u8))
                {
                    throw new JsonException("An integer is not written -0.");
                }

                break;
            case JsonTokenType.StartObject:
                CheckObject(ref reader, context, type);
                break;
            case JsonTokenType.StartArray:
                Type? element = type is null ? null : ElementType(type);
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                {
                    CheckValue(ref reader, context, element);
                }

                break;
        }
    }

    private static void CheckObject(ref Utf8JsonReader reader, JsonSerializerContext context, Type? type)
    {
        JsonTypeInfo? info = type is null ? null : context.GetTypeInfo(type);
        bool known = info is { Kind: JsonTypeInfoKind.Object };
        var keys = new HashSet<string>(StringComparer.Ordinal);
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            string name = reader.GetString()!;
            reader.Read();

            JsonPropertyInfo? property = null;
            if (known)
            {
                foreach (JsonPropertyInfo candidate in info!.Properties)
                {
                    if (string.Equals(candidate.Name, name, StringComparison.Ordinal))
                    {
                        property = candidate;
                        break;
                    }
                }

                if (property is null)
                {
                    reader.Skip();
                    continue;
                }
            }

            if (!keys.Add(name))
            {
                throw new JsonException($"The key '{name}' is repeated.");
            }

            CheckValue(ref reader, context, property?.PropertyType);
        }
    }

    private static Type? ElementType(Type type)
    {
        if (type.IsArray)
        {
            return type.GetElementType();
        }

        return type.IsGenericType && type.GenericTypeArguments.Length == 1 ? type.GenericTypeArguments[0] : null;
    }
}