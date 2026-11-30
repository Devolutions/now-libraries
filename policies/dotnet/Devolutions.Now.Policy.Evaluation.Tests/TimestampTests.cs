using Xunit;

namespace Devolutions.Now.Policy.Evaluation.Tests;

public sealed class TimestampTests
{
    private static Timestamp Parse(string text)
    {
        Assert.True(Timestamp.TryParse(text, out Timestamp timestamp), text);
        return timestamp;
    }

    // oracle: contract §timestamps, "Timestamps compare as instants, after applying each one's offset, at nanosecond precision."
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

    // oracle: contract §timestamps; the same instant written with another offset or a padded fraction is equal.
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

    // oracle: contract §timestamps, "any other string is InvalidValue".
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

    // oracle: contract §timestamps, "the date exists in the Gregorian calendar": 2024 and 2000 are leap years, 2100 is not.
    [Theory]
    [InlineData("2024-02-29T00:00:00Z", true)]
    [InlineData("2000-02-29T00:00:00Z", true)]
    [InlineData("2100-02-29T00:00:00Z", false)]
    [InlineData("9999-12-31T23:59:59.999999999Z", true)]
    public void LeapDaysFollowTheGregorianCalendar(string text, bool valid)
    {
        Assert.Equal(valid, Timestamp.TryParse(text, out _));
    }

    // oracle: DateTimeOffset.UtcTicks counts 100 ns from 0001-01-01T00:00:00Z, so 2026-01-01T00:00:00.0000001Z is one tick after 2026-01-01T00:00:00Z.
    [Fact]
    public void FromDateTimeOffsetKeepsTheInstant()
    {
        DateTimeOffset local = new(2026, 1, 1, 2, 0, 0, TimeSpan.FromHours(2));

        Assert.Equal(Parse("2026-01-01T00:00:00Z"), Timestamp.FromDateTimeOffset(local));
        Assert.Equal(Parse("2026-01-01T00:00:00.0000001Z"), Timestamp.FromDateTimeOffset(local.AddTicks(1)));
    }
}