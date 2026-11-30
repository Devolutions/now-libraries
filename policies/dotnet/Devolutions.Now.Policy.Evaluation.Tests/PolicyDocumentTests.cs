using System.Text;

using Xunit;

namespace Devolutions.Now.Policy.Evaluation.Tests;

/// <summary>Reading and validating documents, one rule at a time.</summary>
public sealed class PolicyDocumentTests
{
    private const int MaxSize = 4_194_304;

    private const string Metadata = RequestFixtures.Metadata;

    private static string Document(string trustedSources, string rules) =>
        $$"""{"PolicyFormatVersion":"2.0.0","Metadata":{{Metadata}},"TrustedSources":{{trustedSources}},"Rules":{{rules}}}""";

    private static byte[] Padded(string text, int size)
    {
        byte[] bytes = new byte[size];
        Array.Fill(bytes, (byte)' ');
        Encoding.UTF8.GetBytes(text).CopyTo(bytes, 0);
        return bytes;
    }

    private static string[] ErrorsOf(byte[] bytes) =>
        [.. PolicyReader.Read(bytes).Errors.Select(error => $"{error.Code} {error.Pointer}").Order(StringComparer.Ordinal)];

    private static string[] ErrorsOf(string text) => ErrorsOf(Encoding.UTF8.GetBytes(text));

    // oracle: contract CONTRACT.policy.md §document-keys
    [Fact]
    public void MinimalDocumentIsValid() => Assert.Empty(ErrorsOf(Document("[]", "[]")));

    // oracle: contract CONTRACT.policy.md §json
    [Fact]
    public void DocumentAtTheSizeLimitIsValid() => Assert.Empty(ErrorsOf(Padded(Document("[]", "[]"), MaxSize)));

    // oracle: contract CONTRACT.policy.md §errors
    // The document is also malformed, which DocumentTooLarge hides.
    [Fact]
    public void DocumentOverTheSizeLimitReportsOnlyDocumentTooLarge()
    {
        byte[] bytes = [.. Padded(Document("[]", "[]"), MaxSize + 1), (byte)','];

        Assert.Equal(["DocumentTooLarge "], ErrorsOf(bytes));
    }

    // oracle: contract CONTRACT.policy.md §json
    [Fact]
    public void ByteOrderMarkCountsTowardTheSizeLimit()
    {
        byte[] bytes = [0xEF, 0xBB, 0xBF, .. Padded(Document("[]", "[]"), MaxSize - 2)];

        Assert.Equal(["DocumentTooLarge "], ErrorsOf(bytes));
    }

    // oracle: contract CONTRACT.policy.md §json
    [Fact]
    public void OneLeadingByteOrderMarkIsIgnored() =>
        Assert.Empty(ErrorsOf([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(Document("[]", "[]"))]));

    // oracle: contract CONTRACT.policy.md §json
    [Fact]
    public void SecondByteOrderMarkIsMalformed() =>
        Assert.Equal(["MalformedDocument "], ErrorsOf([0xEF, 0xBB, 0xBF, 0xEF, 0xBB, 0xBF, .. "{}"u8]));

    // oracle: contract CONTRACT.policy.md §json
    [Fact]
    public void InvalidUtf8IsMalformed() =>
        Assert.Equal(["MalformedDocument "], ErrorsOf([.. """{"PolicyFormatVersion":"2.0.0"""u8, 0xFF, .. "\"}"u8]));

    // oracle: contract CONTRACT.policy.md §json
    [Theory]
    [InlineData("""{"Rules":[],}""")]
    [InlineData("{/* c */}")]
    [InlineData("{'Rules':[]}")]
    [InlineData("""{"a":01}""")]
    [InlineData("""{"a":1.}""")]
    [InlineData("""{"a":NaN}""")]
    [InlineData("{\"a\":\"\t\"}")]
    [InlineData("""{"a":"\ud800"}""")]
    [InlineData("""{"a":"\udc00x"}""")]
    [InlineData("""{"a":"\udc00\ud800"}""")]
    [InlineData("{} {}")]
    [InlineData("""{"a":"\x"}""")]
    [InlineData("{ }")]
    public void MalformedDocumentsReportOnlyMalformedDocument(string text) =>
        Assert.Equal(["MalformedDocument "], ErrorsOf(text));

    // oracle: contract CONTRACT.policy.md §json
    // The top-level object is level 1, so 63 nested arrays reach level 64.
    [Fact]
    public void NestingOf64LevelsIsWellFormed()
    {
        string text = $$"""{"PolicyFormatVersion":"2.0.0","Metadata":{{Metadata}},"TrustedSources":[],"Rules":[],"Deep":{{new string('[', 63)}}{{new string(']', 63)}}}""";

        Assert.Equal(["UnknownKey /Deep"], ErrorsOf(text));
    }

