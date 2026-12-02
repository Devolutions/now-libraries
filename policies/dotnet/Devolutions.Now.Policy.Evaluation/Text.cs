using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Text;

namespace Devolutions.Now.Policy.Evaluation;

/// <summary>Text comparison and patterns (§text-comparison, §patterns), by code point.</summary>
/// <remarks>
/// Platform casing and character classes differ from the contract, so nothing here uses them.
/// Strings are UTF-16, and every comparison runs over code points.
/// </remarks>
internal static class Text
{
    /// <summary>Returns the simple uppercase mapping of <paramref name="codePoint"/> from <c>UnicodeData.txt</c> of Unicode 16.0.0, or the code point when it has none.</summary>
    internal static int SimpleUppercase(int codePoint)
    {
        ReadOnlySpan<int> table = UnicodeTables.SimpleUppercase;
        int low = 0;
        int high = table.Length / 2;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            int key = table[middle * 2];
            if (key == codePoint)
            {
                return table[(middle * 2) + 1];
            }

            if (key < codePoint)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return codePoint;
    }

    /// <summary>Returns whether <paramref name="a"/> and <paramref name="b"/> are equal ignoring case (§text-comparison).</summary>
    internal static bool EqualsIgnoreCase(string a, string b)
    {
        StringRuneEnumerator runesOfA = a.EnumerateRunes();
        StringRuneEnumerator runesOfB = b.EnumerateRunes();
        while (true)
        {
            bool hasA = runesOfA.MoveNext();
            bool hasB = runesOfB.MoveNext();
            if (hasA != hasB)
            {
                return false;
            }

            if (!hasA)
            {
                return true;
            }

            if (SimpleUppercase(runesOfA.Current.Value) != SimpleUppercase(runesOfB.Current.Value))
            {
                return false;
            }
        }
    }

