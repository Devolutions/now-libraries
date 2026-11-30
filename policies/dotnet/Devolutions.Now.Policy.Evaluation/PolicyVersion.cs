using System.Diagnostics.CodeAnalysis;

namespace Devolutions.Now.Policy.Evaluation;

/// <summary>A version of the contract's version scheme (§version-scheme).</summary>
internal sealed class PolicyVersion : IComparable<PolicyVersion>
{
    /// <summary>Release components without leading zeros, with trailing zero components removed.</summary>
    private readonly string[] _release;

    /// <summary>Pre-release identifiers; empty when the version has no pre-release.</summary>
    private readonly string[] _prerelease;

    private PolicyVersion(string[] release, int releaseCount, string[] prerelease)
    {
        _release = release;
        ReleaseCount = releaseCount;
        _prerelease = prerelease;
    }

    /// <summary>Gets the number of release components as written.</summary>
    internal int ReleaseCount { get; }

    internal bool HasPrerelease => _prerelease.Length > 0;

    /// <summary>Reads <paramref name="text"/> as a version, or returns false when it is not one.</summary>
    internal static bool TryParse(string text, [NotNullWhen(true)] out PolicyVersion? version)
    {
        version = null;

        if (text.StartsWith('v') || text.StartsWith('V'))
        {
            text = text[1..];
        }

        string? build = null;
        int plus = text.IndexOf('+');
        if (plus >= 0)
        {
            build = text[(plus + 1)..];
            text = text[..plus];
        }

        if (build is not null && !build.All(static c => IsAsciiLetterOrDigit(c) || c is '-' or '.'))
        {
            return false;
        }

        string releaseText = text;
        string? prereleaseText = null;
        int dash = text.IndexOf('-');
        if (dash >= 0)
        {
            releaseText = text[..dash];
            prereleaseText = text[(dash + 1)..];
        }

        List<string> release = [];
        foreach (string component in releaseText.Split('.'))
        {
            if (component.Length == 0 || !component.All(IsAsciiDigit))
            {
                return false;
            }

            release.Add(component.TrimStart('0'));
        }

        int releaseCount = release.Count;
        while (release.Count > 0 && release[^1].Length == 0)
        {
            release.RemoveAt(release.Count - 1);
        }

        List<string> prerelease = [];
        if (prereleaseText is not null)
        {
            foreach (string identifier in prereleaseText.Split('.'))
            {
                bool valid = identifier.Length > 0
                    && identifier.All(static c => IsAsciiLetterOrDigit(c) || c == '-')
                    && !(IsNumeric(identifier) && identifier.Length > 1 && identifier[0] == '0');
                if (!valid)
                {
                    return false;
                }

                prerelease.Add(identifier);
            }
        }

        version = new([.. release], releaseCount, [.. prerelease]);
        return true;
    }

    public int CompareTo(PolicyVersion? other)
    {
        ArgumentNullException.ThrowIfNull(other);

        // Trailing zero components are removed, so comparing the remaining components with missing ones as zero is a plain sequence comparison.
        int common = Math.Min(_release.Length, other._release.Length);
        for (int i = 0; i < common; i++)
        {
            int byLength = _release[i].Length.CompareTo(other._release[i].Length);
            if (byLength != 0)
            {
                return byLength;
            }

            int byDigits = string.CompareOrdinal(_release[i], other._release[i]);
            if (byDigits != 0)
            {
                return byDigits;
            }
        }

        int byCount = _release.Length.CompareTo(other._release.Length);
        if (byCount != 0)
        {
            return byCount;
        }

        return (HasPrerelease, other.HasPrerelease) switch
        {
            (false, false) => 0,
            (false, true) => 1,
            (true, false) => -1,
            (true, true) => ComparePrerelease(_prerelease, other._prerelease),
        };
    }

    /// <summary>Returns whether <paramref name="text"/> is a version as Semantic Versioning 2.0.0 defines it: three release components, no <c>v</c>, no leading zeros.</summary>
    internal static bool IsSemanticVersion(string text)
    {
        string? build = null;
        int plus = text.IndexOf('+');
        if (plus >= 0)
        {
            build = text[(plus + 1)..];
            text = text[..plus];
        }

        string core = text;
        string? prerelease = null;
        int dash = text.IndexOf('-');
        if (dash >= 0)
        {
            core = text[..dash];
            prerelease = text[(dash + 1)..];
        }

        static bool IsIdentifier(string identifier) => identifier.Length > 0 && identifier.All(static c => IsAsciiLetterOrDigit(c) || c == '-');
        static bool HasLeadingZero(string identifier) => identifier.Length > 1 && identifier[0] == '0';

        string[] components = core.Split('.');
        return components.Length == 3
            && components.All(static component => IsNumeric(component) && component.Length > 0 && !HasLeadingZero(component))
            && (prerelease is null || prerelease.Split('.').All(static identifier => IsIdentifier(identifier) && !(IsNumeric(identifier) && HasLeadingZero(identifier))))
            && (build is null || build.Split('.').All(IsIdentifier));
    }

    private static bool IsAsciiDigit(char c) => c is >= '0' and <= '9';

    private static bool IsAsciiLetterOrDigit(char c) => IsAsciiDigit(c) || c is >= 'a' and <= 'z' || c is >= 'A' and <= 'Z';

    private static bool IsNumeric(string identifier) => identifier.All(IsAsciiDigit);

    /// <summary>Compares pre-releases by Semantic Versioning 2.0.0 precedence.</summary>
    private static int ComparePrerelease(string[] a, string[] b)
    {
        int common = Math.Min(a.Length, b.Length);
        for (int i = 0; i < common; i++)
        {
            bool numericA = IsNumeric(a[i]);
            bool numericB = IsNumeric(b[i]);
            int ordering = (numericA, numericB) switch
            {
                (true, true) => a[i].Length != b[i].Length ? a[i].Length.CompareTo(b[i].Length) : string.CompareOrdinal(a[i], b[i]),
                (true, false) => -1,
                (false, true) => 1,
                (false, false) => string.CompareOrdinal(a[i], b[i]),
            };

            if (ordering != 0)
            {
                return ordering;
            }
        }

        return a.Length.CompareTo(b.Length);
    }
}