using System.Text.Json;

using Xunit;

using V2 = Devolutions.Now.Policy.Api.V2;

namespace Devolutions.Now.Policy.Client.Tests;

/// <summary>How the 2.0 serializer reads an integer written <c>-0</c>.</summary>
public class WireStructureTests
{
    // The contract says only "an integer", so whether -0 is one is open; the Rust and .NET readers both reject it.
    // The bug: the reader accepting -0 as 0, so it accepts a response the Rust reader rejects.
    [Fact]
    public void Exit_code_written_minus_zero_is_rejected()
    {
        static string Body(string exitCode) =>
            $$"""{"Status":"Completed","StartedAt":"2026-03-01T12:00:00Z","CompletedAt":"2026-03-01T12:05:00Z","ExitCode":{{exitCode}}}""";

        // oracle: contract policies/CONTRACT.wire.md §status
        Assert.Equal(0, V2.BrokerV2Serializer.Deserialize<V2.StatusResponse>(Body("0")).ExitCode);
        // oracle: mutant (the reader accepts -0 as 0)
        Assert.ThrowsAny<JsonException>(() => V2.BrokerV2Serializer.Deserialize<V2.StatusResponse>(Body("-0")));
    }
}