    /// <summary>Returns whether <paramref name="a"/> and <paramref name="b"/> are equal when only the ASCII letters fold.</summary>
    internal static bool EqualsAsciiIgnoreCase(string a, string b)
    {
        if (a.Length != b.Length)
        {
            return false;
        }

        for (int i = 0; i < a.Length; i++)
        {
            if (AsciiUppercase(a[i]) != AsciiUppercase(b[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static char AsciiUppercase(char c) => c is >= 'a' and <= 'z' ? (char)(c - ('a' - 'A')) : c;

    /// <summary>Returns whether <paramref name="codePoint"/> has the <c>White_Space</c> property in <c>PropList.txt</c> of Unicode 16.0.0.</summary>
    internal static bool IsWhiteSpace(int codePoint) => InRanges(UnicodeTables.WhiteSpace, codePoint);

    /// <summary>Returns whether <paramref name="codePoint"/> has the <c>Default_Ignorable_Code_Point</c> property in <c>DerivedCoreProperties.txt</c> of Unicode 16.0.0.</summary>
    internal static bool IsDefaultIgnorable(int codePoint) => InRanges(UnicodeTables.DefaultIgnorableCodePoint, codePoint);

    private static bool InRanges(ReadOnlySpan<int> ranges, int codePoint)
    {
        int low = 0;
        int high = ranges.Length / 2;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (codePoint < ranges[middle * 2])
            {
                high = middle;
            }
            else if (ranges[(middle * 2) + 1] < codePoint)
            {
                low = middle + 1;
            }
            else
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Returns whether <paramref name="pattern"/> matches the whole of <paramref name="value"/> when characters compare ignoring case.</summary>
    internal static bool PatternMatchesIgnoreCase(string pattern, string value) => PatternMatches(pattern, value, uppercase: true);

    /// <summary>Returns whether <paramref name="pattern"/> matches the whole of <paramref name="value"/> when characters compare exactly.</summary>
    internal static bool PatternMatchesExact(string pattern, string value) => PatternMatches(pattern, value, uppercase: false);

    private static bool PatternMatches(string pattern, string value, bool uppercase)
    {
        int[] valueCodePoints = ToCodePoints(value, uppercase);
        return TryToPatternCodePoints(pattern, uppercase, valueCodePoints.Length, out List<int>? patternCodePoints)
            && WildcardMatches(CollectionsMarshal.AsSpan(patternCodePoints), valueCodePoints);
    }

    private static int[] ToCodePoints(string text, bool uppercase)
    {
        List<int> codePoints = new(text.Length);
        foreach (Rune rune in text.EnumerateRunes())
        {
            codePoints.Add(uppercase ? SimpleUppercase(rune.Value) : rune.Value);
        }

        return [.. codePoints];
    }

    /// <summary>Converts <paramref name="pattern"/> with each run of <c>*</c> collapsed into one, which matches exactly what the run matches (§patterns).</summary>
    /// <remarks>
    /// Returns false as soon as the pattern has more characters other than <c>*</c> than the value has code points, because then nothing matches.
    /// The memory held is therefore bounded by the length of the value, whatever the length of the pattern.
    /// </remarks>
    private static bool TryToPatternCodePoints(string pattern, bool uppercase, int valueLength, [NotNullWhen(true)] out List<int>? codePoints)
    {
        const int Star = '*';

        List<int> converted = new(Math.Min(pattern.Length, (2 * valueLength) + 1));
        int literals = 0;
        foreach (Rune rune in pattern.EnumerateRunes())
        {
            if (rune.Value == Star)
            {
                if (converted.Count == 0 || converted[^1] != Star)
                {
                    converted.Add(Star);
                }

                continue;
            }

            if (++literals > valueLength)
            {
                codePoints = null;
                return false;
            }

            converted.Add(uppercase ? SimpleUppercase(rune.Value) : rune.Value);
        }

        codePoints = converted;
        return true;
    }

    /// <summary>Matches <paramref name="value"/> against <paramref name="pattern"/>, where <c>*</c> matches any sequence of zero or more characters.</summary>
    /// <remarks>
    /// The text before the first <c>*</c> must start the value and the text after the last <c>*</c> must end it.
    /// Each text between two <c>*</c> is then found at its leftmost place after the previous one, which is enough because a later <c>*</c> can absorb whatever an earlier placement skipped.
    /// </remarks>
    // UNTESTED: the work is linear in the lengths of the pattern and the value.
    // A policy can hold thousands of patterns, each matched against every value of a request, so a matcher that backtracks over long near-matches lets a policy within the size limit tie up the evaluator.
    // Keep every search over the value linear, as FindEnd is, when changing this method.
    private static bool WildcardMatches(ReadOnlySpan<int> pattern, ReadOnlySpan<int> value)
    {
        const int Star = '*';

        int firstStar = pattern.IndexOf(Star);
        if (firstStar < 0)
        {
            return pattern.SequenceEqual(value);
        }

        int lastStar = pattern.LastIndexOf(Star);
        ReadOnlySpan<int> prefix = pattern[..firstStar];
        ReadOnlySpan<int> suffix = pattern[(lastStar + 1)..];

        if (!value.StartsWith(prefix))
        {
            return false;
        }

        ReadOnlySpan<int> rest = value[prefix.Length..];
        if (!rest.EndsWith(suffix))
        {
            return false;
        }

        rest = rest[..^suffix.Length];
        if (firstStar == lastStar)
        {
            return true;
        }

        ReadOnlySpan<int> middle = pattern[(firstStar + 1)..lastStar];
        while (true)
        {
            int next = middle.IndexOf(Star);
            ReadOnlySpan<int> segment = next < 0 ? middle : middle[..next];

            int end = FindEnd(rest, segment);
            if (end < 0)
            {
                return false;
            }

            rest = rest[end..];
            if (next < 0)
            {
                return true;
            }

            middle = middle[(next + 1)..];
        }
    }

    /// <summary>Returns the end of the leftmost occurrence of <paramref name="needle"/> in <paramref name="haystack"/>, or -1, searching in linear time (Knuth-Morris-Pratt).</summary>
    private static int FindEnd(ReadOnlySpan<int> haystack, ReadOnlySpan<int> needle)
    {
        if (needle.IsEmpty)
        {
            return 0;
        }

        if (needle.Length > haystack.Length)
        {
            return -1;
        }

        // border[i] is the length of the longest proper prefix of needle[..(i + 1)] that is also its suffix.
        int[] border = new int[needle.Length];
        int length = 0;
        for (int i = 1; i < needle.Length; i++)
        {
            while (length > 0 && needle[i] != needle[length])
            {
                length = border[length - 1];
            }

            if (needle[i] == needle[length])
            {
                length++;
            }

            border[i] = length;
        }

        int matched = 0;
        for (int i = 0; i < haystack.Length; i++)
        {
            while (matched > 0 && haystack[i] != needle[matched])
            {
                matched = border[matched - 1];
            }

            if (haystack[i] == needle[matched])
            {
                matched++;
                if (matched == needle.Length)
                {
                    return i + 1;
                }
            }
        }

        return -1;
    }

    /// <summary>Normalizes a <c>CustomInstallLocation</c> pattern as an install location is normalized (§grants).</summary>
    /// <remarks>Each <c>/</c> becomes <c>\</c>, repeated <c>\</c> collapse, and a trailing <c>\</c> is dropped unless it follows a <c>:</c>.</remarks>
    internal static string NormalizeLocationPattern(string pattern)
    {
        StringBuilder normalized = new(pattern.Length);
        foreach (char c in pattern)
        {
            char mapped = c == '/' ? '\\' : c;
            if (mapped == '\\' && normalized.Length > 0 && normalized[^1] == '\\')
            {
                continue;
            }

            normalized.Append(mapped);
        }

        if (normalized.Length > 0 && normalized[^1] == '\\' && !(normalized.Length > 1 && normalized[^2] == ':'))
        {
            normalized.Length--;
        }

        return normalized.ToString();
    }
}