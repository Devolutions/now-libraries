namespace Devolutions.Now.Policy.Evaluation;

/// <summary>An instant, read from a contract timestamp such as <c>2026-01-31T12:00:00Z</c> (§timestamps).</summary>
/// <remarks>
/// Timestamps compare as instants, after applying each one's offset, at nanosecond precision.
/// <see cref="DateTimeOffset"/> keeps 100 ns, so it is used only to build a timestamp, never to store or compare one.
/// </remarks>
public readonly struct Timestamp : IEquatable<Timestamp>, IComparable<Timestamp>
{
    private const long TicksPerSecond = 10_000_000;

    /// <summary>Seconds since 0001-01-01T00:00:00Z, negative for an instant before it that an offset reaches.</summary>
    private readonly long _seconds;

    // INVARIANT: _nanoseconds < 1_000_000_000.
    private readonly int _nanoseconds;

    private Timestamp(long seconds, int nanoseconds)
    {
        _seconds = seconds;
        _nanoseconds = nanoseconds;
    }

    /// <summary>Returns the instant of <paramref name="value"/>.</summary>
    public static Timestamp FromDateTimeOffset(DateTimeOffset value)
    {
        long ticks = value.UtcTicks;
        return new(ticks / TicksPerSecond, (int)(ticks % TicksPerSecond) * 100);
    }

    /// <summary>Returns the instant as a <see cref="DateTimeOffset"/> at offset zero.</summary>
    /// <remarks>It truncates below 100 ns, the precision of <see cref="DateTimeOffset"/>, so two timestamps that differ by less than that give equal results.</remarks>
    /// <returns>The instant at UTC.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The instant, once its offset is applied, is before 0001-01-01T00:00:00Z or after 9999-12-31T23:59:59.9999999Z.</exception>
    public DateTimeOffset ToDateTimeOffset()
        => new((_seconds * TicksPerSecond) + (_nanoseconds / 100), TimeSpan.Zero);

    /// <summary>Reads <paramref name="text"/> as a contract timestamp, or returns false when it is not one.</summary>
    public static bool TryParse(string? text, out Timestamp timestamp)
        => TryParse(text.AsSpan(), out timestamp);

    /// <summary>Reads <paramref name="text"/> as a contract timestamp, or returns false when it is not one.</summary>
    public static bool TryParse(ReadOnlySpan<char> text, out Timestamp timestamp)
    {
        timestamp = default;
        int pos = 0;

        if (!Digits(text, ref pos, 4, out int year)
            || !Expect(text, ref pos, '-')
            || !Digits(text, ref pos, 2, out int month)
            || !Expect(text, ref pos, '-')
            || !Digits(text, ref pos, 2, out int day)
            || !Expect(text, ref pos, 'T')
            || !Digits(text, ref pos, 2, out int hour)
            || !Expect(text, ref pos, ':')
            || !Digits(text, ref pos, 2, out int minute)
            || !Expect(text, ref pos, ':')
            || !Digits(text, ref pos, 2, out int second))
        {
            return false;
        }

        int nanoseconds = 0;
        if (pos < text.Length && text[pos] == '.')
        {
            pos++;
            int count = 0;
            while (pos < text.Length && IsDigit(text[pos]))
            {
                if (count == 9)
                {
                    return false;
                }

                nanoseconds = (nanoseconds * 10) + (text[pos] - '0');
                count++;
                pos++;
            }

            if (count == 0)
            {
                return false;
            }

            for (int i = count; i < 9; i++)
            {
                nanoseconds *= 10;
            }
        }

        if (pos >= text.Length)
        {
            return false;
        }

        long offsetMinutes;
        if (text[pos] == 'Z')
        {
            pos++;
            offsetMinutes = 0;
        }
        else if (text[pos] is '+' or '-')
        {
            bool negative = text[pos] == '-';
            pos++;
            if (!Digits(text, ref pos, 2, out int offsetHours)
                || !Expect(text, ref pos, ':')
                || !Digits(text, ref pos, 2, out int offsetMinute)
                || offsetHours > 23
                || offsetMinute > 59)
            {
                return false;
            }

            long magnitude = (offsetHours * 60L) + offsetMinute;
            offsetMinutes = negative ? -magnitude : magnitude;
        }
        else
        {
            return false;
        }

        if (pos != text.Length)
        {
            return false;
        }

        if (year is < 1 or > 9999
            || month is < 1 or > 12
            || day < 1
            || day > DaysInMonth(year, month)
            || hour > 23
            || minute > 59
            || second > 59)
        {
            return false;
        }

        long localSeconds = (DaysSinceEpoch(year, month, day) * 86_400L) + (hour * 3600L) + (minute * 60L) + second;
        timestamp = new(localSeconds - (offsetMinutes * 60), nanoseconds);
        return true;
    }

    public static bool operator ==(Timestamp left, Timestamp right) => left.Equals(right);

    public static bool operator !=(Timestamp left, Timestamp right) => !left.Equals(right);

    public static bool operator <(Timestamp left, Timestamp right) => left.CompareTo(right) < 0;

    public static bool operator >(Timestamp left, Timestamp right) => left.CompareTo(right) > 0;

    public static bool operator <=(Timestamp left, Timestamp right) => left.CompareTo(right) <= 0;

    public static bool operator >=(Timestamp left, Timestamp right) => left.CompareTo(right) >= 0;

    public int CompareTo(Timestamp other)
    {
        int bySeconds = _seconds.CompareTo(other._seconds);
        return bySeconds != 0 ? bySeconds : _nanoseconds.CompareTo(other._nanoseconds);
    }

    public bool Equals(Timestamp other) => _seconds == other._seconds && _nanoseconds == other._nanoseconds;

    public override bool Equals(object? obj) => obj is Timestamp other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(_seconds, _nanoseconds);

    private static bool IsDigit(char c) => c is >= '0' and <= '9';

    private static bool Expect(ReadOnlySpan<char> text, ref int pos, char expected)
    {
        if (pos < text.Length && text[pos] == expected)
        {
            pos++;
            return true;
        }

        return false;
    }

    /// <summary>Reads exactly <paramref name="count"/> ASCII digits as a number.</summary>
    private static bool Digits(ReadOnlySpan<char> text, ref int pos, int count, out int value)
    {
        value = 0;
        if (text.Length - pos < count)
        {
            return false;
        }

        for (int i = 0; i < count; i++)
        {
            char c = text[pos + i];
            if (!IsDigit(c))
            {
                return false;
            }

            value = (value * 10) + (c - '0');
        }

        pos += count;
        return true;
    }

    private static bool IsLeapYear(int year) => (year % 4 == 0 && year % 100 != 0) || year % 400 == 0;

    private static int DaysInMonth(int year, int month) => month switch
    {
        2 => IsLeapYear(year) ? 29 : 28,
        4 or 6 or 9 or 11 => 30,
        _ => 31,
    };

    /// <summary>Returns the days from 0001-01-01 to the given date of the proleptic Gregorian calendar.</summary>
    private static long DaysSinceEpoch(int year, int month, int day)
    {
        long yearsBefore = year - 1;
        long days = (yearsBefore * 365) + (yearsBefore / 4) - (yearsBefore / 100) + (yearsBefore / 400);
        for (int earlier = 1; earlier < month; earlier++)
        {
            days += DaysInMonth(year, earlier);
        }

        return days + (day - 1);
    }
}