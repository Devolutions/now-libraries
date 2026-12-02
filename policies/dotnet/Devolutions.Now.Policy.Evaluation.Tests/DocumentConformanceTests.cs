using System.Text;
using System.Text.Json;

using Xunit;
using Xunit.Abstractions;

namespace Devolutions.Now.Policy.Evaluation.Tests;

public sealed class DocumentConformanceTests(ITestOutputHelper output)
{
    internal static readonly SuiteKind Documents = new(
        "documents",
        ["cases"],
        ["document", "text", "base64", "padTo", "expect"],
        RunDocumentCase);

    // oracle: the case files of policies/test-data/policy-conformance/documents, each citing its contract section.
    [Fact]
    public void DocumentCasesPass()
    {
        ConformanceSuite suite = new();
        suite.Run(ConformanceSuite.FindRoot(), Documents);

        output.WriteLine($"{suite.Count} document cases run");

        Assert.True(
            suite.Failures.Count == 0,
            $"{suite.Failures.Count} conformance failures ({suite.Count} cases run):\n- {string.Join("\n- ", suite.Failures)}");
    }

    private static string? RunDocumentCase(JsonElement file, JsonElement testCase)
    {
        string[] inputs = ["document", "text", "base64"];
        string[] present = [.. inputs.Where(key => testCase.TryGetProperty(key, out _))];
        if (present.Length != 1)
        {
            return "needs exactly one of `document`, `text` and `base64`";
        }

        byte[] bytes = present[0] switch
        {
            "document" => ConformanceSuite.Utf8(ConformanceSuite.RawMember(testCase, "document")!),
            "text" => ConformanceSuite.Utf8(ConformanceSuite.StringMember(testCase, "text") ?? ""),
            _ => Convert.FromBase64String(ConformanceSuite.StringMember(testCase, "base64") ?? ""),
        };

        if (testCase.TryGetProperty("padTo", out JsonElement padTo))
        {
            if (!padTo.TryGetInt32(out int length) || length < 0)
            {
                return "`padTo` is not a byte count";
            }

            if (bytes.Length < length)
            {
                int original = bytes.Length;
                Array.Resize(ref bytes, length);
                Array.Fill(bytes, (byte)' ', original, length - original);
            }
        }

        PolicyReadResult result = PolicyReader.Read(bytes);
        List<string> actual = Sorted(result.Errors.Select(Describe));

        if (!testCase.TryGetProperty("expect", out JsonElement expect) || expect.ValueKind != JsonValueKind.Object)
        {
            return "`expect` is missing or is not an object";
        }

        Dictionary<string, JsonElement> members = expect.EnumerateObject().ToDictionary(static p => p.Name, static p => p.Value);

        // A valid document gives a policy and no errors, and an invalid one gives errors and no policy, whatever the expectation.
        if ((result.Policy is null) != (result.Errors.Count > 0))
        {
            return $"the reader gave {(result.Policy is null ? "no policy" : "a policy")} and the errors {Format(actual)}";
        }

        if (members.Count == 1 && members.TryGetValue("valid", out JsonElement valid) && valid.ValueKind == JsonValueKind.True)
        {
            return actual.Count == 0 ? null : $"expected a valid document, got {Format(actual)}";
        }

        if (members.Count == 1 && members.TryGetValue("errors", out JsonElement errors))
        {
            List<string> expected = ParseErrors(errors);
            return actual.SequenceEqual(expected) ? null : $"expected exactly the errors {Format(expected)}, got {Format(actual)}";
        }

        if (members.Count == 1 && members.TryGetValue("someOf", out JsonElement someOf))
        {
            List<string> allowed = ParseErrors(someOf);
            return actual.Count > 0 && actual.All(allowed.Contains)
                ? null
                : $"expected a non-empty subset of {Format(allowed)}, got {Format(actual)}";
        }

        return "`expect` is not one of `valid`, `errors` and `someOf`";
    }

    private static string Describe(ValidationError error) => $"{error.Code} at \"{error.Pointer}\"";

    private static string Format(IEnumerable<string> errors) => "[" + string.Join(", ", errors) + "]";

    // The runner compares errors as sets: a repeated error is the same error, as in the Rust runner.
    private static List<string> Sorted(IEnumerable<string> errors)
    {
        List<string> sorted = [.. errors.Distinct(StringComparer.Ordinal)];
        sorted.Sort(StringComparer.Ordinal);
        return sorted;
    }

    private static List<string> ParseErrors(JsonElement errors)
    {
        if (errors.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("the expected errors are not a list");
        }

        List<string> parsed = [];
        foreach (JsonElement error in errors.EnumerateArray())
        {
            string? code = error.ValueKind == JsonValueKind.Object ? ConformanceSuite.StringMember(error, "code") : null;
            string? pointer = error.ValueKind == JsonValueKind.Object ? ConformanceSuite.StringMember(error, "pointer") : null;
            if (code is null || pointer is null || error.EnumerateObject().Count() != 2 || !ClosedSet.TryParse(code, out ErrorCode _))
            {
                throw new InvalidOperationException($"invalid expected error: {error.GetRawText()}");
            }

            parsed.Add($"{code} at \"{pointer}\"");
        }

        return Sorted(parsed);
    }

    // oracle: policies/test-data/policy-conformance/README.md, "document keeps the case file's own spelling".
    [Fact]
    public void RawTextKeepsTheSpellingOfTheCaseFile()
    {
        const string Source = """{"document": {"a":  [1.0e2, "\ud800",  1e400], "a": 1}}""";

        using JsonDocument file = JsonDocument.Parse(Encoding.UTF8.GetBytes(Source));

        Assert.Equal("""{"a":  [1.0e2, "\ud800",  1e400], "a": 1}""", ConformanceSuite.RawMember(file.RootElement, "document"));
    }
}