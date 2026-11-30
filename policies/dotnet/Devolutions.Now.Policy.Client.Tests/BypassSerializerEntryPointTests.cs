using System.Text.Json;
using System.Text.Json.Nodes;

using Devolutions.Now.Policy.Api;

using Xunit;

namespace Devolutions.Now.Policy.Client.Tests;

/// <summary>Bypass responses are validated identically by both deserialization helpers and by serialization.</summary>
public sealed class BypassSerializerEntryPointTests
{
    private const string Valid = """
        {"ResponseKind":"GrantExecutionResponse","ResponseVersion":"1.0",
         "Server":{"ServerVersion":"1.2.3","Transport":"HttpNamedPipe"},
         "RequestId":"0b3e6f0e-5d58-4a0e-9d2c-1f4f1c6c8a11",
         "ReceivedAt":"2026-11-15T05:07:42Z","CompletedAt":"2026-11-15T05:07:43Z",
         "Request":{"Manager":"Winget"},"Authorization":{"Kind":"RemoteGrant"},
         "Operation":{"OperationId":"op-1","Status":"Running","SubmittedAt":"2026-11-15T05:07:42Z"}}
        """;

    public static TheoryData<string> Malformed() => new()
    {
        Valid.Replace("\"Kind\":\"RemoteGrant\"", "\"Kind\":\"RemoteGrant\",\"Extra\":1"),
        Valid.Replace("\"Winget\"", "\"Winget\",\"Policy\":null"),
        Valid.Replace("\"Status\":\"Running\"", "\"Status\":\"Running\",\"Status\":\"Running\""),
        Valid.Replace("2026-11-15T05:07:43Z", "2026-11-15T14:07:43+09:00"),
        Valid.Replace("\"1.0\"", "\"1.1\""),
        Valid.Replace("\"Winget\"", "\"winget\""),
        // oracle: RFC 3339 requires seconds.
        Valid.Replace("2026-11-15T05:07:42Z\",\"Completed", "2026-11-15T05:07Z\",\"Completed"),
        // oracle: the Rust broker's ResourceId and PackageIdentifier rules, so both languages accept the same documents.
        Valid.Replace("\"op-1\"", "\"op 1\""),
        Valid.Replace("\"op-1\"", $"\"{new string('o', 129)}\""),
        Valid.Replace("\"Winget\"", "\"Winget\",\"PackageId\":\"\""),
        Valid.Replace("\"Winget\"", "\"Winget\",\"PackageId\":\"foo;bar\""),
    };

    [Fact]
    public void Both_deserializers_accept_a_valid_response()
    {
        Assert.Equal(BypassAuthorizationKind.BypassToken, BrokerSerializer.Deserialize<BypassExecutionResponse>(Valid)!.Authorization.Kind);
        Assert.Equal("op-1", BrokerSerializer.DeserializeStrict<BypassExecutionResponse>(Valid)!.Operation.OperationId);
    }

    [Theory]
    [MemberData(nameof(Malformed))]
    public void Both_deserializers_reject_malformed_responses(string json)
    {
        Assert.Throws<JsonException>(() => BrokerSerializer.Deserialize<BypassExecutionResponse>(json));
        Assert.Throws<JsonException>(() => BrokerSerializer.DeserializeStrict<BypassExecutionResponse>(json));
    }

    // oracle: contract Devolutions/devolutions-gateway@e0e75f634940:crates/agent-channel-proto/CONTRACT.package-management.md §broker-grant-response
    [Theory]
    [MemberData(nameof(Malformed))]
    public void Public_options_reject_malformed_responses(string json)
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<BypassExecutionResponse>(json, BrokerSerializer.Options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<BypassExecutionResponse>(json, BrokerSerializer.PrettyOptions));
    }

    // oracle: contract Devolutions/devolutions-gateway@e0e75f634940:crates/agent-channel-proto/CONTRACT.package-management.md §broker-grant-response
    [Fact]
    public void Public_options_reject_an_invalid_response_on_serialization()
    {
        var response = JsonSerializer.Deserialize<BypassExecutionResponse>(Valid, BrokerSerializer.Options)!;
        response.Request.PackageId = "foo;bar";
        Assert.Throws<JsonException>(() => JsonSerializer.Serialize(response, BrokerSerializer.Options));
        Assert.Throws<JsonException>(() => JsonSerializer.Serialize(response, BrokerSerializer.PrettyOptions));
    }

    // oracle: contract Devolutions/devolutions-gateway@e0e75f634940:crates/agent-channel-proto/CONTRACT.package-management.md §broker-grant-response
    [Fact]
    public void Null_is_rejected_by_every_entry_point()
    {
        Assert.Throws<JsonException>(() => BrokerSerializer.Deserialize<BypassExecutionResponse>("null"));
        Assert.Throws<JsonException>(() => BrokerSerializer.DeserializeStrict<BypassExecutionResponse>("null"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<BypassExecutionResponse>("null", BrokerSerializer.Options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<BypassExecutionResponse>("null", BrokerSerializer.PrettyOptions));
        Assert.Throws<ArgumentNullException>(() => BrokerSerializer.Serialize<BypassExecutionResponse>(null!));
        Assert.Throws<ArgumentNullException>(() => JsonSerializer.Serialize<BypassExecutionResponse?>(null, BrokerSerializer.Options));
        Assert.Throws<ArgumentNullException>(() => JsonSerializer.Serialize<BypassExecutionResponse?>(null, BrokerSerializer.PrettyOptions));
    }

    [Fact]
    public void Serialize_rejects_a_response_that_breaks_the_contract()
    {
        var response = BrokerSerializer.Deserialize<BypassExecutionResponse>(Valid)!;
        response.CompletedAt = response.CompletedAt.ToOffset(TimeSpan.FromHours(9));
        Assert.Throws<JsonException>(() => BrokerSerializer.Serialize(response));
        Assert.Throws<JsonException>(() => BrokerSerializer.Serialize(new BypassExecutionResponse()));
    }

    [Fact]
    public void Legacy_execution_response_still_ignores_unknown_members_when_not_strict()
    {
        var legacy = JsonNode.Parse(
            """{"ResponseKind":"ExecutionResponse","Unknown":1}""")!.ToJsonString();
        Assert.NotNull(BrokerSerializer.Deserialize<ExecutionResponse>(legacy));
        Assert.Throws<JsonException>(() => BrokerSerializer.DeserializeStrict<ExecutionResponse>(legacy));
    }
}