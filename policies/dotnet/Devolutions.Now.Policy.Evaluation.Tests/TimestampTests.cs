using Xunit;

namespace Devolutions.Now.Policy.Evaluation.Tests;

public sealed class TimestampTests
{
    private static Timestamp Parse(string text)
    {
        Assert.True(Timestamp.TryParse(text, out Timestamp timestamp), text);
        return timestamp;
    }

    // oracle: contract policies/CONTRACT.policy.md §timestamps, "Timestamps compare as instants, after applying each one's offset, at nanosecond precision."
    // A 100 ns representation would see the first pair as equal.
    [Theory]
    [InlineData("2026-01-01T00:00:00.000000001Z", "2026-01-01T00:00:00.000000002Z")]
    [InlineData("2026-01-01T00:00:00.999999999Z", "2026-01-01T00:00:01Z")]
    [InlineData("2026-01-01T00:00:00+01:00", "2026-01-01T00:00:00Z")]
    [InlineData("2026-01-01T00:00:00Z", "2026-01-01T00:00:00-01:00")]
    [InlineData("0001-01-01T00:00:00+23:59", "0001-01-01T00:00:00Z")]
    public void EarlierInstantsCompareLower(string earlier, string later)
    {
        Assert.True(Parse(earlier) < Parse(later));
        Assert.True(Parse(later) > Parse(earlier));
        Assert.NotEqual(Parse(earlier), Parse(later));
    }

    // oracle: contract policies/CONTRACT.policy.md §timestamps; the same instant written with another offset or a padded fraction is equal.
    [Theory]
    [InlineData("2026-01-01T01:00:00+01:00", "2026-01-01T00:00:00Z")]
    [InlineData("2025-12-31T19:00:00-05:00", "2026-01-01T00:00:00Z")]
    [InlineData("2026-01-01T00:00:00.5Z", "2026-01-01T00:00:00.500000000Z")]
    [InlineData("2026-01-01T00:00:00Z", "2026-01-01T00:00:00-00:00")]
    public void EqualInstantsAreEqual(string a, string b)
    {
        Assert.Equal(Parse(a), Parse(b));
        Assert.Equal(0, Parse(a).CompareTo(Parse(b)));
        Assert.Equal(Parse(a).GetHashCode(), Parse(b).GetHashCode());
    }

    // oracle: contract policies/CONTRACT.policy.md §timestamps, "any other string is InvalidValue".
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2026-01-01T00:00:00")]
    [InlineData("2026-01-01t00:00:00Z")]
    [InlineData("2026-01-01T00:00:00z")]
    [InlineData("2026-01-01T00:00:00.Z")]
    [InlineData("2026-01-01T00:00:00.1234567890Z")]
    [InlineData("2026-01-01T00:00:60Z")]
    [InlineData("2026-02-29T00:00:00Z")]
    [InlineData("0000-01-01T00:00:00Z")]
    [InlineData("2026-01-01T00:00:00+24:00")]
    [InlineData("2026-01-01T00:00:00+00:60")]
    [InlineData("2026-01-01T00:00:00Z ")]
    [InlineData("٢026-01-01T00:00:00Z")]
    public void NonTimestampsAreRejected(string? text)
    {
        Assert.False(Timestamp.TryParse(text, out _));
    }

    // oracle: contract policies/CONTRACT.policy.md §timestamps, "the date exists in the Gregorian calendar": 2024 and 2000 are leap years, 2100 is not.
    [Theory]
    [InlineData("2024-02-29T00:00:00Z", true)]
    [InlineData("2000-02-29T00:00:00Z", true)]
    [InlineData("2100-02-29T00:00:00Z", false)]
    [InlineData("9999-12-31T23:59:59.999999999Z", true)]
    public void LeapDaysFollowTheGregorianCalendar(string text, bool valid)
    {
        Assert.Equal(valid, Timestamp.TryParse(text, out _));
    }

    // oracle: spec .NET API reference, DateTimeOffset.UtcTicks: it counts 100 ns from 0001-01-01T00:00:00Z, so 2026-01-01T00:00:00.0000001Z is one tick after 2026-01-01T00:00:00Z.
    [Fact]
    public void FromDateTimeOffsetKeepsTheInstant()
    {
        DateTimeOffset local = new(2026, 1, 1, 2, 0, 0, TimeSpan.FromHours(2));

        Assert.Equal(Parse("2026-01-01T00:00:00Z"), Timestamp.FromDateTimeOffset(local));
        Assert.Equal(Parse("2026-01-01T00:00:00.0000001Z"), Timestamp.FromDateTimeOffset(local.AddTicks(1)));
    }

    // oracle: spec .NET API reference, DateTimeOffset: it has 100 ns ticks, so reading back drops what is below them; the instant is reported at offset zero.
    [Theory]
    [InlineData("2026-01-01T00:00:00Z", "2026-01-01T00:00:00.0000000+00:00")]
    [InlineData("2026-01-01T01:30:00+01:30", "2026-01-01T00:00:00.0000000+00:00")]
    [InlineData("2026-01-01T00:00:00.1234567Z", "2026-01-01T00:00:00.1234567+00:00")]
    [InlineData("2026-01-01T00:00:00.123456789Z", "2026-01-01T00:00:00.1234567+00:00")]
    [InlineData("2026-01-01T00:00:00.000000099Z", "2026-01-01T00:00:00.0000000+00:00")]
    [InlineData("9999-12-31T23:59:59.999999999Z", "9999-12-31T23:59:59.9999999+00:00")]
    [InlineData("0001-01-01T00:00:00Z", "0001-01-01T00:00:00.0000000+00:00")]
    public void ToDateTimeOffsetTruncatesBelowOneHundredNanoseconds(string text, string expected)
    {
        DateTimeOffset value = Parse(text).ToDateTimeOffset();

        Assert.Equal(DateTimeOffset.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), value);
        Assert.Equal(TimeSpan.Zero, value.Offset);
    }

    // oracle: property round-trip; a Timestamp read from a DateTimeOffset gives the same instant back.
    [Fact]
    public void ToDateTimeOffsetUndoesFromDateTimeOffset()
    {
        var value = new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.FromHours(2)).AddTicks(1234567);

        Assert.Equal(value, Timestamp.FromDateTimeOffset(value).ToDateTimeOffset());
    }

    // oracle: contract policies/CONTRACT.policy.md §timestamps allows an offset that puts the instant before year 1 or after year 9999, which DateTimeOffset cannot hold.
    [Theory]
    [InlineData("0001-01-01T00:00:00+23:59")]
    [InlineData("9999-12-31T23:59:59-00:01")]
    public void ToDateTimeOffsetRejectsAnInstantOutsideItsRange(string text)
    {
        Timestamp instant = Parse(text);

        Assert.Throws<ArgumentOutOfRangeException>(() => instant.ToDateTimeOffset());
    }
}