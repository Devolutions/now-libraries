using System.Text;

namespace Devolutions.Now.Policy.Api.V2;

/// <summary>The string domains of the wire contract.</summary>
internal static class WireText
{
    private const string PackageIdPunctuation = "._+@/:[],#$%{}-";

    /// <summary>The number of bytes of the string in UTF-8, which is how the contract counts lengths.</summary>
    public static int Utf8Length(string value) => Encoding.UTF8.GetByteCount(value);

    /// <summary>Whether the string has 1 to <paramref name="max"/> bytes in UTF-8.</summary>
    public static bool HasUtf8Length(string? value, int max) =>
        value is { Length: >= 1 } && Utf8Length(value) <= max;

    /// <summary>1 to 128 ASCII letters, digits, <c>.</c>, <c>_</c>, <c>:</c> and <c>-</c>, starting with a letter or digit.</summary>
    public static bool IsIdentifier(string? value) => IsAlphanumericStart(value, 128, "._:-");

    /// <summary>1 to <paramref name="max"/> ASCII letters, digits, <c>.</c>, <c>_</c>, <c>~</c>, <c>:</c> and <c>-</c>, starting with a letter or digit.</summary>
    public static bool IsToken(string? value, int max) => IsAlphanumericStart(value, max, "._~:-");

    /// <summary>1 to 256 ASCII letters, digits, <c>.</c>, <c>_</c> and <c>-</c>.</summary>
    public static bool IsEventPipeName(string? value) =>
        value is { Length: >= 1 and <= 256 } && value.All(c => IsAsciiAlphanumeric(c) || c is '.' or '_' or '-');

    public static bool IsPackageId(string? value) =>
        value is { Length: >= 1 and <= 256 } && value.All(c => IsAsciiAlphanumeric(c) || PackageIdPunctuation.Contains(c));

    /// <summary>A rule id: an ASCII letter or digit followed by ASCII letters, digits, <c>.</c>, <c>_</c>, <c>:</c> and <c>-</c>.</summary>
    public static bool IsRuleId(string? value) => IsAlphanumericStart(value, int.MaxValue, "._:-");

    /// <summary>RFC 6901: empty, or a sequence of <c>/</c> followed by tokens whose <c>~</c> is followed by 0 or 1.</summary>
    public static bool IsJsonPointer(string value)
    {
        if (value.Length == 0)
        {
            return true;
        }

        if (value[0] != '/')
        {
            return false;
        }

        for (int i = 0; i < value.Length; i++)
        {
            if (value[i] == '~' && (i + 1 == value.Length || value[i + 1] is not ('0' or '1')))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsAlphanumericStart(string? value, int max, string punctuation)
    {
        if (value is null || value.Length < 1 || value.Length > max || !IsAsciiAlphanumeric(value[0]))
        {
            return false;
        }

        foreach (char c in value)
        {
            if (!IsAsciiAlphanumeric(c) && !punctuation.Contains(c))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsAsciiAlphanumeric(char c) => c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9');
}