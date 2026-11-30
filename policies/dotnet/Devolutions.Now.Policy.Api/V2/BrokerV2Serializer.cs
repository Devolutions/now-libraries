using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Devolutions.Now.Policy.Api.V2;

/// <summary>
/// Serializes and deserializes the messages of the 2.0 wire contract.
/// Deserializing accepts exactly what the contract accepts and throws <see cref="JsonException"/> for anything else.
/// A request type rejects members the contract does not define and a response type ignores them.
/// Both reject a repeated key, <c>null</c>, a string or integer outside its domain, and a member whose presence
/// disagrees with the contract.
/// Serializing writes optional members only when they are set and does not validate.
/// </summary>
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
            JsonStructure.Check(utf8Json);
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

    private static JsonTypeInfo<T> TypeInfo<T>()
    {
        JsonSerializerContext context = typeof(IWireRequest).IsAssignableFrom(typeof(T))
            ? BrokerV2RequestContext.Default
            : BrokerV2ResponseContext.Default;
        return context.GetTypeInfo(typeof(T)) as JsonTypeInfo<T>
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
    /// Rejects a body whose top-level value is not an object, a key repeated within an object after
    /// escapes are decoded, and <c>null</c> anywhere, then leaves the rest to binding.
    /// </summary>
    public static void Check(ReadOnlySpan<byte> utf8Json)
    {
        var reader = new Utf8JsonReader(utf8Json, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Disallow });
        var keys = new Stack<HashSet<string>>();
        bool first = true;
        while (reader.Read())
        {
            if (first && reader.TokenType != JsonTokenType.StartObject)
            {
                throw new JsonException("The body is not a JSON object.");
            }

            first = false;
            switch (reader.TokenType)
            {
                case JsonTokenType.StartObject:
                    keys.Push(new HashSet<string>(StringComparer.Ordinal));
                    break;
                case JsonTokenType.EndObject:
                    keys.Pop();
                    break;
                case JsonTokenType.PropertyName:
                    if (!keys.Peek().Add(reader.GetString()!))
                    {
                        throw new JsonException($"The key '{reader.GetString()}' is repeated.");
                    }

                    break;
                case JsonTokenType.Null:
                    throw new JsonException("null is not a value of the wire contract.");
            }
        }

        if (first)
        {
            throw new JsonException("The body is empty.");
        }
    }
}