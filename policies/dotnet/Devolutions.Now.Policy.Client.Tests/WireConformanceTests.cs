using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;

using Xunit;

using V2 = Devolutions.Now.Policy.Api.V2;

namespace Devolutions.Now.Policy.Client.Tests;

/// <summary>
/// Runs the shared wire conformance fixtures (<c>policies/test-data/wire-conformance</c>) against the
/// 2.0 types: every message case, the endpoint table and the error code table.
/// </summary>
public class WireConformanceTests
{
    private static readonly string s_root = ResolveRoot();

    private static readonly Dictionary<string, Func<string, Func<string>>> s_roundTrips = new()
    {
        ["HealthResponse"] = RoundTrip<V2.HealthResponse>,
        ["CapabilitiesResponse"] = RoundTrip<V2.CapabilitiesResponse>,
        ["EvaluationRequest"] = RoundTrip<V2.EvaluationRequest>,
        ["EvaluationResponse"] = RoundTrip<V2.EvaluationResponse>,
        ["ExecutionRequest"] = RoundTrip<V2.ExecutionRequest>,
        ["ExecutionResponse"] = RoundTrip<V2.ExecutionResponse>,
        ["BypassRequest"] = RoundTrip<V2.BypassRequest>,
        ["BypassResponse"] = RoundTrip<V2.BypassResponse>,
        ["StatusResponse"] = RoundTrip<V2.StatusResponse>,
        ["CancelResponse"] = RoundTrip<V2.CancelResponse>,
        ["ManagementResponse"] = RoundTrip<V2.ManagementResponse>,
        ["ValidationRequest"] = RoundTrip<V2.ValidationRequest>,
        ["ValidationResponse"] = RoundTrip<V2.ValidationResponse>,
        ["ReplacementRequest"] = RoundTrip<V2.ReplacementRequest>,
        ["ReplacementResponse"] = RoundTrip<V2.ReplacementResponse>,
        ["ErrorResponse"] = RoundTrip<V2.ErrorResponse>,
    };

    private static readonly Lazy<Dictionary<string, JsonObject>> s_cases = new(LoadCases);

    public static TheoryData<string> MessageCaseNames()
    {
        var data = new TheoryData<string>();
        foreach (string name in s_cases.Value.Keys)
        {
            data.Add(name);
        }

        return data;
    }

    public static TheoryData<string> EndpointKeys()
    {
        var data = new TheoryData<string>();
        foreach (JsonNode? entry in LoadArray("endpoints.json", "endpoints"))
        {
            data.Add(EndpointKey(entry!.AsObject()));
        }

        return data;
    }

    public static TheoryData<string> ErrorCodeNames()
    {
        var data = new TheoryData<string>();
        foreach (JsonNode? entry in LoadArray("error-codes.json", "errorCodes"))
        {
            data.Add((string)entry!["code"]!);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(MessageCaseNames))]
    public void Message_case(string name)
    {
        JsonObject testCase = s_cases.Value[name];
        string type = (string)testCase["type"]!;
        Func<string, Func<string>> read = s_roundTrips.TryGetValue(type, out Func<string, Func<string>>? found)
            ? found
            : throw new InvalidOperationException($"Case '{name}' has the unknown type '{type}'.");

        // JsonNode holds the JSON value null as a null reference, so presence decides which key the case uses.
        string body = testCase.ContainsKey("input") ? ToJson(testCase["input"]) : (string)testCase["inputText"]!;
        JsonObject expect = testCase["expect"]!.AsObject();

        if (expect["rejected"] is not null)
        {
            // Only deserializing decides rejection: a case accepted by the reader fails even when writing it would throw.
            Assert.ThrowsAny<JsonException>(() => read(body));
            return;
        }

        Assert.True((bool)expect["accepted"]!, $"Case '{name}' expects neither acceptance nor rejection.");
        string written = read(body)();
        string expected = expect.ContainsKey("serializesAs") ? ToJson(expect["serializesAs"]) : body;
        Assert.True(
            JsonEqual(JsonDocument.Parse(written).RootElement, JsonDocument.Parse(expected).RootElement),
            $"Case '{name}' serialized as {written}, expected {expected}.");
    }

