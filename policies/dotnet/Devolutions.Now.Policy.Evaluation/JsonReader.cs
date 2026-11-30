using System.Text;

namespace Devolutions.Now.Policy.Evaluation;

internal enum JsonKind
{
    Null,
    Boolean,
    Number,
    String,
    Array,
    Object,
}

/// <summary>A member of a JSON object.</summary>
internal readonly record struct JsonMember(string Key, JsonValue Value);

/// <summary>A JSON value.</summary>
internal sealed class JsonValue
{
    private JsonValue(JsonKind kind)
    {
        Kind = kind;
    }

    internal JsonKind Kind { get; }

    /// <summary>Gets the value of a <see cref="JsonKind.Boolean"/>.</summary>
    internal bool Boolean { get; private init; }

    /// <summary>Gets a number as it is spelled in the document, or the decoded text of a string.</summary>
    internal string Text { get; private init; } = string.Empty;

    /// <summary>Gets the elements of an array.</summary>
    internal IReadOnlyList<JsonValue> Elements { get; private init; } = [];

    /// <summary>Gets the members of an object in document order, repeated keys included.</summary>
    internal IReadOnlyList<JsonMember> Members { get; private init; } = [];

    internal static JsonValue Null() => new(JsonKind.Null);

    internal static JsonValue FromBoolean(bool value) => new(JsonKind.Boolean) { Boolean = value };

    internal static JsonValue FromNumber(string spelling) => new(JsonKind.Number) { Text = spelling };

    internal static JsonValue FromString(string text) => new(JsonKind.String) { Text = text };

    internal static JsonValue FromArray(List<JsonValue> elements) => new(JsonKind.Array) { Elements = elements };

    internal static JsonValue FromObject(List<JsonMember> members) => new(JsonKind.Object) { Members = members };
}

/// <summary>A well-formed document.</summary>
/// <param name="Value">The top-level value.</param>
/// <param name="FirstDuplicateKeyPointer">
/// The pointer of the first member, in document order, whose key an earlier member of the same object already has.
/// Later duplicates are not recorded, because each pointer copies its whole path and a document within the size limit can hold enough duplicates under a long key to exhaust memory.
/// </param>
internal sealed record ParsedJson(JsonValue Value, string? FirstDuplicateKeyPointer);

/// <summary>A strict RFC 8259 reader that keeps what the contract needs and general parsers hide (§json).</summary>
/// <remarks>
/// It reports the first key that repeats after unescaping with its pointer, keeps the raw spelling of numbers, rejects unpaired surrogates and limits nesting depth.
/// </remarks>
internal sealed class JsonReader
{
    /// <summary>The deepest nesting of arrays and objects a document may have, counting the top-level object as level 1.</summary>
    internal const int MaxDepth = 64;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly string _text;

    /// <summary>The reference tokens of the value being read.</summary>
    private readonly List<string> _path = [];

    private int _pos;
    private string? _firstDuplicateKeyPointer;

    private JsonReader(string text)
    {
        _text = text;
    }

