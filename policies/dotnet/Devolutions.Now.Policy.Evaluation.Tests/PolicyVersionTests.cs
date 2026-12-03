using Xunit;

namespace Devolutions.Now.Policy.Evaluation.Tests;

public sealed class PolicyVersionTests
{
    private static PolicyVersion Parse(string text)
    {
        Assert.True(PolicyVersion.TryParse(text, out PolicyVersion? version), text);
        return version;
    }

    // oracle: contract policies/CONTRACT.policy.md §version-scheme, "Release components compare numerically, whatever their length or leading zeros, and missing trailing components count as zero".
    [Theory]
    [InlineData("1.2", "1.2.0")]
    [InlineData("1.007", "1.7")]
    [InlineData("v1", "1")]
    [InlineData("V1.0", "1.0.0.0")]
    [InlineData("1.0.0+a", "1.0.0+b")]
    [InlineData("1.0.0+", "1.0.0")]
    [InlineData("0", "0.0.0")]
    public void EqualVersionsCompareEqual(string a, string b)
    {
        Assert.Equal(0, Parse(a).CompareTo(Parse(b)));
        Assert.Equal(0, Parse(b).CompareTo(Parse(a)));
    }

    // oracle: contract policies/CONTRACT.policy.md §version-scheme and Semantic Versioning 2.0.0 item 11, whose chain is 1.0.0-alpha < 1.0.0-alpha.1 < 1.0.0-alpha.beta < 1.0.0-beta < 1.0.0-beta.2 < 1.0.0-beta.11 < 1.0.0-rc.1 < 1.0.0.
    [Theory]
    [InlineData("1.0.0-alpha", "1.0.0-alpha.1")]
    [InlineData("1.0.0-alpha.1", "1.0.0-alpha.beta")]
    [InlineData("1.0.0-alpha.beta", "1.0.0-beta")]
    [InlineData("1.0.0-beta", "1.0.0-beta.2")]
    [InlineData("1.0.0-beta.2", "1.0.0-beta.11")]
    [InlineData("1.0.0-beta.11", "1.0.0-rc.1")]
    [InlineData("1.0.0-rc.1", "1.0.0")]
    [InlineData("1.9", "1.10")]
    [InlineData("1.18446744073709551615", "1.18446744073709551616")]
    [InlineData("1.99999999999999999999999999", "1.100000000000000000000000000")]
    [InlineData("1.0", "1.0.1")]
    [InlineData("1.0.0-0", "1.0.0-A")]
    public void LowerVersionsCompareLower(string lower, string higher)
    {
        Assert.True(Parse(lower).CompareTo(Parse(higher)) < 0);
        Assert.True(Parse(higher).CompareTo(Parse(lower)) > 0);
    }

    // oracle: contract policies/CONTRACT.policy.md §version-scheme grammar; a pre-release identifier is non-empty, digits-only identifiers have no leading zero, and build metadata uses ASCII letters, digits, `-` and `.`.
    [Theory]
    [InlineData("")]
    [InlineData("v")]
    [InlineData("1.")]
    [InlineData("1..2")]
    [InlineData("1.2-")]
    [InlineData("1.2-alpha..1")]
    [InlineData("1.2-01")]
    [InlineData("1.2+é")]
    [InlineData("1.2+a+b")]
    [InlineData("1.٢2")]
    [InlineData("vv1")]
    [InlineData("1.2 ")]
    public void NonVersionsAreRejected(string text)
    {
        Assert.False(PolicyVersion.TryParse(text, out _));
    }

    // oracle: contract policies/CONTRACT.policy.md §version-scheme, "A version is a pre-release when it has a pre-release".
    [Theory]
    [InlineData("1.0.0-0", true)]
    [InlineData("1.0.0-a.b", true)]
    [InlineData("1.0.0+build", false)]
    [InlineData("1.0.0", false)]
    public void OnlyAPreReleasePartMakesAPreRelease(string text, bool expected)
    {
        Assert.Equal(expected, Parse(text).HasPrerelease);
    }
}