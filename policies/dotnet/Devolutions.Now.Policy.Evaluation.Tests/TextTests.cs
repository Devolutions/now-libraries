using Xunit;

namespace Devolutions.Now.Policy.Evaluation.Tests;

public sealed class TextTests
{
    // oracle: contract policies/CONTRACT.policy.md §text-comparison; simple uppercase mappings of UnicodeData.txt, Unicode 16.0.0.
    // U+0131 maps to U+0049, U+10428 to U+10400 (a pair of UTF-16 units each), U+1E943 to U+1E921 (the last mapping of the file), and U+212A KELVIN SIGN and U+00DF have no simple uppercase.
    [Theory]
    [InlineData("a", "A", true)]
    [InlineData("\u00E9", "\u00C9", true)]
    [InlineData("\u0131", "I", true)]
    [InlineData("\U00010428", "\U00010400", true)]
    [InlineData("\U0001E943", "\U0001E921", true)]
    [InlineData("x\U00010428y", "X\U00010400Y", true)]
    [InlineData("\u212A", "k", false)]
    [InlineData("\u212A", "K", false)]
    [InlineData("stra\u00DFe", "STRASSE", false)]
    [InlineData("a", "aa", false)]
    [InlineData("", "", true)]
    public void EqualsIgnoreCaseUsesTheSimpleUppercaseTable(string a, string b, bool expected)
    {
        Assert.Equal(expected, Text.EqualsIgnoreCase(a, b));
        Assert.Equal(expected, Text.EqualsIgnoreCase(b, a));
    }

    // oracle: contract policies/CONTRACT.policy.md §manager-scoop and §managers, "ignoring ASCII case": only a-z and A-Z fold.
    [Theory]
    [InlineData("Winget", "wINGET", true)]
    [InlineData("\u00E9", "\u00C9", false)]
    [InlineData("\u212A", "k", false)]
    [InlineData("\u0131", "I", false)]
    [InlineData("a", "ab", false)]
    public void EqualsAsciiIgnoreCaseFoldsOnlyAsciiLetters(string a, string b, bool expected)
    {
        Assert.Equal(expected, Text.EqualsAsciiIgnoreCase(a, b));
    }

    // oracle: PropList.txt (White_Space) and DerivedCoreProperties.txt (Default_Ignorable_Code_Point) of Unicode 16.0.0, as §reading cites them.
    [Theory]
    [InlineData(0x0020, true, false)]
    [InlineData(0x0085, true, false)]
    [InlineData(0x00A0, true, false)]
    [InlineData(0x2028, true, false)]
    [InlineData(0x3000, true, false)]
    [InlineData(0x0041, false, false)]
    [InlineData(0x180E, false, true)]
    [InlineData(0x200B, false, true)]
    [InlineData(0x00AD, false, true)]
    [InlineData(0xFEFF, false, true)]
    [InlineData(0xE0001, false, true)]
    [InlineData(0x10FFFF, false, false)]
    public void CharacterPropertiesComeFromTheGeneratedTables(int codePoint, bool whiteSpace, bool defaultIgnorable)
    {
        Assert.Equal(whiteSpace, Text.IsWhiteSpace(codePoint));
        Assert.Equal(defaultIgnorable, Text.IsDefaultIgnorable(codePoint));
    }

    // oracle: contract policies/CONTRACT.policy.md §patterns; `*` matches zero or more characters, the pattern matches the whole value, and a character is a code point.
    [Theory]
    [InlineData("abc", "abc", true)]
    [InlineData("abc", "abx", false)]
    [InlineData("*", "", true)]
    [InlineData("*", "anything", true)]
    [InlineData("a*", "", false)]
    [InlineData("a*c", "abc", true)]
    [InlineData("a*c", "ac", true)]
    [InlineData("a*a", "a", false)]
    [InlineData("a**c", "ac", true)]
    [InlineData("a**c", "abc", true)]
    [InlineData("a***", "a", true)]
    [InlineData("**", "", true)]
    [InlineData("*b*", "abc", true)]
    [InlineData("*b*", "ac", false)]
    [InlineData("*aab*", "aaab", true)]
    [InlineData("*ab*ab*c", "abxabxabc", true)]
    [InlineData("*ab*ab*c", "abxac", false)]
    [InlineData("*a*a*", "a", false)]
    [InlineData("*a*a*", "aa", true)]
    [InlineData("*aabaaaa*", "aabaaabaaaa", true)]
    [InlineData("A*", "a", false)]
    [InlineData("\U00010428*", "\U00010428\U00010428", true)]
    public void ExactPatternsMatchTheWholeValue(string pattern, string value, bool expected)
    {
        Assert.Equal(expected, Text.PatternMatchesExact(pattern, value));
    }

    // oracle: mutant; a matcher whose allocation grows with the pattern instead of the value lets a pattern within the document size limit cost hundreds of megabytes per request.
    // The patterns hold a million characters, and the bound is far below the size of any array of that length.
    [Fact]
    public void MatchingAllocatesInProportionToTheValueNotThePattern()
    {
        string[] patterns =
        [
            "*" + new string('a', 1_000_000) + "*",
            new string('*', 1_000_000),
            new string('a', 1_000_000),
            "*b*" + new string('a', 1_000_000),
        ];
        const string Value = "abc";
        (string Name, Func<string, string, bool> Match)[] matchers = [("exact", Text.PatternMatchesExact), ("ignoring case", Text.PatternMatchesIgnoreCase)];

        foreach (string pattern in patterns)
        {
            foreach ((string name, Func<string, string, bool> match) in matchers)
            {
                match(pattern, Value);
                long before = GC.GetAllocatedBytesForCurrentThread();
                bool matched = match(pattern, Value);
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

                Assert.Equal(pattern.All(static c => c == '*'), matched);
                Assert.True(allocated < 64 * 1024, $"allocated {allocated} bytes matching {name} for pattern {Array.IndexOf(patterns, pattern)}");
            }
        }
    }

    // oracle: contract policies/CONTRACT.policy.md §patterns and §text-comparison.
    [Theory]
    [InlineData("A*", "abc", true)]
    [InlineData("*B*", "aBc", true)]
    [InlineData("\U00010400*", "\U00010428x", true)]
    [InlineData("\u212A*", "k", false)]
    [InlineData("a*c", "AbC", true)]
    [InlineData("a*c", "AbD", false)]
    public void PatternsIgnoringCaseCompareCodePointsByTheUppercaseTable(string pattern, string value, bool expected)
    {
        Assert.Equal(expected, Text.PatternMatchesIgnoreCase(pattern, value));
    }

    // oracle: contract policies/CONTRACT.policy.md §grants, "as an install location is normalized, so C:/Apps/* matches C:\Apps\Tool".
    [Theory]
    [InlineData("C:/Apps/*", "C:\\Apps\\*")]
    [InlineData("C:\\\\Apps\\\\\\Tool", "C:\\Apps\\Tool")]
    [InlineData("C:\\Apps\\", "C:\\Apps")]
    [InlineData("C:/Apps//", "C:\\Apps")]
    [InlineData("C:\\", "C:\\")]
    [InlineData("C:/", "C:\\")]
    [InlineData("*", "*")]
    public void LocationPatternsAreNormalizedLikeInstallLocations(string pattern, string expected)
    {
        Assert.Equal(expected, Text.NormalizeLocationPattern(pattern));
    }
}