using System.Text;

using Xunit;

namespace Devolutions.Now.Policy.Evaluation.Tests;

/// <summary>Reading and validating documents, one rule at a time.</summary>
public sealed class PolicyDocumentTests
{
    private const int MaxSize = 4_194_304;

    private const string Metadata = RequestFixtures.Metadata;

    private static string Document(string trustedSources, string rules) => Envelope(trustedSources: trustedSources, rules: rules);

    // The helpers below write a version 2.0.0 document from the part a case changes, and the minimal document for the rest.
    private static string Envelope(string metadata = Metadata, string trustedSources = "[]", string rules = "[]", string? enforcement = null)
    {
        string enforcementMember = enforcement is null ? string.Empty : "\"Enforcement\":" + enforcement + ",";

        return $$"""{"PolicyFormatVersion":"2.0.0","Metadata":{{metadata}},{{enforcementMember}}"TrustedSources":{{trustedSources}},"Rules":{{rules}}}""";
    }

    private static string Revised(string revision) =>
        Envelope($$"""{"Id":"test","Publisher":"Contoso","Revision":{{revision}},"PublishedAt":"2026-01-01T00:00:00Z"}""");

    private static string Published(string publishedAt) =>
        Envelope($$"""{"Id":"test","Publisher":"Contoso","Revision":1,"PublishedAt":"{{publishedAt}}"}""");

    private static string Window(string validFrom, string validUntil) =>
        Envelope($$"""{"Id":"test","Publisher":"Contoso","Revision":1,"ValidFrom":"{{validFrom}}","ValidUntil":"{{validUntil}}","PublishedAt":"2026-01-01T00:00:00Z"}""");

    private static string Trusting(string trustedSources) => Envelope(trustedSources: trustedSources);

    private static string Rules(string rules) => Envelope(rules: rules);

    private static string Rule(string rule) => Rules($"[{rule}]");

    private static string Allowing(string key, string value) => Rule($$"""{"Id":"a","Decision":"Allow","Select":{},"{{key}}":{{value}}}""");

    private static string Selecting(string select) => Rule($$"""{"Id":"a","Decision":"Allow","Select":{{select}}}""");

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

    // oracle: contract policies/CONTRACT.policy.md §document-keys
    [Fact]
    public void MinimalDocumentIsValid() => Assert.Empty(ErrorsOf(Document("[]", "[]")));

    // oracle: contract policies/CONTRACT.policy.md §json
    [Fact]
    public void DocumentAtTheSizeLimitIsValid() => Assert.Empty(ErrorsOf(Padded(Document("[]", "[]"), MaxSize)));

    // oracle: contract policies/CONTRACT.policy.md §errors
    // The document is also malformed, which DocumentTooLarge hides.
    [Fact]
    public void DocumentOverTheSizeLimitReportsOnlyDocumentTooLarge()
    {
        byte[] bytes = [.. Padded(Document("[]", "[]"), MaxSize + 1), (byte)','];

        Assert.Equal(["DocumentTooLarge "], ErrorsOf(bytes));
    }

    // oracle: contract policies/CONTRACT.policy.md §json
    [Fact]
    public void ByteOrderMarkCountsTowardTheSizeLimit()
    {
        byte[] bytes = [0xEF, 0xBB, 0xBF, .. Padded(Document("[]", "[]"), MaxSize - 2)];

        Assert.Equal(["DocumentTooLarge "], ErrorsOf(bytes));
    }

    // oracle: contract policies/CONTRACT.policy.md §json
    [Fact]
    public void OneLeadingByteOrderMarkIsIgnored() =>
        Assert.Empty(ErrorsOf([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(Document("[]", "[]"))]));

    // oracle: contract policies/CONTRACT.policy.md §json
    [Fact]
    public void SecondByteOrderMarkIsMalformed() =>
        Assert.Equal(["MalformedDocument "], ErrorsOf([0xEF, 0xBB, 0xBF, 0xEF, 0xBB, 0xBF, .. "{}"u8]));

    // oracle: contract policies/CONTRACT.policy.md §json
    [Fact]
    public void InvalidUtf8IsMalformed() =>
        Assert.Equal(["MalformedDocument "], ErrorsOf([.. """{"PolicyFormatVersion":"2.0.0"""u8, 0xFF, .. "\"}"u8]));

