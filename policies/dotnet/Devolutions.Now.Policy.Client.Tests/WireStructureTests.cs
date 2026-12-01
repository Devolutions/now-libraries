using System.Text.Json;

using Xunit;

using V2 = Devolutions.Now.Policy.Api.V2;

namespace Devolutions.Now.Policy.Client.Tests;

/// <summary>How the 2.0 serializer reads an integer written <c>-0</c>.</summary>
public class WireStructureTests
{
    // The contract says only "an integer", so whether -0 is one is open; both readers reject it, because serde_json
    // reads -0 as a float. The bug: one reader accepting a response the other rejects.
    // oracle: reference policies/rust/now-policy-api (serde_json reads -0 as a float, which an i32 member rejects)
    [Fact]
    public void Exit_code_written_minus_zero_is_rejected()
    {
        const string Body =
            """{"Status":"Failed","StartedAt":"2026-03-01T12:00:00Z","CompletedAt":"2026-03-01T12:05:00Z","ExitCode":-0}""";

        Assert.ThrowsAny<JsonException>(() => V2.BrokerV2Serializer.Deserialize<V2.StatusResponse>(Body));
    }
}