    /// <summary>Reads <paramref name="bytes"/> as one JSON value, ignoring one leading UTF-8 byte order mark, or returns null when the document is malformed.</summary>
    /// <remarks>
    /// The strict decoder rejects every invalid UTF-8 sequence, overlong forms and encoded surrogates included.
    /// A second byte order mark decodes to U+FEFF, which is not JSON whitespace, so it is malformed outside a string.
    /// </remarks>
    internal static ParsedJson? Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith(Utf8ByteOrderMark))
        {
            bytes = bytes[3..];
        }

        string text;
        try
        {
            text = StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }

        JsonReader reader = new(text);
        try
        {
            reader.SkipWhitespace();
            JsonValue value = reader.ReadValue(1);
            reader.SkipWhitespace();
            if (reader._pos != text.Length)
            {
                return null;
            }

            return new ParsedJson(value, reader._firstDuplicateKeyPointer);
        }
        catch (MalformedJsonException)
        {
            return null;
        }
    }

    /// <summary>Returns the RFC 6901 pointer of the child named <paramref name="token"/> of the value at <paramref name="pointer"/>.</summary>
    internal static string ChildPointer(string pointer, string token)
    {
        StringBuilder child = new(pointer);
        AppendToken(child, token);
        return child.ToString();
    }

    /// <summary>Appends the RFC 6901 reference token for <paramref name="key"/> to <paramref name="pointer"/>.</summary>
    internal static void AppendToken(StringBuilder pointer, string key)
    {
        pointer.Append('/');
        foreach (char c in key)
        {
            switch (c)
            {
                case '~':
                    pointer.Append("~0");
                    break;
                case '/':
                    pointer.Append("~1");
                    break;
                default:
                    pointer.Append(c);
                    break;
            }
        }
    }

    private static ReadOnlySpan<byte> Utf8ByteOrderMark => [0xEF, 0xBB, 0xBF];

    private static bool IsDigit(char c) => c is >= '0' and <= '9';

    private char? Peek() => _pos < _text.Length ? _text[_pos] : null;

    private void SkipWhitespace()
    {
        while (_pos < _text.Length && _text[_pos] is ' ' or '\t' or '\n' or '\r')
        {
            _pos++;
        }
    }

    private void ExpectLiteral(string literal)
    {
        if (string.CompareOrdinal(_text, _pos, literal, 0, literal.Length) != 0)
        {
            throw new MalformedJsonException();
        }

        _pos += literal.Length;
    }

    /// <summary>Reads one value at nesting level <paramref name="depth"/>, where an array or object at that level counts as level <paramref name="depth"/>.</summary>
    private JsonValue ReadValue(int depth)
    {
        switch (Peek() ?? throw new MalformedJsonException())
        {
            case '{':
                return ReadObject(depth);
            case '[':
                return ReadArray(depth);
            case '"':
                return JsonValue.FromString(ReadString());
            case 't':
                ExpectLiteral("true");
                return JsonValue.FromBoolean(true);
            case 'f':
                ExpectLiteral("false");
                return JsonValue.FromBoolean(false);
            case 'n':
                ExpectLiteral("null");
                return JsonValue.Null();
            case '-' or (>= '0' and <= '9'):
                return ReadNumber();
            default:
                throw new MalformedJsonException();
        }
    }

    private JsonValue ReadObject(int depth)
    {
        if (depth > MaxDepth)
        {
            throw new MalformedJsonException();
        }

        _pos++; // {
        List<JsonMember> members = [];
        HashSet<string> keys = new(StringComparer.Ordinal);

        SkipWhitespace();
        if (Peek() == '}')
        {
            _pos++;
            return JsonValue.FromObject(members);
        }

        while (true)
        {
            SkipWhitespace();
            if (Peek() != '"')
            {
                throw new MalformedJsonException();
            }

            string key = ReadString();

            SkipWhitespace();
            if (Peek() != ':')
            {
                throw new MalformedJsonException();
            }

            _pos++;
            SkipWhitespace();

            if (!keys.Add(key) && _firstDuplicateKeyPointer is null)
            {
                StringBuilder pointer = new();
                foreach (string token in _path)
                {
                    AppendToken(pointer, token);
                }

                AppendToken(pointer, key);
                _firstDuplicateKeyPointer = pointer.ToString();
            }

            _path.Add(key);
            JsonValue value = ReadValue(depth + 1);
            _path.RemoveAt(_path.Count - 1);
            members.Add(new JsonMember(key, value));

            SkipWhitespace();
            switch (Peek())
            {
                case ',':
                    _pos++;
                    break;
                case '}':
                    _pos++;
                    return JsonValue.FromObject(members);
                default:
                    throw new MalformedJsonException();
            }
        }
    }

    private JsonValue ReadArray(int depth)
    {
        if (depth > MaxDepth)
        {
            throw new MalformedJsonException();
        }

        _pos++; // [
        List<JsonValue> elements = [];

        SkipWhitespace();
        if (Peek() == ']')
        {
            _pos++;
            return JsonValue.FromArray(elements);
        }

        while (true)
        {
            SkipWhitespace();
            _path.Add(elements.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
            JsonValue value = ReadValue(depth + 1);
            _path.RemoveAt(_path.Count - 1);
            elements.Add(value);

            SkipWhitespace();
            switch (Peek())
            {
                case ',':
                    _pos++;
                    break;
                case ']':
                    _pos++;
                    return JsonValue.FromArray(elements);
                default:
                    throw new MalformedJsonException();
            }
        }
    }

    /// <summary>Reads a number and keeps its spelling.</summary>
    /// <remarks>
    /// INVARIANT: the integer part of a spelling has no leading zero unless it is <c>0</c>.
    /// </remarks>
    private JsonValue ReadNumber()
    {
        int start = _pos;

        if (Peek() == '-')
        {
            _pos++;
        }

        switch (Peek())
        {
            case '0':
                _pos++;
                break;
            case >= '1' and <= '9':
                SkipDigits();
                break;
            default:
                throw new MalformedJsonException();
        }

        if (Peek() == '.')
        {
            _pos++;
            ExpectDigits();
        }

        if (Peek() is 'e' or 'E')
        {
            _pos++;
            if (Peek() is '+' or '-')
            {
                _pos++;
            }

            ExpectDigits();
        }

        return JsonValue.FromNumber(_text[start.._pos]);
    }

    private void SkipDigits()
    {
        while (_pos < _text.Length && IsDigit(_text[_pos]))
        {
            _pos++;
        }
    }

    private void ExpectDigits()
    {
        int start = _pos;
        SkipDigits();
        if (_pos == start)
        {
            throw new MalformedJsonException();
        }
    }

    private string ReadString()
    {
        _pos++; // "
        StringBuilder? decoded = null;

        while (true)
        {
            int runStart = _pos;
            while (_pos < _text.Length && _text[_pos] != '"' && _text[_pos] != '\\' && _text[_pos] >= 0x20)
            {
                _pos++;
            }

            // The text came from valid UTF-8, so a run holds whole surrogate pairs.
            ReadOnlySpan<char> run = _text.AsSpan(runStart, _pos - runStart);

            switch (Peek() ?? throw new MalformedJsonException())
            {
                case '"':
                    _pos++;
                    if (decoded is null)
                    {
                        return run.ToString();
                    }

                    return decoded.Append(run).ToString();
                case '\\':
                    decoded ??= new();
                    decoded.Append(run);
                    _pos++;
                    ReadEscape(decoded);
                    break;
                default:
                    // A control character must be escaped.
                    throw new MalformedJsonException();
            }
        }
    }

    /// <summary>Reads the escape that follows a backslash.</summary>
    private void ReadEscape(StringBuilder decoded)
    {
        char escape = Peek() ?? throw new MalformedJsonException();
        _pos++;
        switch (escape)
        {
            case '"':
                decoded.Append('"');
                break;
            case '\\':
                decoded.Append('\\');
                break;
            case '/':
                decoded.Append('/');
                break;
            case 'b':
                decoded.Append('\b');
                break;
            case 'f':
                decoded.Append('\f');
                break;
            case 'n':
                decoded.Append('\n');
                break;
            case 'r':
                decoded.Append('\r');
                break;
            case 't':
                decoded.Append('\t');
                break;
            case 'u':
                ReadUnicodeEscape(decoded);
                break;
            default:
                throw new MalformedJsonException();
        }
    }

    /// <summary>Reads the code point of a <c>\u</c> escape whose <c>\u</c> was just read, pairing surrogates.</summary>
    private void ReadUnicodeEscape(StringBuilder decoded)
    {
        int first = ReadHex4();
        switch (first)
        {
            case >= 0xD800 and <= 0xDBFF:
                if (string.CompareOrdinal(_text, _pos, "\\u", 0, 2) != 0)
                {
                    throw new MalformedJsonException();
                }

                _pos += 2;
                int second = ReadHex4();
                if (second is < 0xDC00 or > 0xDFFF)
                {
                    throw new MalformedJsonException();
                }

                decoded.Append((char)first).Append((char)second);
                break;
            case >= 0xDC00 and <= 0xDFFF:
                throw new MalformedJsonException();
            default:
                decoded.Append((char)first);
                break;
        }
    }

    private int ReadHex4()
    {
        if (_text.Length - _pos < 4)
        {
            throw new MalformedJsonException();
        }

        int value = 0;
        for (int i = 0; i < 4; i++)
        {
            char c = _text[_pos + i];
            int nibble = c switch
            {
                >= '0' and <= '9' => c - '0',
                >= 'a' and <= 'f' => c - 'a' + 10,
                >= 'A' and <= 'F' => c - 'A' + 10,
                _ => throw new MalformedJsonException(),
            };
            value = (value << 4) | nibble;
        }

        _pos += 4;
        return value;
    }

    private sealed class MalformedJsonException : Exception
    {
    }
}