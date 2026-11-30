using System.Text;

using Xunit;

namespace Devolutions.Now.Policy.Evaluation.Tests;

public sealed class PolicyReaderTests
{
    private const string Minimal = """
        {"PolicyFormatVersion": "2.0.0", "Metadata": {"Id": "p", "Publisher": "x", "Revision": 7, "PublishedAt": "2026-01-01T00:00:00Z"}, "TrustedSources": [], "Rules": []}
        """;

    // oracle: contract policies/CONTRACT.policy.md §metadata and §validity-window; the public properties report what the document says.
    [Fact]
    public void ValidDocumentExposesItsMetadataAndWindow()
    {
        const string Document = """
            {"PolicyFormatVersion": "2.0.0",
             "Metadata": {"Id": "p", "Publisher": "x", "Revision": 2147483647, "PublishedAt": "2026-01-01T00:00:00Z",
                          "ValidFrom": "2026-02-01T00:00:00Z", "ValidUntil": "2026-03-01T00:00:00.5+01:00"},
             "Enforcement": {"AuditMode": true}, "TrustedSources": [], "Rules": []}
            """;

        PolicyReadResult result = PolicyReader.Read(Encoding.UTF8.GetBytes(Document));

        Assert.True(result.IsValid);
        Assert.Empty(result.Errors);
        Assert.Equal("p", result.Policy.Id);
        Assert.Equal("x", result.Policy.Publisher);
        Assert.Equal(int.MaxValue, result.Policy.Revision);
        Assert.True(Timestamp.TryParse("2026-02-01T00:00:00Z", out Timestamp from));
        Assert.True(Timestamp.TryParse("2026-02-28T23:00:00.5Z", out Timestamp until));
        Assert.Equal(from, result.Policy.ValidFrom);
        Assert.Equal(until, result.Policy.ValidUntil);
        Assert.True(result.Policy.AuditMode);
    }

    // oracle: contract policies/CONTRACT.policy.md §document-keys and §audit-mode; an absent window is open and an absent Enforcement means audit mode is off.
    [Fact]
    public void AbsentOptionalKeysLeaveTheWindowOpenAndAuditModeOff()
    {
        PolicyReadResult result = PolicyReader.Read(Encoding.UTF8.GetBytes(Minimal));

        Assert.True(result.IsValid);
        Assert.Equal(7, result.Policy.Revision);
        Assert.Null(result.Policy.ValidFrom);
        Assert.Null(result.Policy.ValidUntil);
        Assert.False(result.Policy.AuditMode);
    }

    // oracle: contract policies/CONTRACT.policy.md §errors, "A document with exactly one defect reports exactly that error", with the pointer of the member.
    [Fact]
    public void InvalidDocumentReportsErrorsAndNoPolicy()
    {
        PolicyReadResult result = PolicyReader.Read("""{"PolicyFormatVersion": "2.0.0", "Metadata": 1, "TrustedSources": [], "Rules": []}"""u8);

        Assert.False(result.IsValid);
        Assert.Null(result.Policy);
        Assert.Equal([new ValidationError(ErrorCode.WrongType, "/Metadata")], result.Errors);
    }

    // oracle: contract policies/CONTRACT.policy.md §metadata; Description and SupportUrl are optional text, reported as written.
    [Fact]
    public void DescriptionAndSupportUrlAreExposedWhenPresent()
    {
        const string Document = """
            {"PolicyFormatVersion": "2.0.0",
             "Metadata": {"Id": "p", "Publisher": "x", "Revision": 1, "PublishedAt": "2026-01-01T00:00:00Z",
                          "Description": "Tools for the team", "SupportUrl": "https://support.example.com/help"},
             "TrustedSources": [], "Rules": []}
            """;

        Policy policy = PolicyReader.Read(Encoding.UTF8.GetBytes(Document)).Policy!;

        Assert.Equal("Tools for the team", policy.Description);
        Assert.Equal("https://support.example.com/help", policy.SupportUrl);
    }

    // oracle: contract policies/CONTRACT.policy.md §metadata; an empty Description is valid and is not the same as an absent one.
    [Fact]
    public void EmptyDescriptionIsKeptAndAbsentOnesAreNull()
    {
        const string Empty = """
            {"PolicyFormatVersion": "2.0.0",
             "Metadata": {"Id": "p", "Publisher": "x", "Revision": 1, "PublishedAt": "2026-01-01T00:00:00Z", "Description": ""},
             "TrustedSources": [], "Rules": []}
            """;

        Assert.Equal(string.Empty, PolicyReader.Read(Encoding.UTF8.GetBytes(Empty)).Policy!.Description);

        Policy absent = PolicyReader.Read(Encoding.UTF8.GetBytes(Minimal)).Policy!;

        Assert.Null(absent.Description);
        Assert.Null(absent.SupportUrl);
    }
}