    // oracle: contract policies/CONTRACT.policy.md §json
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
    public void MalformedDocumentsReportOnlyMalformedDocument(string text) =>
        Assert.Equal(["MalformedDocument "], ErrorsOf(text));

    // oracle: contract policies/CONTRACT.policy.md §json
    // The top-level object is level 1, so 63 nested arrays reach level 64.
    [Fact]
    public void NestingOf64LevelsIsWellFormed()
    {
        string text = $$"""{"PolicyFormatVersion":"2.0.0","Metadata":{{Metadata}},"TrustedSources":[],"Rules":[],"Deep":{{new string('[', 63)}}{{new string(']', 63)}}}""";

        Assert.Equal(["UnknownKey /Deep"], ErrorsOf(text));
    }

    // oracle: contract policies/CONTRACT.policy.md §json
    [Fact]
    public void NestingOf65LevelsIsMalformed()
    {
        string text = $$"""{"PolicyFormatVersion":"2.0.0","Metadata":{{Metadata}},"TrustedSources":[],"Rules":[],"Deep":{{new string('[', 64)}}{{new string(']', 64)}}}""";

        Assert.Equal(["MalformedDocument "], ErrorsOf(text));
    }

    // oracle: spec RFC 8259 §7
    // oracle: contract policies/CONTRACT.policy.md §json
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

    /// <summary>A document of the largest size whose <c>Rules</c> is a list of the number <c>1</c>, which is no rule.</summary>
    private static byte[] DocumentOfNumberRules()
    {
        string head = Envelope(rules: "[").TrimEnd(']', '}');
        string tail = "]}";
        int entries = (MaxSize - head.Length - tail.Length) / 2;
        StringBuilder text = new(head, MaxSize);
        for (int i = 0; i < entries; i++)
        {
            text.Append("1,");
        }

        // The last comma is replaced, so the list stays valid JSON.
        text.Length--;
        text.Append(tail);
        return Encoding.UTF8.GetBytes(text.ToString());
    }

    // oracle: contract policies/CONTRACT.policy.md §errors, which permits a non-empty subset of the errors that apply to a document with several defects.
    // oracle: mutant; a reader that keeps one error per invalid entry holds a report as large as the document.
    [Fact]
    public void ReportOfManyInvalidEntriesIsBounded()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(Rules("[" + string.Join(',', Enumerable.Repeat("1", 1000)) + "]"));

        string[] errors = [.. PolicyReader.Read(bytes).Errors.Select(error => $"{error.Code} {error.Pointer}")];