    [Theory]
    [MemberData(nameof(EndpointKeys))]
    public void Endpoint_row(string key)
    {
        JsonObject row = LoadArray("endpoints.json", "endpoints")
            .Select(entry => entry!.AsObject())
            .Single(entry => EndpointKey(entry) == key);

        V2.Endpoint endpoint = Assert.Single(
            V2.BrokerV2.Endpoints,
            e => e.Method == (string)row["method"]! && e.PathTemplate == (string)row["path"]!);
        Assert.Equal((int)row["bodyLimit"]!, endpoint.BodyLimit);
        Assert.Equal((string)row["client"]!, endpoint.Client.ToString().ToLowerInvariant());
        Assert.Equal((string?)row["requestType"], endpoint.RequestType?.Name);
        Assert.Equal((string)row["responseType"]!, endpoint.ResponseType.Name);
    }

    [Fact]
    public void Endpoints_are_the_fixture_rows_in_order()
    {
        string[] fixture = LoadArray("endpoints.json", "endpoints").Select(entry => EndpointKey(entry!.AsObject())).ToArray();
        string[] actual = V2.BrokerV2.Endpoints.Select(e => $"{e.Method} {e.PathTemplate}").ToArray();

        Assert.Equal(fixture, actual);
    }

    [Theory]
    [MemberData(nameof(ErrorCodeNames))]
    public void Error_code_row(string code)
    {
        JsonObject row = LoadArray("error-codes.json", "errorCodes")
            .Select(entry => entry!.AsObject())
            .Single(entry => (string)entry["code"]! == code);

        Assert.True(Enum.TryParse(code, ignoreCase: false, out V2.ErrorCode parsed), $"{code} is not an ErrorCode.");
        Assert.Equal((int)row["status"]!, V2.BrokerV2.HttpStatus(parsed));
    }

    [Fact]
    public void Error_codes_are_the_fixture_rows_in_order()
    {
        string[] fixture = LoadArray("error-codes.json", "errorCodes").Select(entry => (string)entry!["code"]!).ToArray();
        string[] actual = Enum.GetNames<V2.ErrorCode>();

        Assert.Equal(fixture, actual);
    }

    /// <summary>Deserializes <paramref name="body"/> and returns the call that serializes the result.</summary>
    private static Func<string> RoundTrip<T>(string body)
        where T : notnull
    {
        T value = V2.BrokerV2Serializer.Deserialize<T>(body);
        return () => V2.BrokerV2Serializer.Serialize(value);
    }

    private static string ToJson(JsonNode? node) => node?.ToJsonString() ?? "null";

    private static string EndpointKey(JsonObject entry) => $"{(string)entry["method"]!} {(string)entry["path"]!}";

    private static JsonArray LoadArray(string file, string member) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(s_root, file)))![member]!.AsArray();

    private static Dictionary<string, JsonObject> LoadCases()
    {
        var cases = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        string directory = Path.Combine(s_root, "messages");
        foreach (string file in Directory.GetFiles(directory, "*.json").OrderBy(f => f, StringComparer.Ordinal))
        {
            foreach (JsonNode? node in JsonNode.Parse(File.ReadAllText(file))!["cases"]!.AsArray())
            {
                JsonObject testCase = node!.AsObject();
                string name = (string)testCase["name"]!;
                if (!cases.TryAdd(name, testCase))
                {
                    throw new InvalidOperationException($"The case name '{name}' is not unique.");
                }
            }
        }

        return cases;
    }

    /// <summary>JSON value equality: key order is free, lists compare in order, strings by code points, numbers by value.</summary>
    private static bool JsonEqual(JsonElement a, JsonElement b)
    {
        if (a.ValueKind != b.ValueKind)
        {
            return false;
        }

        switch (a.ValueKind)
        {
            case JsonValueKind.Object:
                var left = a.EnumerateObject().ToDictionary(p => p.Name, p => p.Value, StringComparer.Ordinal);
                var right = b.EnumerateObject().ToDictionary(p => p.Name, p => p.Value, StringComparer.Ordinal);
                return left.Count == right.Count &&
                    left.All(p => right.TryGetValue(p.Key, out JsonElement other) && JsonEqual(p.Value, other));
            case JsonValueKind.Array:
                return a.GetArrayLength() == b.GetArrayLength() &&
                    a.EnumerateArray().Zip(b.EnumerateArray()).All(pair => JsonEqual(pair.First, pair.Second));
            case JsonValueKind.String:
                return string.Equals(a.GetString(), b.GetString(), StringComparison.Ordinal);
            case JsonValueKind.Number:
                return decimal.TryParse(a.GetRawText(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out decimal x) &&
                    decimal.TryParse(b.GetRawText(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out decimal y) &&
                    x == y;
            default:
                return true;
        }
    }

    private static string ResolveRoot([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "..", "test-data", "wire-conformance"));
}