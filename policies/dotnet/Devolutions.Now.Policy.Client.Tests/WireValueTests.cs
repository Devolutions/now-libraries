using Xunit;

using V2 = Devolutions.Now.Policy.Api.V2;

namespace Devolutions.Now.Policy.Client.Tests;

/// <summary>Behaviour of the 2.0 helpers that the conformance fixtures, which are messages, cannot reach.</summary>
public class WireValueTests
{
    // oracle: contract policies/CONTRACT.policy.md §timestamps (the form)
    // oracle: contract policies/CONTRACT.wire.md §values (the broker writes the offset Z)
    // oracle: mutant (a writer that pads the fraction to 7 digits, or keeps its trailing zeros, which the contract allows but FromDateTimeOffset's documentation excludes)
    [Theory]
    [InlineData("2026-03-09T10:20:30", 0, "2026-03-09T10:20:30Z")]
    [InlineData("2026-03-09T10:20:30", 1, "2026-03-09T10:20:30.0000001Z")]
    [InlineData("2026-03-09T10:20:30", 1_200_000, "2026-03-09T10:20:30.12Z")]
    [InlineData("2026-03-09T10:20:30", 5_000_000, "2026-03-09T10:20:30.5Z")]
    [InlineData("0001-01-01T00:00:00", 0, "0001-01-01T00:00:00Z")]
    [InlineData("9999-12-31T23:59:59", 9_999_999, "9999-12-31T23:59:59.9999999Z")]
    public void Timestamp_from_an_instant_trims_the_fraction(string seconds, long ticksOfSecond, string expected)
    {
        DateTime instant = DateTime.SpecifyKind(DateTime.Parse(seconds, System.Globalization.CultureInfo.InvariantCulture), DateTimeKind.Utc)
            .AddTicks(ticksOfSecond);

        V2.Timestamp timestamp = V2.Timestamp.FromDateTimeOffset(new DateTimeOffset(instant));

        Assert.Equal(expected, timestamp.Text);
        Assert.True(V2.Timestamp.TryParse(timestamp.Text, out _));
    }

    // oracle: contract policies/CONTRACT.policy.md §timestamps
    [Fact]
    public void Timestamp_from_an_instant_with_an_offset_is_written_in_UTC()
    {
        var instant = new DateTimeOffset(2026, 3, 9, 12, 0, 0, TimeSpan.FromHours(2));

        Assert.Equal("2026-03-09T10:00:00Z", V2.Timestamp.FromDateTimeOffset(instant).Text);
    }

    // oracle: contract policies/CONTRACT.policy.md §timestamps
    [Theory]
    [InlineData("2026-03-09T10:20:30Z")]
    [InlineData("2026-03-09T10:20:30.123456789Z")]
    [InlineData("2026-03-09T10:20:30+23:59")]
    [InlineData("2026-03-09T10:20:30.5-01:30")]
    [InlineData("2024-02-29T00:00:00Z")]
    public void Timestamp_keeps_the_text_it_was_read_from(string text)
    {
        Assert.Equal(text, V2.Timestamp.Parse(text).Text);
    }

    // oracle: contract policies/CONTRACT.policy.md §timestamps
    [Theory]
    [InlineData("2025-02-29T00:00:00Z")]
    [InlineData("2026-03-09t10:20:30Z")]
    [InlineData("2026-03-09T10:20:30z")]
    [InlineData("2026-03-09T24:00:00Z")]
    [InlineData("2026-03-09T10:20:30.Z")]
    [InlineData("2026-03-09T10:20:30.1234567890Z")]
    [InlineData("2026-03-09T10:20:30+24:00")]
    [InlineData("2026-03-09T10:20:30")]
    [InlineData("0000-01-01T00:00:00Z")]
    public void Timestamp_rejects_text_outside_the_form(string text)
    {
        Assert.False(V2.Timestamp.TryParse(text, out _));
        Assert.Throws<FormatException>(() => V2.Timestamp.Parse(text));
    }