    // oracle: contract CONTRACT.policy.md §json
    [Fact]
    public void NestingOf65LevelsIsMalformed()
    {
        string text = $$"""{"PolicyFormatVersion":"2.0.0","Metadata":{{Metadata}},"TrustedSources":[],"Rules":[],"Deep":{{new string('[', 64)}}{{new string(']', 64)}}}""";

        Assert.Equal(["MalformedDocument "], ErrorsOf(text));
    }

    // oracle: contract CONTRACT.policy.md §json
    [Fact]
    public void PairedSurrogateEscapeIsWellFormed()
    {
        const string Text = """{"PolicyFormatVersion":"2.0.0","Metadata":{"Id":"test","Publisher":"Contoso","Revision":1,"PublishedAt":"2026-01-01T00:00:00Z","Description":"😀"},"TrustedSources":[],"Rules":[]}""";

        Assert.Empty(ErrorsOf(Text));
    }

    // oracle: spec RFC 8259 §7
    // oracle: contract CONTRACT.policy.md §json
    // The key `k` followed by the escape names the same key as `k` followed by the `\uXXXX` escape of the decoded character.
    [Theory]
    [InlineData("\\\"", '"')]
    [InlineData("\\\\", '\\')]
    [InlineData("\\/", '/')]
    [InlineData("\\b", '\b')]
    [InlineData("\\f", '\f')]
    [InlineData("\\n", '\n')]
    [InlineData("\\r", '\r')]
    [InlineData("\\t", '\t')]
    public void TwoCharacterEscapesDecodeToTheirCharacter(string escape, char decoded)
    {
        string text = $$"""{"k{{escape}}":1,"k\u{{(int)decoded:x4}}":2}""";
        string pointer = "/k" + decoded.ToString().Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);

