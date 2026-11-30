namespace Devolutions.Now.Policy.Evaluation;

/// <summary>Character classes and folding of the ASCII range, by explicit code.</summary>
/// <remarks>
/// The contract names ASCII letters and digits and folds only <c>A</c> to <c>Z</c>, whatever the platform does, so nothing here asks the platform.
/// Every comparison against a string literal is ordinal, because the default string search of .NET depends on the current culture.
/// </remarks>
internal static class Ascii
{
    internal static bool IsDigit(char c) => c is >= '0' and <= '9';

    internal static bool IsLetter(char c) => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z';

    internal static bool IsLetterOrDigit(char c) => IsDigit(c) || IsLetter(c);

    /// <summary>Returns whether <paramref name="text"/> is not empty and has only ASCII digits.</summary>
    internal static bool IsDigits(string text) => text.Length > 0 && text.All(IsDigit);

    internal static char ToLower(char c) => c is >= 'A' and <= 'Z' ? (char)(c + ('a' - 'A')) : c;

    internal static char ToUpper(char c) => c is >= 'a' and <= 'z' ? (char)(c - ('a' - 'A')) : c;

    /// <summary>Returns <paramref name="text"/> with <c>A</c> to <c>Z</c> replaced by <c>a</c> to <c>z</c> and every other character unchanged.</summary>
    internal static string ToLower(string text)
    {
        char[] mapped = new char[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            mapped[i] = ToLower(text[i]);
        }

        return new string(mapped);
    }

    /// <summary>Returns whether <paramref name="text"/> starts with <paramref name="prefix"/> when only the ASCII letters fold.</summary>
    internal static bool StartsWithIgnoreCase(string text, string prefix)
        => text.Length >= prefix.Length && Text.EqualsAsciiIgnoreCase(text[..prefix.Length], prefix);

    /// <summary>Returns whether <paramref name="text"/> ends with <paramref name="suffix"/> when only the ASCII letters fold.</summary>
    internal static bool EndsWithIgnoreCase(string text, string suffix)
        => text.Length >= suffix.Length && Text.EqualsAsciiIgnoreCase(text[^suffix.Length..], suffix);
}