    // oracle: contract policies/CONTRACT.policy.md §timestamps (timestamps compare as instants, at nanosecond precision)
    [Theory]
    [InlineData("2026-01-02T03:04:05.500000000Z", "2026-01-02T03:04:05.5Z")]
    [InlineData("2026-01-02T05:04:05.5+02:00", "2026-01-02T03:04:05.5Z")]
    [InlineData("2026-01-01T23:34:05.5-03:30", "2026-01-02T03:04:05.5Z")]
    [InlineData("0001-01-01T00:30:00+00:30", "0001-01-01T00:00:00Z")]
    [InlineData("9999-12-31T00:00:00-23:59", "9999-12-31T23:59:00Z")]
    [InlineData("0001-01-01T00:00:00+00:30", "0001-01-01T00:29:00+00:59")]
    [InlineData("9999-12-31T23:30:00-01:00", "9999-12-31T23:59:00-00:31")]
    public void Timestamps_compare_as_instants(string text, string sameInstant)
    {
        V2.Timestamp reference = V2.Timestamp.Parse(sameInstant);
        V2.Timestamp timestamp = V2.Timestamp.Parse(text);

        Assert.Equal(reference, timestamp);
        Assert.Equal(reference.GetHashCode(), timestamp.GetHashCode());
        Assert.Equal(text, timestamp.Text);
    }

    // oracle: contract policies/CONTRACT.policy.md §timestamps (nanosecond precision)
    [Fact]
    public void Timestamps_a_nanosecond_apart_differ()
    {
        Assert.NotEqual(V2.Timestamp.Parse("2026-01-02T03:04:05.5Z"), V2.Timestamp.Parse("2026-01-02T03:04:05.500000001Z"));
        Assert.NotEqual(V2.Timestamp.Parse("0001-01-01T00:00:00+00:30"), V2.Timestamp.Parse("0001-01-01T00:00:00+00:31"));
        Assert.NotEqual(V2.Timestamp.Parse("9999-12-31T23:59:59-00:01"), V2.Timestamp.Parse("9999-12-31T23:59:59-00:02"));
    }

    // oracle: contract policies/CONTRACT.wire.md §endpoints
    [Fact]
    public void Operation_paths_hold_the_operation_id()
    {
        Assert.Equal("/v2/operations/op-1.A_2:x", V2.BrokerV2.OperationPath("op-1.A_2:x"));
        Assert.Equal("/v2/operations/op-1/cancel", V2.BrokerV2.OperationCancelPath("op-1"));
    }

    // oracle: contract policies/CONTRACT.wire.md §endpoints
    [Theory]
    [InlineData("")]
    [InlineData("a/b")]
    [InlineData("a%2Fb")]
    [InlineData("-a")]
    [InlineData("a b")]
    public void Operation_paths_refuse_an_id_that_names_no_operation(string id)
    {
        Assert.Throws<ArgumentException>(() => V2.BrokerV2.OperationPath(id));
        Assert.Throws<ArgumentException>(() => V2.BrokerV2.OperationCancelPath(id));
    }

    // oracle: contract policies/CONTRACT.wire.md §event-channel
    [Fact]
    public void Event_pipe_path_prefixes_the_pipe_namespace()
    {
        Assert.Equal(@"\\.\pipe\op.1-a_B", V2.BrokerV2.EventPipePath("op.1-a_B"));
        Assert.Throws<ArgumentException>(() => V2.BrokerV2.EventPipePath(@"..\other"));
    }

    // oracle: contract policies/CONTRACT.wire.md §transport and contract policies/CONTRACT.wire.md §bypass
    [Fact]
    public void Pipe_name_and_header_are_the_contract_literals()
    {
        Assert.Equal("Devolutions.Now.PackageBroker.v1", V2.BrokerV2.PipeName);
        Assert.Equal("X-Devolutions-Bypass-Token", V2.BrokerV2.BypassTokenHeader);
    }

    // oracle: contract policies/CONTRACT.wire.md §bypass (token grammar): the first character is a letter or digit, and `=` is not in the alphabet.
    [Theory]
    [InlineData("a", true)]
    [InlineData("0", true)]
    [InlineData("Az09._~:-", true)]
    [InlineData("", false)]
    [InlineData("-a", false)]
    [InlineData("_a", false)]
    [InlineData("~a", false)]
    [InlineData(":a", false)]
    [InlineData("a=", false)]
    [InlineData("a b", false)]
    [InlineData("a/b", false)]
    [InlineData("a\u00e9", false)]
    [InlineData("a\n", false)]
    public void Bypass_token_domain(string token, bool valid)
    {
        Assert.Equal(valid, V2.BypassToken.IsValid(token));
    }

    // oracle: contract policies/CONTRACT.wire.md §bypass
    [Fact]
    public void Bypass_token_is_at_most_2048_characters()
    {
        Assert.True(V2.BypassToken.IsValid(new string('a', 2048)));
        Assert.False(V2.BypassToken.IsValid(new string('a', 2049)));
        Assert.False(V2.BypassToken.IsValid(null));
    }
}