        Assert.Equal(100, errors.Length);
        Assert.All(errors, error => Assert.Matches(@"^WrongType /Rules/\d+$", error));
        Assert.Equal(100, errors.Distinct().Count());
        Assert.Equal("WrongType /Rules/0", errors[0]);
    }

    // oracle: mutant; a reader that builds a pointer for each entry before validating any, or keeps an error for each, allocates hundreds of megabytes for a document of the largest size.
    // The parsed document of two million numbers takes about 280 MB on its own, and the old reader added about 500 MB of pointers and errors to it.
    [Fact]
    public void ReadingTheLargestListOfInvalidEntriesAllocatesLittle()
    {
        byte[] bytes = DocumentOfNumberRules();
        PolicyReader.Read(bytes);

        long before = GC.GetAllocatedBytesForCurrentThread();
        PolicyReadResult result = PolicyReader.Read(bytes);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.False(result.IsValid);
        Assert.True(allocated < 400L * 1024 * 1024, $"allocated {allocated} bytes");
    }

    // oracle: contract policies/CONTRACT.policy.md §errors
    [Fact]
    public void MalformedDocumentHidesDuplicateKeys() =>
        Assert.Equal(["MalformedDocument "], ErrorsOf("""{"a":1,"a":2,}"""));

    // oracle: contract policies/CONTRACT.policy.md §json
    // The second key is spelled with an escape, and only a DuplicateKey error is reported, even though the format version is missing.
    [Fact]
    public void KeysRepeatedAfterUnescapingAreDuplicates() =>
        Assert.Equal(["DuplicateKey /Rules"], ErrorsOf("""{"Rules":[],"R\u0075les":[]}"""));

    // oracle: contract policies/CONTRACT.policy.md §errors
    // Several duplicates are several defects, so any non-empty subset of their DuplicateKey errors conforms.
    // Reporting only the first keeps the report small whatever the number of duplicates and the length of their pointers.
    [Fact]
    public void SeveralDuplicateKeysReportOnlyTheFirst() =>
        Assert.Equal(
            ["DuplicateKey /Metadata/a"],
            ErrorsOf("""{"Rules":[],"Metadata":{"a":0,"a":1,"b":0,"b":1,"a":2},"Rules":[]}"""));

    // oracle: spec RFC 6901 §3
    // oracle: contract policies/CONTRACT.policy.md §errors
    [Fact]
    public void DuplicateKeyPointerEscapesItsTokens()
    {
        string text = $$"""{"PolicyFormatVersion":"2.0.0","Metadata":{{Metadata}},"TrustedSources":[],"Rules":[{"a/b~":1,"a/b~":2}]}""";

        Assert.Equal(["DuplicateKey /Rules/0/a~1b~0"], ErrorsOf(text));
    }

    // oracle: contract policies/CONTRACT.policy.md §format-version
    [Fact]
    public void MissingFormatVersionIsTheOnlyError() =>
        Assert.Equal(["MissingKey /PolicyFormatVersion"], ErrorsOf("""{"Rules":{}}"""));

    // oracle: contract policies/CONTRACT.policy.md §errors
    [Fact]
    public void UnknownTopLevelKey()
    {
        string text = $$"""{"PolicyFormatVersion":"2.0.0","Metadata":{{Metadata}},"TrustedSources":[],"Rules":[],"rules":[]}""";

        Assert.Equal(["UnknownKey /rules"], ErrorsOf(text));
    }

    // oracle: contract policies/CONTRACT.policy.md §audit-mode
    [Fact]
    public void EnforcementIsOptionalAndAcceptsAuditMode()
    {
        string text = $$"""{"PolicyFormatVersion":"2.0.0","Metadata":{{Metadata}},"Enforcement":{"AuditMode":true},"TrustedSources":[],"Rules":[]}""";

        Assert.Empty(ErrorsOf(text));
    }

    // oracle: contract policies/CONTRACT.policy.md §metadata
    [Fact]
    public void EmptyDescriptionIsValid()
    {
        string metadata = Metadata.Replace("\"Id\":\"test\"", "\"Id\":\"test\",\"Description\":\"\"", StringComparison.Ordinal);
        string text = $$"""{"PolicyFormatVersion":"2.0.0","Metadata":{{metadata}},"TrustedSources":[],"Rules":[]}""";

        Assert.Empty(ErrorsOf(text));
    }

    // oracle: contract policies/CONTRACT.policy.md §rules
    [Fact]
    public void LaterRuleWithAnEqualIdIsADuplicate()
    {
        string text = Document(
            "[]",
            """[{"Id":"a","Decision":"Allow","Select":{}},{"Id":"b","Decision":"Allow","Select":{}},{"Id":"a","Decision":"Deny","Select":{}}]""");

        Assert.Equal(["DuplicateRuleId /Rules/2/Id"], ErrorsOf(text));
    }

    // oracle: contract policies/CONTRACT.policy.md §text-comparison
    [Fact]
    public void RuleIdsDifferingInCaseAreDistinct()
    {
        string text = Document(
            "[]",
            """[{"Id":"a","Decision":"Allow","Select":{}},{"Id":"A","Decision":"Allow","Select":{}}]""");

        Assert.Empty(ErrorsOf(text));
    }

    // oracle: contract policies/CONTRACT.policy.md §version-condition
    [Fact]
    public void VersionConditionInAnExceptEntryNeedsOperations()
    {
        string text = Document(
            "[]",
            """[{"Id":"a","Decision":"Allow","Select":{},"Except":[{"Version":{"Maximum":"1.0"}}]}]""");

        Assert.Equal(["MissingKey /Rules/0/Except/0/Operations"], ErrorsOf(text));
    }

    public static TheoryData<string, string> ValidDocumentCases => new()
    {
        // oracle: contract policies/CONTRACT.policy.md §metadata
        { "lowest", Document("[]", "[]") },
        { "highest", Revised("2147483647") },
        // oracle: contract policies/CONTRACT.policy.md §timestamps
        { "utc", Published("2026-01-31T23:59:59Z") },
        { "positive offset", Published("2026-01-31T23:59:59+23:59") },
        { "negative offset", Published("2026-01-31T23:59:59-05:00") },
        { "one fraction digit", Published("2026-01-31T23:59:59.5Z") },
        { "nine fraction digits", Published("2026-01-31T23:59:59.123456789Z") },
        { "leap day", Published("2024-02-29T00:00:00Z") },
        { "leap day of 400 year", Published("2000-02-29T00:00:00Z") },
        { "first year", Published("0001-01-01T00:00:00Z") },
        { "last year", Published("9999-12-31T23:59:59Z") },
        // oracle: contract policies/CONTRACT.policy.md §validity-window
        { "equal", Window("2026-01-01T00:00:00Z", "2026-01-01T00:00:00Z") },
        { "equal instants with offsets", Window("2026-01-01T02:00:00+02:00", "2026-01-01T00:00:00Z") },
        { "earlier instant despite later clock", Window("2026-01-01T10:00:00+02:00", "2026-01-01T09:00:00Z") },
        // oracle: contract policies/CONTRACT.policy.md §source-selector
        { "any source", Trusting("""[{"Manager":"Winget","AnySource":true}]""") },
        { "named source", Trusting("""[{"Manager":"Scoop","Source":"main"}]""") },
        { "manager without command", Trusting("""[{"Manager":"Apt","Source":"main"}]""") },
        // oracle: contract policies/CONTRACT.policy.md §rules
        { "single character id", Selecting("{}") },
        { "id with every allowed character", Rule("""{"Id":"0a.b_c:d-E","Decision":"Allow","Select":{}}""") },
        { "disabled", Rule("""{"Id":"a","Enabled":false,"Decision":"Deny","Select":{}}""") },
        { "reason", Rule("""{"Id":"a","Decision":"Deny","Reason":"","Select":{}}""") },
        { "grants", Allowing("Grants", """{"Interactive":{},"CustomParameters":{"Patterns":["/q*"],"Except":["/qn"]}}""") },
        { "forbids", Rule("""{"Id":"a","Decision":"Deny","Select":{},"Forbids":{"CustomInstallLocation":{"Patterns":["C:/Windows/*"]}}}""") },
        { "except", Allowing("Except", """[{"Packages":["Contoso.*"]}]""") },
        // oracle: contract policies/CONTRACT.policy.md §selection
        { "every condition", Selecting("""{"Operations":["Install","Update"],"Sources":[{"Manager":"Winget","Source":"winget"}],"Packages":["Contoso.*"],"Version":{"Minimum":"1.0","Maximum":"v2.0.0-rc.1+build","Prerelease":"Exclude"},"Scopes":["User","Machine"],"Architectures":["X86","X64","Arm64","Neutral"],"Elevation":"NonElevated"}""") },
        { "equal bounds written differently", Selecting("""{"Operations":["Install"],"Version":{"Minimum":"1.2","Maximum":"1.2.0"}}""") },
        { "only prerelease", Selecting("""{"Operations":["Update"],"Version":{"Prerelease":"Exclude"}}""") },
        { "uninstall without version", Selecting("""{"Operations":["Uninstall"]}""") },
    };

    // oracle: the contract section above each group of cases.
    [Theory]
    [MemberData(nameof(ValidDocumentCases))]
    public void ValidDocuments(string label, string document)
    {
        _ = label;

        Assert.Empty(ErrorsOf(document));
    }

    public static TheoryData<string, string, string[]> InvalidDocumentCases => new()
    {
        // oracle: contract policies/CONTRACT.policy.md §format-version
        { "other version", "{\"PolicyFormatVersion\":\"2.0.1\",\"Rules\":{}}", ["UnsupportedFormatVersion /PolicyFormatVersion"] },
        { "version 1", "{\"PolicyFormatVersion\":\"1.0.0\",\"Rules\":{}}", ["UnsupportedFormatVersion /PolicyFormatVersion"] },
        { "number", "{\"PolicyFormatVersion\":2,\"Rules\":{}}", ["UnsupportedFormatVersion /PolicyFormatVersion"] },
        { "null", "{\"PolicyFormatVersion\":null,\"Rules\":{}}", ["UnsupportedFormatVersion /PolicyFormatVersion"] },
        // oracle: contract policies/CONTRACT.policy.md §document-keys
        { "trusted sources", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"Rules\":[]}", ["MissingKey /TrustedSources"] },
        { "rules", "{\"PolicyFormatVersion\":\"2.0.0\",\"Metadata\":{\"Id\":\"test\",\"Publisher\":\"Contoso\",\"Revision\":1,\"PublishedAt\":\"2026-01-01T00:00:00Z\"},\"TrustedSources\":[]}", ["MissingKey /Rules"] },
        // oracle: contract policies/CONTRACT.policy.md §errors
        { "audit mode string", Envelope(enforcement: """{"AuditMode":"true"}"""), ["WrongType /Enforcement/AuditMode"] },
        { "audit mode null", Envelope(enforcement: """{"AuditMode":null}"""), ["WrongType /Enforcement/AuditMode"] },
        { "unknown enforcement key", Envelope(enforcement: """{"Mode":true}"""), ["UnknownKey /Enforcement/Mode"] },
        { "enforcement not an object", Envelope(enforcement: "[]"), ["WrongType /Enforcement"] },
        // oracle: contract policies/CONTRACT.policy.md §metadata
        { "zero", Revised("0"), ["InvalidValue /Metadata/Revision"] },
        { "negative", Revised("-1"), ["InvalidValue /Metadata/Revision"] },
        { "negative zero", Revised("-0"), ["InvalidValue /Metadata/Revision"] },
        { "above range", Revised("2147483648"), ["InvalidValue /Metadata/Revision"] },
        { "huge", Revised("123456789012345678901234567890"), ["InvalidValue /Metadata/Revision"] },
        { "fraction", Revised("1.0"), ["InvalidValue /Metadata/Revision"] },
        { "exponent", Revised("1e0"), ["InvalidValue /Metadata/Revision"] },
        { "huge exponent", Revised("1e999999999"), ["InvalidValue /Metadata/Revision"] },
        // oracle: contract policies/CONTRACT.policy.md §metadata
        { "revision string", Envelope("""{"Id":"test","Publisher":"Contoso","Revision":"1","PublishedAt":"2026-01-01T00:00:00Z"}"""), ["WrongType /Metadata/Revision"] },
        { "empty metadata id", Envelope("""{"Id":"","Publisher":"Contoso","Revision":1,"PublishedAt":"2026-01-01T00:00:00Z"}"""), ["InvalidValue /Metadata/Id"] },
        { "empty publisher", Envelope("""{"Id":"test","Publisher":"","Revision":1,"PublishedAt":"2026-01-01T00:00:00Z"}"""), ["InvalidValue /Metadata/Publisher"] },
        { "null publisher", Envelope("""{"Id":"test","Publisher":null,"Revision":1,"PublishedAt":"2026-01-01T00:00:00Z"}"""), ["WrongType /Metadata/Publisher"] },
        { "missing id", Envelope("""{"Publisher":"Contoso","Revision":1,"PublishedAt":"2026-01-01T00:00:00Z"}"""), ["MissingKey /Metadata/Id"] },
        { "missing published at", Envelope("""{"Id":"test","Publisher":"Contoso","Revision":1}"""), ["MissingKey /Metadata/PublishedAt"] },
        { "published at number", Envelope("""{"Id":"test","Publisher":"Contoso","Revision":1,"PublishedAt":0}"""), ["WrongType /Metadata/PublishedAt"] },
        { "empty support url", Envelope("""{"Id":"test","Publisher":"Contoso","Revision":1,"PublishedAt":"2026-01-01T00:00:00Z","SupportUrl":""}"""), ["InvalidValue /Metadata/SupportUrl"] },
        { "description number", Envelope("""{"Id":"test","Publisher":"Contoso","Revision":1,"PublishedAt":"2026-01-01T00:00:00Z","Description":1}"""), ["WrongType /Metadata/Description"] },
        { "invalid valid from", Envelope("""{"Id":"test","Publisher":"Contoso","Revision":1,"PublishedAt":"2026-01-01T00:00:00Z","ValidFrom":"2026-01-01"}"""), ["InvalidValue /Metadata/ValidFrom"] },
        { "unknown metadata key", Envelope("""{"Id":"test","Publisher":"Contoso","Revision":1,"PublishedAt":"2026-01-01T00:00:00Z","Version":"1"}"""), ["UnknownKey /Metadata/Version"] },
        // oracle: contract policies/CONTRACT.policy.md §timestamps
        { "lowercase t", Published("2026-01-31t00:00:00Z"), ["InvalidValue /Metadata/PublishedAt"] },
        { "lowercase z", Published("2026-01-31T00:00:00z"), ["InvalidValue /Metadata/PublishedAt"] },
        { "space separator", Published("2026-01-31 00:00:00Z"), ["InvalidValue /Metadata/PublishedAt"] },
        { "no offset", Published("2026-01-31T00:00:00"), ["InvalidValue /Metadata/PublishedAt"] },
        { "hour 24", Published("2026-01-31T24:00:00Z"), ["InvalidValue /Metadata/PublishedAt"] },
        { "minute 60", Published("2026-01-31T00:60:00Z"), ["InvalidValue /Metadata/PublishedAt"] },
        { "leap second", Published("2026-12-31T23:59:60Z"), ["InvalidValue /Metadata/PublishedAt"] },
        { "february 29 of common year", Published("2026-02-29T00:00:00Z"), ["InvalidValue /Metadata/PublishedAt"] },
        { "february 29 of 1900", Published("1900-02-29T00:00:00Z"), ["InvalidValue /Metadata/PublishedAt"] },
        { "april 31", Published("2026-04-31T00:00:00Z"), ["InvalidValue /Metadata/PublishedAt"] },
        { "month 13", Published("2026-13-01T00:00:00Z"), ["InvalidValue /Metadata/PublishedAt"] },
        { "day 0", Published("2026-01-00T00:00:00Z"), ["InvalidValue /Metadata/PublishedAt"] },
        { "year 0", Published("0000-01-01T00:00:00Z"), ["InvalidValue /Metadata/PublishedAt"] },
        { "ten fraction digits", Published("2026-01-31T00:00:00.1234567890Z"), ["InvalidValue /Metadata/PublishedAt"] },
        { "empty fraction", Published("2026-01-31T00:00:00.Z"), ["InvalidValue /Metadata/PublishedAt"] },
        { "offset 24 hours", Published("2026-01-31T00:00:00+24:00"), ["InvalidValue /Metadata/PublishedAt"] },
        { "offset 60 minutes", Published("2026-01-31T00:00:00+00:60"), ["InvalidValue /Metadata/PublishedAt"] },
        { "offset without colon", Published("2026-01-31T00:00:00+0000"), ["InvalidValue /Metadata/PublishedAt"] },
        { "short year", Published("226-01-31T00:00:00Z"), ["InvalidValue /Metadata/PublishedAt"] },
        { "date only", Published("2026-01-31"), ["InvalidValue /Metadata/PublishedAt"] },
        { "trailing text", Published("2026-01-31T00:00:00Zx"), ["InvalidValue /Metadata/PublishedAt"] },
        // oracle: contract policies/CONTRACT.policy.md §validity-window
        { "one nanosecond", Window("2026-01-01T00:00:00.000000001Z", "2026-01-01T00:00:00Z"), ["InvalidValue /Metadata/ValidUntil"] },
        { "later instant despite earlier clock", Window("2026-01-01T09:00:00-02:00", "2026-01-01T10:00:00Z"), ["InvalidValue /Metadata/ValidUntil"] },
        // oracle: contract policies/CONTRACT.policy.md §source-selector
        { "both keys", Trusting("""[{"Manager":"Winget","Source":"winget","AnySource":true}]"""), ["ConflictingKeys /TrustedSources/0/AnySource"] },
        { "neither key", Trusting("""[{"Manager":"Winget"}]"""), ["MissingKey /TrustedSources/0/Source"] },
        { "any source false", Trusting("""[{"Manager":"Winget","AnySource":false}]"""), ["InvalidValue /TrustedSources/0/AnySource"] },
        { "empty source", Trusting("""[{"Manager":"Winget","Source":""}]"""), ["InvalidValue /TrustedSources/0/Source"] },
        { "lowercase manager", Trusting("""[{"Manager":"winget","AnySource":true}]"""), ["InvalidValue /TrustedSources/0/Manager"] },
        { "unknown manager", Trusting("""[{"Manager":"Nix","AnySource":true}]"""), ["InvalidValue /TrustedSources/0/Manager"] },
        { "missing manager", Trusting("""[{"AnySource":true}]"""), ["MissingKey /TrustedSources/0/Manager"] },
        { "unknown trusted source key", Trusting("""[{"Manager":"Winget","AnySource":true,"Mirror":"x"}]"""), ["UnknownKey /TrustedSources/0/Mirror"] },
        { "trusted source not an object", Trusting("""["Winget"]"""), ["WrongType /TrustedSources/0"] },
        // oracle: contract policies/CONTRACT.policy.md §rules
        { "id starting with dot", Rule("""{"Id":".a","Decision":"Allow","Select":{}}"""), ["InvalidValue /Rules/0/Id"] },
        { "empty rule id", Rule("""{"Id":"","Decision":"Allow","Select":{}}"""), ["InvalidValue /Rules/0/Id"] },
        { "id with space", Rule("""{"Id":"a b","Decision":"Allow","Select":{}}"""), ["InvalidValue /Rules/0/Id"] },
        { "id non ascii", Rule("{\"Id\":\"\u00E9\",\"Decision\":\"Allow\",\"Select\":{}}"), ["InvalidValue /Rules/0/Id"] },
        { "id number", Rule("""{"Id":1,"Decision":"Allow","Select":{}}"""), ["WrongType /Rules/0/Id"] },
        { "lowercase decision", Rule("""{"Id":"a","Decision":"allow","Select":{}}"""), ["InvalidValue /Rules/0/Decision"] },
        { "missing decision", Rule("""{"Id":"a","Select":{}}"""), ["MissingKey /Rules/0/Decision"] },
        { "missing select", Rule("""{"Id":"a","Decision":"Allow"}"""), ["MissingKey /Rules/0/Select"] },
        { "enabled string", Rule("""{"Id":"a","Enabled":"false","Decision":"Allow","Select":{}}"""), ["WrongType /Rules/0/Enabled"] },
        { "grants on deny", Rule("""{"Id":"a","Decision":"Deny","Select":{},"Grants":{"Interactive":{}}}"""), ["ConflictingKeys /Rules/0/Grants"] },
        { "forbids on allow", Allowing("Forbids", """{"Interactive":{}}"""), ["ConflictingKeys /Rules/0/Forbids"] },
        { "empty except entry", Allowing("Except", "[{}]"), ["InvalidValue /Rules/0/Except/0"] },
        { "empty except", Allowing("Except", "[]"), ["InvalidValue /Rules/0/Except"] },
        { "empty grants", Allowing("Grants", "{}"), ["InvalidValue /Rules/0/Grants"] },
        { "unknown opt in", Allowing("Grants", """{"PreRelease":{}}"""), ["UnknownKey /Rules/0/Grants/PreRelease"] },
        { "grant with key", Allowing("Grants", """{"Interactive":{"Patterns":["*"]}}"""), ["UnknownKey /Rules/0/Grants/Interactive/Patterns"] },
        { "grant true", Allowing("Grants", """{"Interactive":true}"""), ["WrongType /Rules/0/Grants/Interactive"] },
        { "grant without patterns", Allowing("Grants", """{"CustomParameters":{}}"""), ["MissingKey /Rules/0/Grants/CustomParameters/Patterns"] },
        { "empty patterns", Allowing("Grants", """{"CustomParameters":{"Patterns":[]}}"""), ["InvalidValue /Rules/0/Grants/CustomParameters/Patterns"] },
        { "empty pattern", Allowing("Grants", """{"CustomParameters":{"Patterns":[""]}}"""), ["InvalidValue /Rules/0/Grants/CustomParameters/Patterns/0"] },
        { "empty grant except", Allowing("Grants", """{"CustomInstallLocation":{"Patterns":["*"],"Except":[]}}"""), ["InvalidValue /Rules/0/Grants/CustomInstallLocation/Except"] },
        { "grant unknown key", Rule("""{"Id":"a","Decision":"Deny","Select":{},"Forbids":{"CustomInstallLocation":{"Patterns":["*"],"Values":[]}}}"""), ["UnknownKey /Rules/0/Forbids/CustomInstallLocation/Values"] },
        { "unknown rule key", Allowing("Priority", "1"), ["UnknownKey /Rules/0/Priority"] },
        { "rule not an object", Rules("""[[]]"""), ["WrongType /Rules/0"] },
        // oracle: contract policies/CONTRACT.policy.md §selection
        { "empty operations", Selecting("""{"Operations":[]}"""), ["InvalidValue /Rules/0/Select/Operations"] },
        { "lowercase operation", Selecting("""{"Operations":["install"]}"""), ["InvalidValue /Rules/0/Select/Operations/0"] },
        { "operations string", Selecting("""{"Operations":"Install"}"""), ["WrongType /Rules/0/Select/Operations"] },
        { "empty sources", Selecting("""{"Sources":[]}"""), ["InvalidValue /Rules/0/Select/Sources"] },
        { "empty packages", Selecting("""{"Packages":[]}"""), ["InvalidValue /Rules/0/Select/Packages"] },
        { "empty package pattern", Selecting("""{"Packages":[""]}"""), ["InvalidValue /Rules/0/Select/Packages/0"] },
        { "unknown scope", Selecting("""{"Scopes":["Global"]}"""), ["InvalidValue /Rules/0/Select/Scopes/0"] },
        { "lowercase architecture", Selecting("""{"Architectures":["x64"]}"""), ["InvalidValue /Rules/0/Select/Architectures/0"] },
        { "elevation value", Selecting("""{"Elevation":"Admin"}"""), ["InvalidValue /Rules/0/Select/Elevation"] },
        { "elevation list", Selecting("""{"Elevation":["Elevated"]}"""), ["WrongType /Rules/0/Select/Elevation"] },
        { "unknown condition", Selecting("""{"Manager":"Winget"}"""), ["UnknownKey /Rules/0/Select/Manager"] },
        { "version without operations", Selecting("""{"Version":{"Minimum":"1.0"}}"""), ["MissingKey /Rules/0/Select/Operations"] },
        { "version with uninstall", Selecting("""{"Operations":["Install","Uninstall"],"Version":{"Minimum":"1.0"}}"""), ["ConflictingKeys /Rules/0/Select/Version"] },
        { "empty version condition", Selecting("""{"Operations":["Install"],"Version":{}}"""), ["InvalidValue /Rules/0/Select/Version"] },
        { "minimum not a version", Selecting("""{"Operations":["Install"],"Version":{"Minimum":"latest"}}"""), ["InvalidValue /Rules/0/Select/Version/Minimum"] },
        { "maximum with empty prerelease identifier", Selecting("""{"Operations":["Install"],"Version":{"Maximum":"1.0.0-a..b"}}"""), ["InvalidValue /Rules/0/Select/Version/Maximum"] },
        { "maximum with leading zero prerelease", Selecting("""{"Operations":["Install"],"Version":{"Maximum":"1.0.0-01"}}"""), ["InvalidValue /Rules/0/Select/Version/Maximum"] },
        { "minimum above maximum", Selecting("""{"Operations":["Install"],"Version":{"Minimum":"1.10","Maximum":"1.9"}}"""), ["InvalidValue /Rules/0/Select/Version/Maximum"] },
        { "release above its prerelease", Selecting("""{"Operations":["Install"],"Version":{"Minimum":"1.0.0","Maximum":"1.0.0-rc"}}"""), ["InvalidValue /Rules/0/Select/Version/Maximum"] },
        { "prerelease include", Selecting("""{"Operations":["Install"],"Version":{"Prerelease":"Include"}}"""), ["InvalidValue /Rules/0/Select/Version/Prerelease"] },
        { "minimum number", Selecting("""{"Operations":["Install"],"Version":{"Minimum":1}}"""), ["WrongType /Rules/0/Select/Version/Minimum"] },
    };

    // oracle: the contract section above each group of cases.
    [Theory]
    [MemberData(nameof(InvalidDocumentCases))]
    public void InvalidDocuments(string label, string document, string[] expected)
    {
        _ = label;

        Assert.Equal(expected, ErrorsOf(document));
    }
}