using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json.Serialization;

namespace Devolutions.Now.Policy.Api.V2;

/// <summary>
/// A timestamp of the wire contract: <c>YYYY-MM-DDTHH:MM:SS</c>, optionally followed by <c>.</c> and
/// 1 to 9 digits, then <c>Z</c>, <c>+HH:MM</c> or <c>-HH:MM</c>. It holds the text it was read from,
/// because <see cref="DateTimeOffset"/> holds 7 fractional digits and the wire holds 9.
/// Equality and hashing compare instants at nanosecond precision, as the policy contract has timestamps compare,
/// so two texts with different offsets or trailing zeros can be equal.
/// </summary>
[JsonConverter(typeof(TimestampConverter))]
public sealed class Timestamp : IEquatable<Timestamp>
{
    private Timestamp(string text)
    {
        Text = text;
    }

    /// <summary>The timestamp as written on the wire.</summary>
    public string Text { get; }

    /// <summary>
    /// Writes an instant in UTC with the offset <c>Z</c> and the fraction of a second with its
    /// trailing zeros removed, which is absent when the instant has no fraction.
    /// </summary>
    public static Timestamp FromDateTimeOffset(DateTimeOffset value)
    {
        DateTime utc = value.UtcDateTime;
        string text = utc.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);
        long fraction = utc.Ticks % TimeSpan.TicksPerSecond;
        if (fraction != 0)
        {
            text += "." + fraction.ToString("D7", CultureInfo.InvariantCulture).TrimEnd('0');
        }

        return new Timestamp(text + "Z");
    }

    /// <summary>Reads a timestamp, throwing <see cref="FormatException"/> when the text is not one.</summary>
    public static Timestamp Parse(string text) =>
        TryParse(text, out Timestamp? timestamp)
            ? timestamp
            : throw new FormatException($"'{text}' is not a timestamp.");

    public static bool TryParse(string? text, [NotNullWhen(true)] out Timestamp? timestamp)
    {
        timestamp = null;
        if (text is null || !IsValid(text))
        {
            return false;
        }

        timestamp = new Timestamp(text);
        return true;
    }

    public bool Equals(Timestamp? other) => other is not null && Instant() == other.Instant();

    public override bool Equals(object? obj) => Equals(obj as Timestamp);

    public override int GetHashCode() => Instant().GetHashCode();

    public override string ToString() => Text;

    /// <summary>The instant as whole seconds in UTC since 0001-01-01, which may be negative, and nanoseconds.</summary>
    private (long Seconds, int Nanoseconds) Instant()
    {
        string s = Text;
        var local = new DateTime(Number(s, 0, 4), Number(s, 5, 2), Number(s, 8, 2), Number(s, 11, 2), Number(s, 14, 2), Number(s, 17, 2), DateTimeKind.Unspecified);

        int index = 19;
        int nanoseconds = 0;
        if (s[index] == '.')
        {
            int start = ++index;
            while (s[index] is >= '0' and <= '9')
            {
                index++;
            }

            nanoseconds = Number(s.Substring(start, index - start).PadRight(9, '0'), 0, 9);
        }

        long offsetSeconds = s[index] == 'Z'
            ? 0
            : (s[index] == '-' ? -1 : 1) * ((Number(s, index + 1, 2) * 60L) + Number(s, index + 4, 2)) * 60;

        return ((local.Ticks / TimeSpan.TicksPerSecond) - offsetSeconds, nanoseconds);
    }

    private static bool IsValid(string s)
    {
        // YYYY-MM-DDTHH:MM:SS is 19 characters.
        if (s.Length < 20 ||
            !Digits(s, 0, 4) || s[4] != '-' ||
            !Digits(s, 5, 2) || s[7] != '-' ||
            !Digits(s, 8, 2) || s[10] != 'T' ||
            !Digits(s, 11, 2) || s[13] != ':' ||
            !Digits(s, 14, 2) || s[16] != ':' ||
            !Digits(s, 17, 2))
        {
            return false;
        }

        int year = Number(s, 0, 4);
        int month = Number(s, 5, 2);
        int day = Number(s, 8, 2);
        if (year < 1 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month) ||
            Number(s, 11, 2) > 23 || Number(s, 14, 2) > 59 || Number(s, 17, 2) > 59)
        {
            return false;
        }

        int index = 19;
        if (s[index] == '.')
        {
            int start = ++index;
            while (index < s.Length && s[index] is >= '0' and <= '9')
            {
                index++;
            }

            if (index - start is < 1 or > 9)
            {
                return false;
            }
        }

        if (index == s.Length - 1 && s[index] == 'Z')
        {
            return true;
        }

        return s.Length - index == 6 &&
            s[index] is '+' or '-' &&
            Digits(s, index + 1, 2) && s[index + 3] == ':' && Digits(s, index + 4, 2) &&
            Number(s, index + 1, 2) <= 23 && Number(s, index + 4, 2) <= 59;
    }

    private static bool Digits(string s, int start, int count)
    {
        if (start + count > s.Length)
        {
            return false;
        }

        for (int i = start; i < start + count; i++)
        {
            if (s[i] is < '0' or > '9')
            {
                return false;
            }
        }

        return true;
    }

    private static int Number(string s, int start, int count) =>
        int.Parse(s.AsSpan(start, count), NumberStyles.None, CultureInfo.InvariantCulture);
}