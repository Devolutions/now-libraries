using System.Text.Json;

using Xunit;

using V2 = Devolutions.Now.Policy.Api.V2;

namespace Devolutions.Now.Policy.Client.Tests;

/// <summary>How the 2.0 serializer treats response members the contract does not define, and the integer <c>-0</c>.</summary>
public class WireStructureTests
{
    private const string Decision =
        """{"Outcome":"Allow","Check":"AllowRules","Rules":[],"OptIns":[],"Audited":false%EXTRA%}""";

    // A client ignores a response member the contract does not define, whatever its value holds. The bug: the
    // structural pass rejected null and repeated keys inside members the type does not define.
    // oracle: contract policies/CONTRACT.wire.md §json
    [Fact]
    public void Undefined_member_holding_null_is_ignored()
    {
        V2.HealthResponse response = V2.BrokerV2Serializer.Deserialize<V2.HealthResponse>("""{"Status":"Ready","Future":null}""");

        Assert.Equal("""{"Status":"Ready"}""", V2.BrokerV2Serializer.Serialize(response));
    }

    // oracle: contract policies/CONTRACT.wire.md §json
    [Fact]
    public void Undefined_member_repeated_is_ignored()
    {
        V2.HealthResponse response = V2.BrokerV2Serializer.Deserialize<V2.HealthResponse>("""{"Status":"Ready","F":1,"F":2}""");

        Assert.Equal("""{"Status":"Ready"}""", V2.BrokerV2Serializer.Serialize(response));
    }

    // oracle: contract policies/CONTRACT.wire.md §json
    [Fact]
    public void Undefined_member_holding_null_inside_a_defined_member_is_ignored()
    {
        string body = """{"Decision":""" + Decision.Replace("%EXTRA%", ""","Future":null""") +
            ""","Policy":{"Id":"p","Revision":1},"EvaluatedAt":"2026-03-01T12:34:56Z"}""";
        string expected = """{"Decision":""" + Decision.Replace("%EXTRA%", "") +
            ""","Policy":{"Id":"p","Revision":1},"EvaluatedAt":"2026-03-01T12:34:56Z"}""";

        V2.EvaluationResponse response = V2.BrokerV2Serializer.Deserialize<V2.EvaluationResponse>(body);

        Assert.Equal(expected, V2.BrokerV2Serializer.Serialize(response));
    }

    // The contract says only "an integer". Rejecting -0 is the stricter reading the Rust types share, because
    // serde_json reads -0 as a float.
    // oracle: contract policies/CONTRACT.wire.md §json
    [Fact]
    public void Exit_code_written_minus_zero_is_rejected()
    {
        const string Body =
            """{"Status":"Failed","StartedAt":"2026-03-01T12:00:00Z","CompletedAt":"2026-03-01T12:05:00Z","ExitCode":-0}""";

        Assert.ThrowsAny<JsonException>(() => V2.BrokerV2Serializer.Deserialize<V2.StatusResponse>(Body));
    }
}