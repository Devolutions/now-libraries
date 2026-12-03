using System.Text;

using Xunit;

namespace Devolutions.Now.Policy.Evaluation.Tests;

/// <summary>Builds requests, policies and decisions for tests that check one reading or evaluation rule at a time.</summary>
internal static class RequestFixtures
{
    internal const string Metadata = """{"Id":"test","Publisher":"Contoso","Revision":1,"PublishedAt":"2026-01-01T00:00:00Z"}""";

    internal const string EvaluationTime = "2026-06-01T00:00:00Z";

    /// <summary>The labels of cases a test looks up by label, because a row xUnit cannot serialize makes the whole theory one test case.</summary>
    internal static TheoryData<string> Labels<T>(IReadOnlyDictionary<string, T> cases)
    {
        TheoryData<string> labels = [];
        foreach (string label in cases.Keys)
        {
            labels.Add(label);
        }

        return labels;
    }

    /// <summary>Trusts every source of every manager the broker builds commands for.</summary>
    internal const string TrustAll = """
        [
            {"Manager":"Winget","AnySource":true},
            {"Manager":"PowerShell","AnySource":true},
            {"Manager":"PowerShell7","AnySource":true},
            {"Manager":"Bun","AnySource":true},
            {"Manager":"Cargo","AnySource":true},
            {"Manager":"Chocolatey","AnySource":true},
            {"Manager":"Dotnet","AnySource":true},
            {"Manager":"Npm","AnySource":true},
            {"Manager":"Pip","AnySource":true},
            {"Manager":"Scoop","AnySource":true},
            {"Manager":"Vcpkg","AnySource":true}
        ]
        """;

    /// <summary>An Allow rule for every request that grants every opt-in with any value.</summary>
    internal const string GrantAll = """
        [{"Id":"all","Decision":"Allow","Select":{},"Grants":{
            "Interactive":{},"SkipHashCheck":{},"InstallerArguments":{},"PrePostCommands":{},"KillBeforeOperation":{},"UninstallPrevious":{},"NoUpgrade":{},
            "CustomParameters":{"Patterns":["*"]},"CustomInstallLocation":{"Patterns":["*"]}}}]
        """;

    /// <summary>An Allow rule granting any install location and custom parameter.</summary>
    internal const string GrantLocations = """[{"Id":"all","Decision":"Allow","Select":{},"Grants":{"CustomInstallLocation":{"Patterns":["*"]},"CustomParameters":{"Patterns":["*"]}}}]""";

    /// <summary>A catch-all Allow rule with no grants.</summary>
    internal const string AllowAll = """[{"Id":"all","Decision":"Allow","Select":{}}]""";

    /// <summary>Returns a request through <paramref name="manager"/> that is non-elevated unless <paramref name="elevated"/> says otherwise, and has no version, scope, architecture or opt-in unless given.</summary>
    internal static PackageRequest Req(
        string operation,
        string manager,
        string source,
        string id,
        string? version = null,
        string? architecture = null,
        string? scope = null,
        bool elevated = false,
        RequestOptIns? optIns = null)
        => new(
            Enum.Parse<Operation>(operation),
            Enum.Parse<Manager>(manager),
            new RequestSource(source),
            new RequestPackage(id, version, architecture is null ? null : Enum.Parse<Architecture>(architecture)),
            scope is null ? null : Enum.Parse<Scope>(scope),
            elevated ? Elevation.Elevated : Elevation.NonElevated,
            optIns);

    /// <summary>Returns a WinGet install of <c>Contoso.Tool</c> 1.2.3 from <c>winget</c> with the given <paramref name="optIns"/>.</summary>
    internal static PackageRequest WingetInstall(RequestOptIns? optIns = null)
        => Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: optIns);

    internal static string Document(string trustedSources, string rules)
        => $$"""{"PolicyFormatVersion":"2.0.0","Metadata":{{Metadata}},"TrustedSources":{{trustedSources}},"Rules":{{rules}}}""";

    internal static Policy ReadPolicy(string text)
    {
        PolicyReadResult result = PolicyReader.Read(Encoding.UTF8.GetBytes(text));
        Assert.True(result.IsValid, $"test policy is invalid: {string.Join(", ", result.Errors)}\n{text}");
        return result.Policy;
    }

    internal static Timestamp Time(string text)
    {
        Assert.True(Timestamp.TryParse(text, out Timestamp timestamp), text);
        return timestamp;
    }

    /// <summary>Evaluates <paramref name="request"/> under a policy that trusts every source and has the given rules.</summary>
    internal static Decision Evaluate(string rules, PackageRequest request)
        => PolicyEvaluator.Evaluate(ReadPolicy(Document(TrustAll, rules)), request, Time(EvaluationTime));

    /// <summary>Returns the check of the decision for <paramref name="request"/> under a policy that trusts every source and has the given rules.</summary>
    internal static Check CheckOf(string rules, PackageRequest request) => Evaluate(rules, request).Check;

    /// <summary>Returns the check of <paramref name="request"/> under an Allow rule selecting <paramref name="condition"/>, with every opt-in granted.</summary>
    internal static Check CheckSelecting(string condition, PackageRequest request)
        => CheckOf(GrantAll.Replace("\"Select\":{}", $"\"Select\":{{{condition}}}", StringComparison.Ordinal), request);

    /// <summary>Returns the opt-ins the decision names for <paramref name="request"/> under a catch-all Allow rule without grants.</summary>
    internal static OptIn[] OptInsUsedBy(PackageRequest request) => [.. Evaluate(AllowAll, request).OptIns];
}