        Assert.Equal([$"DuplicateKey {pointer}"], ErrorsOf(text));
    }

    // oracle: contract CONTRACT.policy.md §errors
    [Fact]
    public void MalformedDocumentHidesDuplicateKeys() =>
        Assert.Equal(["MalformedDocument "], ErrorsOf("""{"a":1,"a":2,}"""));

    // oracle: contract CONTRACT.policy.md §json
    // Only DuplicateKey errors are reported, even though the format version is missing.
    [Fact]
    public void KeysRepeatedAfterUnescapingAreDuplicates() =>
        Assert.Equal(["DuplicateKey /Rules"], ErrorsOf("""{"Rules":[],"Rules":[]}"""));

    // oracle: contract CONTRACT.policy.md §errors
    // Several duplicates are several defects, so any non-empty subset of their DuplicateKey errors conforms.
    // Reporting only the first keeps the report small whatever the number of duplicates and the length of their pointers.
    [Fact]
    public void SeveralDuplicateKeysReportOnlyTheFirst() =>
        Assert.Equal(
            ["DuplicateKey /Metadata/a"],
            ErrorsOf("""{"Rules":[],"Metadata":{"a":0,"a":1,"b":0,"b":1,"a":2},"Rules":[]}"""));

    // oracle: spec RFC 6901 §3
    // oracle: contract CONTRACT.policy.md §errors
    [Fact]
    public void DuplicateKeyPointerEscapesItsTokens()
    {
        string text = $$"""{"PolicyFormatVersion":"2.0.0","Metadata":{{Metadata}},"TrustedSources":[],"Rules":[{"a/b~":1,"a/b~":2}]}""";

        Assert.Equal(["DuplicateKey /Rules/0/a~1b~0"], ErrorsOf(text));
    }

    // oracle: contract CONTRACT.policy.md §format-version
    [Fact]
    public void MissingFormatVersionIsTheOnlyError() =>
        Assert.Equal(["MissingKey /PolicyFormatVersion"], ErrorsOf("""{"Rules":{}}"""));

    // oracle: contract CONTRACT.policy.md §errors
    [Fact]
    public void UnknownTopLevelKey()
    {
        string text = $$"""{"PolicyFormatVersion":"2.0.0","Metadata":{{Metadata}},"TrustedSources":[],"Rules":[],"rules":[]}""";

        Assert.Equal(["UnknownKey /rules"], ErrorsOf(text));
    }

    // oracle: contract CONTRACT.policy.md §audit-mode
    [Fact]
    public void EnforcementIsOptionalAndAcceptsAuditMode()
    {
        string text = $$"""{"PolicyFormatVersion":"2.0.0","Metadata":{{Metadata}},"Enforcement":{"AuditMode":true},"TrustedSources":[],"Rules":[]}""";

        Assert.Empty(ErrorsOf(text));
    }

    // oracle: contract CONTRACT.policy.md §metadata
    [Fact]
    public void EmptyDescriptionIsValid()
    {
        string metadata = Metadata.Replace("\"Id\":\"test\"", "\"Id\":\"test\",\"Description\":\"\"", StringComparison.Ordinal);
        string text = $$"""{"PolicyFormatVersion":"2.0.0","Metadata":{{metadata}},"TrustedSources":[],"Rules":[]}""";

        Assert.Empty(ErrorsOf(text));
    }

    // oracle: contract CONTRACT.policy.md §rules
    [Fact]
    public void LaterRuleWithAnEqualIdIsADuplicate()
    {
        string text = Document(
            "[]",
            """[{"Id":"a","Decision":"Allow","Select":{}},{"Id":"b","Decision":"Allow","Select":{}},{"Id":"a","Decision":"Deny","Select":{}}]""");

        Assert.Equal(["DuplicateRuleId /Rules/2/Id"], ErrorsOf(text));
    }

    // oracle: contract CONTRACT.policy.md §text-comparison
    [Fact]
    public void RuleIdsDifferingInCaseAreDistinct()
    {
        string text = Document(
            "[]",
            """[{"Id":"a","Decision":"Allow","Select":{}},{"Id":"A","Decision":"Allow","Select":{}}]""");

        Assert.Empty(ErrorsOf(text));
    }

    // oracle: contract CONTRACT.policy.md §version-condition
    [Fact]
    public void VersionConditionInAnExceptEntryNeedsOperations()
    {
        string text = Document(
            "[]",
            """[{"Id":"a","Decision":"Allow","Select":{},"Except":[{"Version":{"Maximum":"1.0"}}]}]""");

        Assert.Equal(["MissingKey /Rules/0/Except/0/Operations"], ErrorsOf(text));
    }

    public static TheoryData<string, string, string[]> UnsupportedFormatVersionIsTheOnlyErrorCases => new()
    {
        { "other version", "{\"PolicyFormatVersion\":\"2.0.1\",\"Rules\":{}}", ["UnsupportedFormatVersion /PolicyFormatVersion"] },
        { "version 1", "{\"PolicyFormatVersion\":\"1.0.0\",\"Rules\":{}}", ["UnsupportedFormatVersion /PolicyFormatVersion"] },
        { "number", "{\"PolicyFormatVersion\":2,\"Rules\":{}}", ["UnsupportedFormatVersion /PolicyFormatVersion"] },
        { "null", "{\"PolicyFormatVersion\":null,\"Rules\":{}}", ["UnsupportedFormatVersion /PolicyFormatVersion"] },
    };

    // oracle: contract CONTRACT.policy.md §format-version
    [Theory]
    [MemberData(nameof(UnsupportedFormatVersionIsTheOnlyErrorCases))]
    public void UnsupportedFormatVersionIsTheOnlyError(string description, string document, string[] expected)
    {
        Assert.NotNull(description);

        Assert.Equal(expected, ErrorsOf(document));
    }

    public static TheoryData<string, string, string[]> MissingTopLevelKeyCases => new()
    {
        { "trusted sources", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"Rules\":[]}", ["MissingKey /TrustedSources"] },
        { "rules", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[]}", ["MissingKey /Rules"] },
    };

    // oracle: contract CONTRACT.policy.md §document-keys
    [Theory]
    [MemberData(nameof(MissingTopLevelKeyCases))]
    public void MissingTopLevelKey(string description, string document, string[] expected)
    {
        Assert.NotNull(description);

        Assert.Equal(expected, ErrorsOf(document));
    }

    public static TheoryData<string, string, string[]> InvalidEnforcementCases => new()
    {
        { "audit mode string", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"Enforcement\":{\"AuditMode\":\"true\"},\"TrustedSources\":[],\"Rules\":[]}", ["WrongType /Enforcement/AuditMode"] },
        { "audit mode null", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"Enforcement\":{\"AuditMode\":null},\"TrustedSources\":[],\"Rules\":[]}", ["WrongType /Enforcement/AuditMode"] },
        { "unknown key", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"Enforcement\":{\"Mode\":true},\"TrustedSources\":[],\"Rules\":[]}", ["UnknownKey /Enforcement/Mode"] },
        { "not an object", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"Enforcement\":[],\"TrustedSources\":[],\"Rules\":[]}", ["WrongType /Enforcement"] },
    };

    // oracle: contract CONTRACT.policy.md §errors
    [Theory]
    [MemberData(nameof(InvalidEnforcementCases))]
    public void InvalidEnforcement(string description, string document, string[] expected)
    {
        Assert.NotNull(description);

        Assert.Equal(expected, ErrorsOf(document));
    }

    public static TheoryData<string, string, string[]> RevisionInRangeIsValidCases => new()
    {
        { "lowest", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", [] },
        { "highest", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":2147483647,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", [] },
    };

    // oracle: contract CONTRACT.policy.md §metadata
    [Theory]
    [MemberData(nameof(RevisionInRangeIsValidCases))]
    public void RevisionInRangeIsValid(string description, string document, string[] expected)
    {
        Assert.NotNull(description);

        Assert.Equal(expected, ErrorsOf(document));
    }

    public static TheoryData<string, string, string[]> RevisionOutOfRangeOrNotAnIntegerIsInvalidCases => new()
    {
        { "zero", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":0,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/Revision"] },
        { "negative", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":-1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/Revision"] },
        { "negative zero", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":-0,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/Revision"] },
        { "above range", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":2147483648,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/Revision"] },
        { "huge", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":123456789012345678901234567890,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/Revision"] },
        { "fraction", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1.0,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/Revision"] },
        { "exponent", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1e0,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/Revision"] },
        { "huge exponent", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1e999999999,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/Revision"] },
    };

    // oracle: contract CONTRACT.policy.md §metadata
    [Theory]
    [MemberData(nameof(RevisionOutOfRangeOrNotAnIntegerIsInvalidCases))]
    public void RevisionOutOfRangeOrNotAnIntegerIsInvalid(string description, string document, string[] expected)
    {
        Assert.NotNull(description);

        Assert.Equal(expected, ErrorsOf(document));
    }

    public static TheoryData<string, string, string[]> InvalidMetadataCases => new()
    {
        { "revision string", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":\"1\",\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["WrongType /Metadata/Revision"] },
        { "empty id", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/Id"] },
        { "empty publisher", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/Publisher"] },
        { "null publisher", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":null,\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["WrongType /Metadata/Publisher"] },
        { "missing id", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["MissingKey /Metadata/Id"] },
        { "missing published at", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1},\"TrustedSources\":[],\"Rules\":[]}", ["MissingKey /Metadata/PublishedAt"] },
        { "published at number", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":0},\"TrustedSources\":[],\"Rules\":[]}", ["WrongType /Metadata/PublishedAt"] },
        { "empty support url", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\",\"SupportUrl\":\"\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/SupportUrl"] },
        { "description number", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\",\"Description\":1},\"TrustedSources\":[],\"Rules\":[]}", ["WrongType /Metadata/Description"] },
        { "invalid valid from", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\",\"ValidFrom\":\"2026-01-01\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/ValidFrom"] },
        { "unknown key", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\",\"Version\":\"1\"},\"TrustedSources\":[],\"Rules\":[]}", ["UnknownKey /Metadata/Version"] },
    };

    // oracle: contract CONTRACT.policy.md §metadata
    [Theory]
    [MemberData(nameof(InvalidMetadataCases))]
    public void InvalidMetadata(string description, string document, string[] expected)
    {
        Assert.NotNull(description);

        Assert.Equal(expected, ErrorsOf(document));
    }

    public static TheoryData<string, string, string[]> ValidTimestampsCases => new()
    {
        { "utc", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-31T23:59:59Z\"},\"TrustedSources\":[],\"Rules\":[]}", [] },
        { "positive offset", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-31T23:59:59+23:59\"},\"TrustedSources\":[],\"Rules\":[]}", [] },
        { "negative offset", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-31T23:59:59-05:00\"},\"TrustedSources\":[],\"Rules\":[]}", [] },
        { "one fraction digit", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-31T23:59:59.5Z\"},\"TrustedSources\":[],\"Rules\":[]}", [] },
        { "nine fraction digits", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-31T23:59:59.123456789Z\"},\"TrustedSources\":[],\"Rules\":[]}", [] },
        { "leap day", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2024-02-29T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", [] },
        { "leap day of 400 year", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2000-02-29T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", [] },
        { "first year", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"0001-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", [] },
        { "last year", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"9999-12-31T23:59:59Z\"},\"TrustedSources\":[],\"Rules\":[]}", [] },
    };

    // oracle: contract CONTRACT.policy.md §timestamps
    [Theory]
    [MemberData(nameof(ValidTimestampsCases))]
    public void ValidTimestamps(string description, string document, string[] expected)
    {
        Assert.NotNull(description);

        Assert.Equal(expected, ErrorsOf(document));
    }

    public static TheoryData<string, string, string[]> InvalidTimestampsCases => new()
    {
        { "lowercase t", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-31t00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/PublishedAt"] },
        { "lowercase z", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-31T00:00:00z\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/PublishedAt"] },
        { "space separator", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-31 00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/PublishedAt"] },
        { "no offset", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-31T00:00:00\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/PublishedAt"] },
        { "hour 24", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-31T24:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/PublishedAt"] },
        { "minute 60", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-31T00:60:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/PublishedAt"] },
        { "leap second", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-12-31T23:59:60Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/PublishedAt"] },
        { "february 29 of common year", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-02-29T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/PublishedAt"] },
        { "february 29 of 1900", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"1900-02-29T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/PublishedAt"] },
        { "april 31", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-04-31T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/PublishedAt"] },
        { "month 13", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-13-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/PublishedAt"] },
        { "day 0", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-00T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/PublishedAt"] },
        { "year 0", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"0000-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/PublishedAt"] },
        { "ten fraction digits", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-31T00:00:00.1234567890Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/PublishedAt"] },
        { "empty fraction", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-31T00:00:00.Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/PublishedAt"] },
        { "offset 24 hours", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-31T00:00:00+24:00\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/PublishedAt"] },
        { "offset 60 minutes", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-31T00:00:00+00:60\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/PublishedAt"] },
        { "offset without colon", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-31T00:00:00+0000\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/PublishedAt"] },
        { "short year", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"226-01-31T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/PublishedAt"] },
        { "date only", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-31\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/PublishedAt"] },
        { "trailing text", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-31T00:00:00Zx\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/PublishedAt"] },
    };

    // oracle: contract CONTRACT.policy.md §timestamps
    [Theory]
    [MemberData(nameof(InvalidTimestampsCases))]
    public void InvalidTimestamps(string description, string document, string[] expected)
    {
        Assert.NotNull(description);

        Assert.Equal(expected, ErrorsOf(document));
    }

    public static TheoryData<string, string, string[]> ValidFromNotLaterThanValidUntilIsValidCases => new()
    {
        { "equal", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"ValidFrom\":\"2026-01-01T00:00:00Z\",\"ValidUntil\":\"2026-01-01T00:00:00Z\",\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", [] },
        { "equal instants with offsets", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"ValidFrom\":\"2026-01-01T02:00:00+02:00\",\"ValidUntil\":\"2026-01-01T00:00:00Z\",\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", [] },
        { "earlier instant despite later clock", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"ValidFrom\":\"2026-01-01T10:00:00+02:00\",\"ValidUntil\":\"2026-01-01T09:00:00Z\",\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", [] },
    };

    // oracle: contract CONTRACT.policy.md §validity-window
    [Theory]
    [MemberData(nameof(ValidFromNotLaterThanValidUntilIsValidCases))]
    public void ValidFromNotLaterThanValidUntilIsValid(string description, string document, string[] expected)
    {
        Assert.NotNull(description);

        Assert.Equal(expected, ErrorsOf(document));
    }

    public static TheoryData<string, string, string[]> ValidFromLaterThanValidUntilIsInvalidAtValidUntilCases => new()
    {
        { "one nanosecond", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"ValidFrom\":\"2026-01-01T00:00:00.000000001Z\",\"ValidUntil\":\"2026-01-01T00:00:00Z\",\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/ValidUntil"] },
        { "later instant despite earlier clock", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"ValidFrom\":\"2026-01-01T09:00:00-02:00\",\"ValidUntil\":\"2026-01-01T10:00:00Z\",\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[]}", ["InvalidValue /Metadata/ValidUntil"] },
    };

    // oracle: contract CONTRACT.policy.md §validity-window
    [Theory]
    [MemberData(nameof(ValidFromLaterThanValidUntilIsInvalidAtValidUntilCases))]
    public void ValidFromLaterThanValidUntilIsInvalidAtValidUntil(string description, string document, string[] expected)
    {
        Assert.NotNull(description);

        Assert.Equal(expected, ErrorsOf(document));
    }

    public static TheoryData<string, string, string[]> ValidSourceSelectorsCases => new()
    {
        { "any source", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[{\"Manager\":\"Winget\",\"AnySource\":true}],\"Rules\":[]}", [] },
        { "named source", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[{\"Manager\":\"Scoop\",\"Source\":\"main\"}],\"Rules\":[]}", [] },
        { "manager without command", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[{\"Manager\":\"Apt\",\"Source\":\"main\"}],\"Rules\":[]}", [] },
    };

    // oracle: contract CONTRACT.policy.md §source-selector
    [Theory]
    [MemberData(nameof(ValidSourceSelectorsCases))]
    public void ValidSourceSelectors(string description, string document, string[] expected)
    {
        Assert.NotNull(description);

        Assert.Equal(expected, ErrorsOf(document));
    }

    public static TheoryData<string, string, string[]> InvalidSourceSelectorsCases => new()
    {
        { "both keys", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[{\"Manager\":\"Winget\",\"Source\":\"winget\",\"AnySource\":true}],\"Rules\":[]}", ["ConflictingKeys /TrustedSources/0/AnySource"] },
        { "neither key", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[{\"Manager\":\"Winget\"}],\"Rules\":[]}", ["MissingKey /TrustedSources/0/Source"] },
        { "any source false", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[{\"Manager\":\"Winget\",\"AnySource\":false}],\"Rules\":[]}", ["InvalidValue /TrustedSources/0/AnySource"] },
        { "empty source", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[{\"Manager\":\"Winget\",\"Source\":\"\"}],\"Rules\":[]}", ["InvalidValue /TrustedSources/0/Source"] },
        { "lowercase manager", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[{\"Manager\":\"winget\",\"AnySource\":true}],\"Rules\":[]}", ["InvalidValue /TrustedSources/0/Manager"] },
        { "unknown manager", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[{\"Manager\":\"Nix\",\"AnySource\":true}],\"Rules\":[]}", ["InvalidValue /TrustedSources/0/Manager"] },
        { "missing manager", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[{\"AnySource\":true}],\"Rules\":[]}", ["MissingKey /TrustedSources/0/Manager"] },
        { "unknown key", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[{\"Manager\":\"Winget\",\"AnySource\":true,\"Mirror\":\"x\"}],\"Rules\":[]}", ["UnknownKey /TrustedSources/0/Mirror"] },
        { "not an object", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[\"Winget\"],\"Rules\":[]}", ["WrongType /TrustedSources/0"] },
    };

    // oracle: contract CONTRACT.policy.md §source-selector
    [Theory]
    [MemberData(nameof(InvalidSourceSelectorsCases))]
    public void InvalidSourceSelectors(string description, string document, string[] expected)
    {
        Assert.NotNull(description);

        Assert.Equal(expected, ErrorsOf(document));
    }

    public static TheoryData<string, string, string[]> ValidRulesCases => new()
    {
        { "single character id", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{}}]}", [] },
        { "id with every allowed character", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"0a.b_c:d-E\",\"Decision\":\"Allow\",\"Select\":{}}]}", [] },
        { "disabled", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Enabled\":false,\"Decision\":\"Deny\",\"Select\":{}}]}", [] },
        { "reason", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Deny\",\"Reason\":\"\",\"Select\":{}}]}", [] },
        { "grants", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{},\"Grants\":{\"Interactive\":{},\"CustomParameters\":{\"Patterns\":[\"/q*\"],\"Except\":[\"/qn\"]}}}]}", [] },
        { "forbids", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Deny\",\"Select\":{},\"Forbids\":{\"CustomInstallLocation\":{\"Patterns\":[\"C:/Windows/*\"]}}}]}", [] },
        { "except", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{},\"Except\":[{\"Packages\":[\"Contoso.*\"]}]}]}", [] },
    };

    // oracle: contract CONTRACT.policy.md §rules
    [Theory]
    [MemberData(nameof(ValidRulesCases))]
    public void ValidRules(string description, string document, string[] expected)
    {
        Assert.NotNull(description);

        Assert.Equal(expected, ErrorsOf(document));
    }

    public static TheoryData<string, string, string[]> InvalidRulesCases => new()
    {
        { "id starting with dot", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\".a\",\"Decision\":\"Allow\",\"Select\":{}}]}", ["InvalidValue /Rules/0/Id"] },
        { "empty id", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"\",\"Decision\":\"Allow\",\"Select\":{}}]}", ["InvalidValue /Rules/0/Id"] },
        { "id with space", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a b\",\"Decision\":\"Allow\",\"Select\":{}}]}", ["InvalidValue /Rules/0/Id"] },
        { "id non ascii", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"\u00E9\",\"Decision\":\"Allow\",\"Select\":{}}]}", ["InvalidValue /Rules/0/Id"] },
        { "id number", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":1,\"Decision\":\"Allow\",\"Select\":{}}]}", ["WrongType /Rules/0/Id"] },
        { "lowercase decision", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"allow\",\"Select\":{}}]}", ["InvalidValue /Rules/0/Decision"] },
        { "missing decision", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Select\":{}}]}", ["MissingKey /Rules/0/Decision"] },
        { "missing select", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\"}]}", ["MissingKey /Rules/0/Select"] },
        { "enabled string", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Enabled\":\"false\",\"Decision\":\"Allow\",\"Select\":{}}]}", ["WrongType /Rules/0/Enabled"] },
        { "grants on deny", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Deny\",\"Select\":{},\"Grants\":{\"Interactive\":{}}}]}", ["ConflictingKeys /Rules/0/Grants"] },
        { "forbids on allow", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{},\"Forbids\":{\"Interactive\":{}}}]}", ["ConflictingKeys /Rules/0/Forbids"] },
        { "empty except entry", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{},\"Except\":[{}]}]}", ["InvalidValue /Rules/0/Except/0"] },
        { "empty except", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{},\"Except\":[]}]}", ["InvalidValue /Rules/0/Except"] },
        { "empty grants", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{},\"Grants\":{}}]}", ["InvalidValue /Rules/0/Grants"] },
        { "unknown opt in", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{},\"Grants\":{\"PreRelease\":{}}}]}", ["UnknownKey /Rules/0/Grants/PreRelease"] },
        { "grant with key", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{},\"Grants\":{\"Interactive\":{\"Patterns\":[\"*\"]}}}]}", ["UnknownKey /Rules/0/Grants/Interactive/Patterns"] },
        { "grant true", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{},\"Grants\":{\"Interactive\":true}}]}", ["WrongType /Rules/0/Grants/Interactive"] },
        { "grant without patterns", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{},\"Grants\":{\"CustomParameters\":{}}}]}", ["MissingKey /Rules/0/Grants/CustomParameters/Patterns"] },
        { "empty patterns", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{},\"Grants\":{\"CustomParameters\":{\"Patterns\":[]}}}]}", ["InvalidValue /Rules/0/Grants/CustomParameters/Patterns"] },
        { "empty pattern", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{},\"Grants\":{\"CustomParameters\":{\"Patterns\":[\"\"]}}}]}", ["InvalidValue /Rules/0/Grants/CustomParameters/Patterns/0"] },
        { "empty grant except", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{},\"Grants\":{\"CustomInstallLocation\":{\"Patterns\":[\"*\"],\"Except\":[]}}}]}", ["InvalidValue /Rules/0/Grants/CustomInstallLocation/Except"] },
        { "grant unknown key", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Deny\",\"Select\":{},\"Forbids\":{\"CustomInstallLocation\":{\"Patterns\":[\"*\"],\"Values\":[]}}}]}", ["UnknownKey /Rules/0/Forbids/CustomInstallLocation/Values"] },
        { "unknown rule key", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{},\"Priority\":1}]}", ["UnknownKey /Rules/0/Priority"] },
        { "not an object", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[[]]}", ["WrongType /Rules/0"] },
    };

    // oracle: contract CONTRACT.policy.md §rules
    [Theory]
    [MemberData(nameof(InvalidRulesCases))]
    public void InvalidRules(string description, string document, string[] expected)
    {
        Assert.NotNull(description);

        Assert.Equal(expected, ErrorsOf(document));
    }

    public static TheoryData<string, string, string[]> ValidSelectionsCases => new()
    {
        { "every condition", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{\"Operations\":[\"Install\",\"Update\"],\"Sources\":[{\"Manager\":\"Winget\",\"Source\":\"winget\"}],\"Packages\":[\"Contoso.*\"],\"Version\":{\"Minimum\":\"1.0\",\"Maximum\":\"v2.0.0-rc.1+build\",\"Prerelease\":\"Exclude\"},\"Scopes\":[\"User\",\"Machine\"],\"Architectures\":[\"X86\",\"X64\",\"Arm64\",\"Neutral\"],\"Elevation\":\"NonElevated\"}}]}", [] },
        { "equal bounds written differently", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{\"Operations\":[\"Install\"],\"Version\":{\"Minimum\":\"1.2\",\"Maximum\":\"1.2.0\"}}}]}", [] },
        { "only prerelease", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{\"Operations\":[\"Update\"],\"Version\":{\"Prerelease\":\"Exclude\"}}}]}", [] },
        { "uninstall without version", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{\"Operations\":[\"Uninstall\"]}}]}", [] },
    };

    // oracle: contract CONTRACT.policy.md §selection
    [Theory]
    [MemberData(nameof(ValidSelectionsCases))]
    public void ValidSelections(string description, string document, string[] expected)
    {
        Assert.NotNull(description);

        Assert.Equal(expected, ErrorsOf(document));
    }

    public static TheoryData<string, string, string[]> InvalidSelectionsCases => new()
    {
        { "empty operations", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{\"Operations\":[]}}]}", ["InvalidValue /Rules/0/Select/Operations"] },
        { "lowercase operation", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{\"Operations\":[\"install\"]}}]}", ["InvalidValue /Rules/0/Select/Operations/0"] },
        { "operations string", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{\"Operations\":\"Install\"}}]}", ["WrongType /Rules/0/Select/Operations"] },
        { "empty sources", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{\"Sources\":[]}}]}", ["InvalidValue /Rules/0/Select/Sources"] },
        { "empty packages", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{\"Packages\":[]}}]}", ["InvalidValue /Rules/0/Select/Packages"] },
        { "empty package pattern", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{\"Packages\":[\"\"]}}]}", ["InvalidValue /Rules/0/Select/Packages/0"] },
        { "unknown scope", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{\"Scopes\":[\"Global\"]}}]}", ["InvalidValue /Rules/0/Select/Scopes/0"] },
        { "lowercase architecture", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{\"Architectures\":[\"x64\"]}}]}", ["InvalidValue /Rules/0/Select/Architectures/0"] },
        { "elevation value", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{\"Elevation\":\"Admin\"}}]}", ["InvalidValue /Rules/0/Select/Elevation"] },
        { "elevation list", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{\"Elevation\":[\"Elevated\"]}}]}", ["WrongType /Rules/0/Select/Elevation"] },
        { "unknown condition", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{\"Manager\":\"Winget\"}}]}", ["UnknownKey /Rules/0/Select/Manager"] },
        { "version without operations", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{\"Version\":{\"Minimum\":\"1.0\"}}}]}", ["MissingKey /Rules/0/Select/Operations"] },
        { "version with uninstall", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{\"Operations\":[\"Install\",\"Uninstall\"],\"Version\":{\"Minimum\":\"1.0\"}}}]}", ["ConflictingKeys /Rules/0/Select/Version"] },
        { "empty version condition", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{\"Operations\":[\"Install\"],\"Version\":{}}}]}", ["InvalidValue /Rules/0/Select/Version"] },
        { "minimum not a version", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{\"Operations\":[\"Install\"],\"Version\":{\"Minimum\":\"latest\"}}}]}", ["InvalidValue /Rules/0/Select/Version/Minimum"] },
        { "maximum with empty prerelease identifier", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{\"Operations\":[\"Install\"],\"Version\":{\"Maximum\":\"1.0.0-a..b\"}}}]}", ["InvalidValue /Rules/0/Select/Version/Maximum"] },
        { "maximum with leading zero prerelease", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{\"Operations\":[\"Install\"],\"Version\":{\"Maximum\":\"1.0.0-01\"}}}]}", ["InvalidValue /Rules/0/Select/Version/Maximum"] },
        { "minimum above maximum", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{\"Operations\":[\"Install\"],\"Version\":{\"Minimum\":\"1.10\",\"Maximum\":\"1.9\"}}}]}", ["InvalidValue /Rules/0/Select/Version/Maximum"] },
        { "release above its prerelease", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{\"Operations\":[\"Install\"],\"Version\":{\"Minimum\":\"1.0.0\",\"Maximum\":\"1.0.0-rc\"}}}]}", ["InvalidValue /Rules/0/Select/Version/Maximum"] },
        { "prerelease include", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{\"Operations\":[\"Install\"],\"Version\":{\"Prerelease\":\"Include\"}}}]}", ["InvalidValue /Rules/0/Select/Version/Prerelease"] },
        { "minimum number", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[],\"Rules\":[{\"Id\":\"a\",\"Decision\":\"Allow\",\"Select\":{\"Operations\":[\"Install\"],\"Version\":{\"Minimum\":1}}}]}", ["WrongType /Rules/0/Select/Version/Minimum"] },
    };

    // oracle: contract CONTRACT.policy.md §selection
    [Theory]
    [MemberData(nameof(InvalidSelectionsCases))]
    public void InvalidSelections(string description, string document, string[] expected)
    {
        Assert.NotNull(description);

        Assert.Equal(expected, ErrorsOf(document));
    }
}