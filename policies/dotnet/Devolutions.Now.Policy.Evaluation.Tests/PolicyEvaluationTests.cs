using Xunit;

using static Devolutions.Now.Policy.Evaluation.Tests.RequestFixtures;

namespace Devolutions.Now.Policy.Evaluation.Tests;

/// <summary>Evaluation of requests against policies: validity window, trusted sources, selection, grants, forbids, precedence, audit mode and the rules a decision names.</summary>
/// <remarks>The shared suite checks each rule with one policy; these cases check it with other policies and requests.</remarks>
public sealed class PolicyEvaluationTests
{
    private const string TrustedWinget = """[{"Manager":"Winget","Source":"winget"}]""";

    private static readonly DecisionRule[] NoRules = [];

    private static readonly OptIn[] NoOptIns = [];

    public static TheoryData<string, string, Outcome, Check> ValidityWindowCases => new()
    {
        { "before ValidFrom", "2026-01-31T23:59:59.999999999Z", Outcome.Deny, Check.ValidityWindow },
        { "at ValidFrom", "2026-02-01T00:00:00Z", Outcome.Allow, Check.AllowRules },
        { "at ValidUntil in another offset", "2026-02-28T13:00:00+01:00", Outcome.Allow, Check.AllowRules },
        { "after ValidUntil", "2026-02-28T12:00:00.000000001Z", Outcome.Deny, Check.ValidityWindow },
    };

    // oracle: contract CONTRACT.policy.md §validity-window
    [Theory]
    [MemberData(nameof(ValidityWindowCases))]
    public void ValidityWindowBoundsAreInclusiveAtNanosecondPrecision(string description, string at, Outcome outcome, Check check)
    {
        Assert.NotNull(description);
        Policy policy = ReadPolicy(DocumentWith(""","ValidFrom":"2026-02-01T00:00:00Z","ValidUntil":"2026-02-28T12:00:00Z" """, null, TrustAll, AllowAll));

        Decision decision = PolicyEvaluator.Evaluate(policy, WingetInstall(), Time(at));

        Assert.Equal((outcome, check), (decision.Outcome, decision.Check));
    }

    // oracle: contract CONTRACT.policy.md §validity-window
    [Theory]
    [InlineData("0001-01-01T00:00:00Z")]
    [InlineData("9999-12-31T23:59:59Z")]
    public void OpenValidityWindowIsAlwaysInForce(string at)
    {
        Policy policy = ReadPolicy(Document(TrustAll, AllowAll));

        Assert.Equal(Check.AllowRules, PolicyEvaluator.Evaluate(policy, WingetInstall(), Time(at)).Check);
    }

    public static TheoryData<string, string, Check> TrustedSourceCases => new()
    {
        { "named source", """[{"Manager":"Winget","Source":"winget"}]""", Check.AllowRules },
        { "named source in another ASCII case", """[{"Manager":"Winget","Source":"WinGet"}]""", Check.AllowRules },
        { "any source", """[{"Manager":"Winget","AnySource":true}]""", Check.AllowRules },
        { "other source", """[{"Manager":"Winget","Source":"msstore"}]""", Check.UntrustedSource },
        { "other manager", """[{"Manager":"Chocolatey","AnySource":true}]""", Check.UntrustedSource },
        { "empty list", "[]", Check.UntrustedSource },
    };

    // oracle: contract CONTRACT.policy.md §trusted-sources
    [Theory]
    [MemberData(nameof(TrustedSourceCases))]
    public void TrustedSourcesGovernInstalls(string description, string trustedSources, Check expected)
    {
        Assert.NotNull(description);

        Assert.Equal(expected, EvaluateIn(Document(trustedSources, AllowAll), WingetInstall()).Check);
    }

    // oracle: contract CONTRACT.policy.md §trusted-sources
    [Fact]
    public void UntrustedSourceIsDeniedWhateverTheRulesSay()
    {
        const string Rules = """[{"Id":"winget","Decision":"Allow","Select":{"Operations":["Install","Update"],"Sources":[{"Manager":"Winget","Source":"winget"}]}}]""";

        Decision decision = EvaluateIn(Document("[]", Rules), WingetInstall() with { Operation = Operation.Update });

        Assert.Equal(new Decision(Outcome.Deny, Check.UntrustedSource, NoRules, NoOptIns, false), decision);
    }

    public static TheoryData<string, string, string, string, string, string?, Check> TrustedSourceUpdateCases => new()
    {
        { "PowerShell trusted", """[{"Manager":"PowerShell","Source":"PSGallery"}]""", "PowerShell", "PSGallery", "Pester", "5.0.0", Check.AllowRules },
        { "PowerShell other source", """[{"Manager":"PowerShell","Source":"Other"}]""", "PowerShell", "PSGallery", "Pester", "5.0.0", Check.UntrustedSource },
        { "PowerShell7 trusted", """[{"Manager":"PowerShell7","Source":"PSGallery"}]""", "PowerShell7", "PSGallery", "Pester", "5.0.0", Check.AllowRules },
        { "PowerShell7 other source", """[{"Manager":"PowerShell7","Source":"Other"}]""", "PowerShell7", "PSGallery", "Pester", "5.0.0", Check.UntrustedSource },
        { "Scoop trusted", """[{"Manager":"Scoop","Source":"main"}]""", "Scoop", "main", "git", null, Check.AllowRules },
        { "Scoop other bucket", """[{"Manager":"Scoop","Source":"extras"}]""", "Scoop", "main", "git", null, Check.UntrustedSource },
        { "Vcpkg trusted", """[{"Manager":"Vcpkg","Source":"x64-windows"}]""", "Vcpkg", "x64-windows", "zlib", null, Check.AllowRules },
        { "Vcpkg other triplet", """[{"Manager":"Vcpkg","Source":"x86-windows"}]""", "Vcpkg", "x64-windows", "zlib", null, Check.UntrustedSource },
    };

    // oracle: contract CONTRACT.policy.md §trusted-sources
    // oracle: contract CONTRACT.policy.md §managers
    [Theory]
    [MemberData(nameof(TrustedSourceUpdateCases))]
    public void TrustedSourcesGovernUpdatesByTheNamedSource(string description, string trustedSources, string manager, string source, string id, string? version, Check expected)
    {
        Assert.NotNull(description);
        PackageRequest request = Req("Update", manager, source, id, version);

        Assert.Equal(expected, EvaluateIn(Document(trustedSources, AllowAll), request).Check);
    }

    // oracle: contract CONTRACT.policy.md §trusted-sources
    [Fact]
    public void TrustedSourcesDoNotGovernUninstalls()
    {
        const string Rules = """[{"Id":"msstore","Decision":"Allow","Select":{"Operations":["Uninstall"],"Sources":[{"Manager":"Winget","AnySource":true}]}}]""";

        Decision decision = EvaluateIn(Document("[]", Rules), Req("Uninstall", "Winget", "msstore", "9NBLGGH4NNS1"));

        Assert.Equal(new Decision(Outcome.Allow, Check.AllowRules, [new DecisionRule("msstore")], NoOptIns, false), decision);
    }

    // oracle: contract CONTRACT.policy.md §text-comparison
    // oracle: spec Unicode 16.0.0 UnicodeData.txt
    // U+017F maps to U+0053 in the simple uppercase mapping, so the selector equals `msstore` ignoring case.
    [Fact]
    public void SourceComparesIgnoringCaseWithUnicodeSimpleUppercase()
    {
        PackageRequest request = Req("Install", "Winget", "msstore", "Contoso.Tool", "1.2.3");

        Assert.Equal(Check.AllowRules, EvaluateIn(Document("""[{"Manager":"Winget","Source":"m\u017Fstore"}]""", AllowAll), request).Check);
    }

    // oracle: contract CONTRACT.policy.md §rules
    [Fact]
    public void DisabledRuleIsNeverApplicable()
    {
        const string Rules = """
            [
                {"Id":"allow","Decision":"Allow","Select":{}},
                {"Id":"deny","Enabled":false,"Decision":"Deny","Select":{}}
            ]
            """;

        Assert.Equal(Check.AllowRules, CheckOf(Rules, WingetInstall()));
    }

    // oracle: contract CONTRACT.policy.md §precedence
    [Fact]
    public void NoRulesDenyByDefault()
    {
        Decision decision = Evaluate("[]", WingetInstall(new RequestOptIns { Interactive = true }));

        Assert.Equal(new Decision(Outcome.Deny, Check.DefaultDeny, NoRules, [OptIn.Interactive], false), decision);
    }

    // oracle: contract CONTRACT.policy.md §rules
    [Fact]
    public void AllowRuleWithoutGrantsPermitsOnlyPlainRequests()
    {
        Decision decision = Evaluate(AllowAll, WingetInstall(new RequestOptIns { NoUpgrade = true }));

        Assert.Equal(new Decision(Outcome.Deny, Check.UngrantedOptIn, [new DecisionRule("all")], [OptIn.NoUpgrade], false), decision);
    }

    // oracle: contract CONTRACT.policy.md §rules
    [Fact]
    public void DenyRuleWithoutForbidsDeniesEveryRequestItAppliesTo()
    {
        const string Rules = """
            [
                {"Id":"all","Decision":"Allow","Select":{}},
                {"Id":"ban","Decision":"Deny","Reason":"Banned","Select":{"Packages":["Contoso.*"]}}
            ]
            """;

        Decision decision = Evaluate(Rules, WingetInstall());

        Assert.Equal(new Decision(Outcome.Deny, Check.DenyRule, [new DecisionRule("ban", "Banned")], NoOptIns, false), decision);
    }

    // oracle: contract CONTRACT.policy.md §opt-in-evaluation
    [Theory]
    [InlineData(false, Outcome.Allow, Check.AllowRules, "all", false)]
    [InlineData(true, Outcome.Deny, Check.DenyRule, "no-interactive", true)]
    public void DenyRuleWithForbidsDeniesOnlyRequestsUsingThem(bool interactive, Outcome outcome, Check check, string rule, bool namesInteractive)
    {
        const string Rules = """
            [
                {"Id":"all","Decision":"Allow","Select":{},"Grants":{"Interactive":{}}},
                {"Id":"no-interactive","Decision":"Deny","Select":{},"Forbids":{"Interactive":{}}}
            ]
            """;

        Decision decision = Evaluate(Rules, WingetInstall(new RequestOptIns { Interactive = interactive }));

        Assert.Equal(new Decision(outcome, check, [new DecisionRule(rule)], namesInteractive ? [OptIn.Interactive] : NoOptIns, false), decision);
    }

    public static TheoryData<string, string, Check> SelectionCases => new()
    {
        { "operation in list", """{"Operations":["Update","Install"]}""", Check.AllowRules },
        { "operation not in list", """{"Operations":["Uninstall"]}""", Check.DefaultDeny },
        { "source in list", """{"Operations":["Install"],"Sources":[{"Manager":"Chocolatey","AnySource":true},{"Manager":"Winget","Source":"winget"}]}""", Check.AllowRules },
        { "source of another manager", """{"Operations":["Install"],"Sources":[{"Manager":"Chocolatey","Source":"winget"}]}""", Check.DefaultDeny },
        { "package pattern", """{"Packages":["Other","Contoso.*"]}""", Check.AllowRules },
        { "package pattern not matching", """{"Packages":["Contoso"]}""", Check.DefaultDeny },
        { "package pattern with inner star", """{"Packages":["C*o*.T*l"]}""", Check.AllowRules },
        { "elevation matching", """{"Elevation":"NonElevated"}""", Check.AllowRules },
        { "elevation not matching", """{"Elevation":"Elevated"}""", Check.DefaultDeny },
        { "every condition must hold", """{"Operations":["Install"],"Elevation":"Elevated"}""", Check.DefaultDeny },
    };

    // oracle: contract CONTRACT.policy.md §selection
    [Theory]
    [MemberData(nameof(SelectionCases))]
    public void SelectionConditions(string description, string selection, Check expected)
    {
        Assert.NotNull(description);

        Assert.Equal(expected, CheckOf("""[{"Id":"a","Decision":"Allow","Select":SELECTION}]""".Replace("SELECTION", selection, StringComparison.Ordinal), WingetInstall()));
    }

    public static TheoryData<string, string, string, Check> VersionConditionCases => new()
    {
        { "within bounds", """{"Minimum":"1.0","Maximum":"2.0"}""", "1.2.3", Check.AllowRules },
        { "missing components count as zero", """{"Minimum":"1.2.3.0","Maximum":"1.2.3"}""", "1.2.3", Check.AllowRules },
        { "components compare numerically", """{"Minimum":"1.9"}""", "1.10.0", Check.AllowRules },
        { "leading zeros ignored", """{"Maximum":"1.2"}""", "01.002", Check.AllowRules },
        { "long components", """{"Minimum":"1.99999999999999999999"}""", "1.100000000000000000000", Check.AllowRules },
        { "v prefix", """{"Minimum":"V1.2.3","Maximum":"v1.2.3"}""", "1.2.3", Check.AllowRules },
        { "below minimum", """{"Minimum":"1.2.4"}""", "1.2.3", Check.DefaultDeny },
        { "above maximum", """{"Maximum":"1.2.2"}""", "1.2.3", Check.DefaultDeny },
        { "pre-release below its release", """{"Minimum":"1.2.3"}""", "1.2.3-rc.1", Check.DefaultDeny },
        { "pre-release within bounds", """{"Maximum":"1.2.3"}""", "1.2.3-rc.1", Check.AllowRules },
        { "numeric pre-release identifiers compare numerically", """{"Minimum":"1.0.0-rc.9"}""", "1.0.0-rc.10", Check.AllowRules },
        { "numeric identifier below alphanumeric", """{"Minimum":"1.0.0-alpha"}""", "1.0.0-1", Check.DefaultDeny },
        { "shorter pre-release is lower", """{"Minimum":"1.0.0-alpha.1"}""", "1.0.0-alpha", Check.DefaultDeny },
        { "pre-release identifiers compare in ASCII order", """{"Minimum":"1.0.0-beta"}""", "1.0.0-Beta", Check.DefaultDeny },
        { "build metadata ignored", """{"Minimum":"1.2.3+zzz","Maximum":"1.2.3+aaa"}""", "1.2.3+mmm", Check.AllowRules },
        { "not a version is unknown", """{"Minimum":"0.0.1"}""", "1.2.3.beta", Check.DefaultDeny },
    };

    // oracle: contract CONTRACT.policy.md §version-condition
    // oracle: contract CONTRACT.policy.md §version-scheme
    [Theory]
    [MemberData(nameof(VersionConditionCases))]
    public void VersionConditions(string description, string condition, string version, Check expected)
    {
        Assert.NotNull(description);
        string rules = """[{"Id":"a","Decision":"Allow","Select":{"Operations":["Install"],"Version":CONDITION}}]""".Replace("CONDITION", condition, StringComparison.Ordinal);

        Assert.Equal(expected, CheckOf(rules, Req("Install", "Chocolatey", "chocolatey", "git", version, elevated: true)));
    }

    // oracle: contract CONTRACT.policy.md §version-scheme
    [Theory]
    [InlineData("Chocolatey", "chocolatey", "2.0.0-beta", Check.DefaultDeny)]
    [InlineData("Chocolatey", "chocolatey", "2.0.0+beta", Check.AllowRules)]
    [InlineData("Winget", "winget", "2.0.0-beta", Check.AllowRules)]
    public void PrereleaseExclude(string manager, string source, string version, Check expected)
    {
        const string Rules = """[{"Id":"a","Decision":"Allow","Select":{"Operations":["Install"],"Version":{"Prerelease":"Exclude"}}}]""";

        Assert.Equal(expected, CheckOf(Rules, Req("Install", manager, source, "git", version, elevated: manager == "Chocolatey")));
    }

    public static TheoryData<string, string, Check, string[]> UnknownPropertyCases => new()
    {
        { "Allow rule does not apply", """[{"Id":"a","Decision":"Allow","Select":{"Architectures":["X64"]}}]""", Check.DefaultDeny, [] },
        { "Deny rule applies", """[{"Id":"all","Decision":"Allow","Select":{}},{"Id":"d","Decision":"Deny","Select":{"Architectures":["Arm64"]}}]""", Check.DenyRule, ["d"] },
        { "Allow rule counts as excepted", """[{"Id":"a","Decision":"Allow","Select":{},"Except":[{"Architectures":["Arm64"]}]}]""", Check.DefaultDeny, [] },
        { "Deny rule counts as not excepted", """[{"Id":"all","Decision":"Allow","Select":{}},{"Id":"d","Decision":"Deny","Select":{},"Except":[{"Architectures":["X64"]}]}]""", Check.DenyRule, ["d"] },
        { "known condition decides selection", """[{"Id":"a","Decision":"Allow","Select":{}},{"Id":"d","Decision":"Deny","Select":{"Architectures":["Arm64"],"Operations":["Uninstall"]}}]""", Check.AllowRules, ["a"] },
        { "known Except entry decides list", """[{"Id":"all","Decision":"Allow","Select":{}},{"Id":"d","Decision":"Deny","Select":{},"Except":[{"Architectures":["X64"]},{"Packages":["Contoso.*"]}]}]""", Check.AllowRules, ["all"] },
    };

    // oracle: contract CONTRACT.policy.md §applicability
    // A WinGet request without an architecture has an unknown architecture.
    [Theory]
    [MemberData(nameof(UnknownPropertyCases))]
    public void UnknownPropertiesResolveTowardDenial(string description, string rules, Check expected, string[] ruleIds)
    {
        Assert.NotNull(description);

        Decision decision = Evaluate(rules, WingetInstall());

        Assert.Equal(expected, decision.Check);
        Assert.Equal(ruleIds, decision.Rules.Select(static rule => rule.Id));
    }

    public static TheoryData<string, PackageRequest, string, Check, Check> PackagePatternCases => new()
    {
        // oracle: contract CONTRACT.policy.md §manager-winget
        { "Winget keeps case so a case difference is unknown", Req("Install", "Winget", "winget", "Contoso.Tool", "1.0"), "CONTOSO.*", Check.DefaultDeny, Check.DenyRule },
        { "Winget keeps case", Req("Install", "Winget", "winget", "Contoso.Tool", "1.0"), "Contoso.*", Check.AllowRules, Check.DenyRule },

        // oracle: contract CONTRACT.policy.md §package-identity
        { "Npm keeps case", Req("Install", "Npm", "npm", "React", "18.2.0"), "React", Check.AllowRules, Check.DenyRule },
        { "Npm case difference is unknown", Req("Install", "Npm", "npm", "react", "18.2.0"), "React", Check.DefaultDeny, Check.DenyRule },

        // oracle: contract CONTRACT.policy.md §manager-bun
        { "Bun keeps case", Req("Install", "Bun", "Bun", "React", "18.2.0"), "React", Check.AllowRules, Check.DenyRule },
        { "Bun case difference is unknown", Req("Install", "Bun", "Bun", "react", "18.2.0"), "React", Check.DefaultDeny, Check.DenyRule },
        { "Bun scoped name keeps case", Req("Install", "Bun", "Bun", "@Contoso/Ui", "1.0.0"), "@Contoso/Ui", Check.AllowRules, Check.DenyRule },

        // oracle: contract CONTRACT.policy.md §package-identity
        { "Npm alias with a name matched only ignoring case", Req("Install", "Npm", "npm", "my-react:React", "18.2.0"), "react", Check.DefaultDeny, Check.DenyRule },
        { "Npm alias with no name matched", Req("Install", "Npm", "npm", "my-react:React", "18.2.0"), "vue", Check.DefaultDeny, Check.AllowRules },
        { "Npm alias partly covered", Req("Install", "Npm", "npm", "my-react:react", "18.2.0"), "react", Check.DefaultDeny, Check.DenyRule },
        { "Npm alias not covered", Req("Install", "Npm", "npm", "my-react:react", "18.2.0"), "vue", Check.DefaultDeny, Check.AllowRules },
        { "Npm scoped alias target", Req("Install", "Npm", "npm", "ui:@contoso/ui", "1.0.0"), "*ui", Check.AllowRules, Check.DenyRule },
        { "Pip runs of separators", Req("Install", "Pip", "pip", "Foo__Bar.baz", "1.0"), "foo-bar_BAZ", Check.AllowRules, Check.DenyRule },
        { "Pip pattern segments are canonical", Req("Install", "Pip", "pip", "zope.interface", "1.0"), "Zope_*", Check.AllowRules, Check.DenyRule },
        { "Cargo underscore is dash", Req("Install", "Cargo", "crates.io", "Serde_JSON", "1.0.0"), "serde-json", Check.AllowRules, Check.DenyRule },
        { "Vcpkg port", Req("Install", "Vcpkg", "x64-windows", "zlib[core,bzip2]:x64-windows"), "zlib", Check.AllowRules, Check.DenyRule },
        { "Vcpkg update names its port", Req("Update", "Vcpkg", "x64-windows", "zlib[core]:x64-windows"), "zlib", Check.AllowRules, Check.DenyRule },
        { "Vcpkg uninstall names its port", Req("Uninstall", "Vcpkg", "x64-windows", "zlib"), "zlib", Check.AllowRules, Check.DenyRule },
        { "Vcpkg update of another port", Req("Update", "Vcpkg", "x64-windows", "zlib"), "openssl", Check.DefaultDeny, Check.AllowRules },
        { "non-ASCII case difference is unknown", Req("Install", "Winget", "winget", "Contoso.Tool", "1.0"), "contoſo.*", Check.DefaultDeny, Check.DenyRule },
    };

    [Theory]
    [MemberData(nameof(PackagePatternCases))]
    public void PackagePatterns(string description, PackageRequest request, string pattern, Check allowCheck, Check denyCheck)
    {
        Assert.NotNull(description);
        string allow = """[{"Id":"a","Decision":"Allow","Select":{"Packages":["PATTERN"]}}]""".Replace("PATTERN", pattern, StringComparison.Ordinal);
        string deny = """[{"Id":"all","Decision":"Allow","Select":{}},{"Id":"d","Decision":"Deny","Select":{"Packages":["PATTERN"]}}]""".Replace("PATTERN", pattern, StringComparison.Ordinal);

        Assert.Equal((allowCheck, denyCheck), (CheckOf(allow, request), CheckOf(deny, request)));
    }

    // oracle: contract CONTRACT.policy.md §package-identity
    [Fact]
    public void NpmAliasCoveredByTwoPatternsIsAllowed()
    {
        const string Rules = """[{"Id":"a","Decision":"Allow","Select":{"Packages":["my-react","react"]}}]""";

        Assert.Equal(Check.AllowRules, CheckOf(Rules, Req("Install", "Npm", "npm", "my-react:react", "18.2.0")));
    }

    public static TheoryData<string, string[], string, Check> CustomParameterGrantCases => new()
    {
        { "exact", ["/quiet"], """{"Patterns":["/quiet"]}""", Check.AllowRules },
        { "ignoring case", ["/QUIET"], """{"Patterns":["/quiet"]}""", Check.AllowRules },
        { "ignoring case with simple uppercase", ["/ſ"], """{"Patterns":["/s"]}""", Check.AllowRules },
        { "star matches the rest", ["/log=C:\\x.log"], """{"Patterns":["/log=*"]}""", Check.AllowRules },
        { "whole value", ["/quiet2"], """{"Patterns":["/quiet"]}""", Check.UngrantedOptIn },
        { "each parameter covered", ["/quiet", "/norestart"], """{"Patterns":["/quiet","/norestart"]}""", Check.AllowRules },
        { "one parameter uncovered", ["/quiet", "/norestart"], """{"Patterns":["/quiet"]}""", Check.UngrantedOptIn },
        { "Except narrows", ["/log=C:\\x.log"], """{"Patterns":["/log=*"],"Except":["/log=C:\\*"]}""", Check.UngrantedOptIn },
        { "no escape character", ["/a\\*"], """{"Patterns":["/a\\*"]}""", Check.AllowRules },
    };

    // oracle: contract CONTRACT.policy.md §grants
    // oracle: contract CONTRACT.policy.md §text-comparison
    [Theory]
    [MemberData(nameof(CustomParameterGrantCases))]
    public void CustomParameterGrants(string description, string[] parameters, string grant, Check expected)
    {
        Assert.NotNull(description);
        string rules = """[{"Id":"a","Decision":"Allow","Select":{},"Grants":{"CustomParameters":GRANT}}]""".Replace("GRANT", grant, StringComparison.Ordinal);

        Assert.Equal(expected, CheckOf(rules, WingetInstall(new RequestOptIns { CustomParameters = new(parameters) })));
    }

    // oracle: contract CONTRACT.policy.md §opt-in-evaluation
    [Fact]
    public void CustomParameterGrantsAddUpAcrossRules()
    {
        const string Rules = """
            [
                {"Id":"quiet","Decision":"Allow","Select":{},"Grants":{"CustomParameters":{"Patterns":["/quiet"]}}},
                {"Id":"norestart","Decision":"Allow","Select":{"Packages":["Contoso.*"]},"Grants":{"CustomParameters":{"Patterns":["/norestart"]}}}
            ]
            """;

        Decision decision = Evaluate(Rules, WingetInstall(new RequestOptIns { CustomParameters = new(["/quiet", "/norestart"]) }));

        Assert.Equal(new Decision(Outcome.Allow, Check.AllowRules, [new DecisionRule("quiet"), new DecisionRule("norestart")], NoOptIns, false), decision);
    }

    // oracle: contract CONTRACT.policy.md §grants
    [Fact]
    public void GrantExceptNarrowsOnlyItsOwnGrant()
    {
        const string Rules = """
            [
                {"Id":"narrow","Decision":"Allow","Select":{},"Grants":{"CustomParameters":{"Patterns":["/log=*"],"Except":["/log=C:\\*"]}}},
                {"Id":"broad","Decision":"Allow","Select":{},"Grants":{"CustomParameters":{"Patterns":["/log=*"]}}}
            ]
            """;

        Assert.Equal(Check.AllowRules, CheckOf(Rules, WingetInstall(new RequestOptIns { CustomParameters = new(["/log=C:\\x.log"]) })));
    }

    // oracle: contract CONTRACT.policy.md §opt-in-evaluation
    [Theory]
    [InlineData("""{"CustomParameters":{"Patterns":["*"]}}""", Check.UngrantedOptIn, OptIn.InstallerArguments)]
    [InlineData("""{"InstallerArguments":{}}""", Check.UngrantedOptIn, OptIn.CustomParameters)]
    [InlineData("""{"InstallerArguments":{},"CustomParameters":{"Patterns":["/quiet"]}}""", Check.AllowRules, null)]
    public void CustomParametersAndInstallerArgumentsNeedTheirOwnGrants(string grants, Check expected, OptIn? ungranted)
    {
        string rules = """[{"Id":"a","Decision":"Allow","Select":{},"Grants":GRANTS}]""".Replace("GRANTS", grants, StringComparison.Ordinal);
        PackageRequest request = WingetInstall(new RequestOptIns
        {
            CustomParameters = new(["/quiet"]),
            InstallerArguments = new("/norestart", InstallerArgumentsMode.Append),
        });

        Decision decision = Evaluate(rules, request);

        Assert.Equal(expected, decision.Check);
        Assert.Equal(ungranted is { } named ? [named] : NoOptIns, decision.OptIns);
    }

    public static TheoryData<string, string, string, Check> InstallLocationGrantCases => new()
    {
        // oracle: contract CONTRACT.policy.md §grants
        { "normalized pattern", "C:/Apps/*", "c:\\apps//Tool\\", Check.AllowRules },
        { "pattern with a trailing separator", "C:\\Apps\\", "C:/Apps", Check.AllowRules },
        { "drive root pattern", "c:/", "C:\\", Check.AllowRules },
        { "other drive", "C:\\Apps\\*", "D:\\Apps\\Tool", Check.UngrantedOptIn },
        { "prefix without star", "C:\\Apps", "C:\\Apps\\Tool", Check.UngrantedOptIn },

        // oracle: contract CONTRACT.policy.md §install-location
        { "repeated trailing separators in the pattern", "C:/Apps//", "C:\\Apps", Check.AllowRules },
        { "trailing separators in the value are dropped", "C:\\Apps", "C:/Apps//", Check.AllowRules },
        { "trailing separator after the colon is kept in the pattern", "*:\\", "D:/", Check.AllowRules },
        { "pattern kept with its separator is not a prefix", "*:\\", "D:/Apps", Check.UngrantedOptIn },
        { "drive root pattern without a separator", "C:", "C:\\", Check.UngrantedOptIn },
        { "drive root keeps its separator", "C:\\", "C:/", Check.AllowRules },
    };

    [Theory]
    [MemberData(nameof(InstallLocationGrantCases))]
    public void InstallLocationGrants(string description, string pattern, string location, Check expected)
    {
        Assert.NotNull(description);
        string rules = """[{"Id":"a","Decision":"Allow","Select":{},"Grants":{"CustomInstallLocation":{"Patterns":["PATTERN"]}}}]""".Replace("PATTERN", JsonEscape(pattern), StringComparison.Ordinal);

        Assert.Equal(expected, CheckOf(rules, WingetInstall(new RequestOptIns { CustomInstallLocation = new(location) })));
    }

    // oracle: contract CONTRACT.policy.md §opt-in-evaluation
    [Theory]
    [InlineData(new[] { "/quiet", "/log=x" }, Outcome.Deny, Check.DenyRule, "d", OptIn.CustomParameters)]
    [InlineData(new[] { "/quiet" }, Outcome.Allow, Check.AllowRules, "a", null)]
    public void CustomParameterForbids(string[] parameters, Outcome outcome, Check check, string rule, OptIn? named)
    {
        const string Rules = """
            [
                {"Id":"a","Decision":"Allow","Select":{},"Grants":{"CustomParameters":{"Patterns":["*"]}}},
                {"Id":"d","Decision":"Deny","Select":{},"Forbids":{"CustomParameters":{"Patterns":["/LOG*"]}}}
            ]
            """;

        Decision decision = Evaluate(Rules, WingetInstall(new RequestOptIns { CustomParameters = new(parameters) }));

        Assert.Equal(new Decision(outcome, check, [new DecisionRule(rule)], named is { } opt ? [opt] : NoOptIns, false), decision);
    }

    // oracle: contract CONTRACT.policy.md §opt-in-evaluation
    [Theory]
    [InlineData("C:\\Windows\\System32", Check.DenyRule)]
    [InlineData("C:\\Windows\\Temp\\x", Check.AllowRules)]
    [InlineData("C:\\Apps", Check.AllowRules)]
    public void InstallLocationForbids(string location, Check expected)
    {
        const string Rules = """
            [
                {"Id":"a","Decision":"Allow","Select":{},"Grants":{"CustomInstallLocation":{"Patterns":["*"]}}},
                {"Id":"d","Decision":"Deny","Select":{},"Forbids":{"CustomInstallLocation":{"Patterns":["c:/windows/*"],"Except":["C:/Windows/Temp/*"]}}}
            ]
            """;

        Assert.Equal(expected, CheckOf(Rules, WingetInstall(new RequestOptIns { CustomInstallLocation = new(location) })));
    }

    // oracle: contract CONTRACT.policy.md §grants
    // oracle: contract CONTRACT.policy.md §install-location
    [Theory]
    [InlineData("C:\\Windows\\", "C:\\Windows\\Temp\\", "C:\\Windows", Check.DenyRule)]
    [InlineData("C:\\Windows\\*", "C:\\Windows\\Temp\\", "C:\\Windows\\Temp", Check.AllowRules)]
    public void InstallLocationForbidPatternsDropATrailingSeparator(string forbid, string except, string location, Check expected)
    {
        string rules = """
            [
                {"Id":"a","Decision":"Allow","Select":{},"Grants":{"CustomInstallLocation":{"Patterns":["*"]}}},
                {"Id":"d","Decision":"Deny","Select":{},"Forbids":{"CustomInstallLocation":{"Patterns":["FORBID"],"Except":["EXCEPT"]}}}
            ]
            """.Replace("FORBID", JsonEscape(forbid), StringComparison.Ordinal).Replace("EXCEPT", JsonEscape(except), StringComparison.Ordinal);

        Assert.Equal(expected, CheckOf(rules, WingetInstall(new RequestOptIns { CustomInstallLocation = new(location) })));
    }

    // oracle: contract CONTRACT.policy.md §applicability
    // A plain request is allowed by a rule that grants an opt-in it does not use.
    [Fact]
    public void AllowRuleCannotRequireAnOptIn()
    {
        const string Rules = """[{"Id":"a","Decision":"Allow","Select":{},"Grants":{"Interactive":{}}}]""";

        Assert.Equal(Check.AllowRules, CheckOf(Rules, WingetInstall()));
    }

    // oracle: contract CONTRACT.policy.md §precedence
    [Theory]
    [InlineData("unreadable", Check.UnreadableRequest)]
    [InlineData("install-location", Check.ValidityWindow)]
    public void PrecedenceOutsideTheValidityWindow(string defect, Check expected)
    {
        Policy policy = ReadPolicy(DocumentWith(""","ValidUntil":"2026-01-01T00:00:00Z" """, null, "[]", "[]"));
        PackageRequest request = defect == "unreadable"
            ? WingetInstall() with { Manager = Manager.Apt }
            : WingetInstall(new RequestOptIns { CustomInstallLocation = new("Apps") });

        Assert.Equal(expected, PolicyEvaluator.Evaluate(policy, request, Time(EvaluationTime)).Check);
    }

    public static TheoryData<string, PackageRequest, Check> PrecedenceCases => new()
    {
        { "install location over missing version", Req("Install", "Winget", "winget", "Contoso.Tool", optIns: new RequestOptIns { CustomInstallLocation = new("Apps") }), Check.InstallLocation },
        { "missing version over untrusted source", Req("Install", "Winget", "msstore", "Contoso.Tool"), Check.MissingVersion },
        { "untrusted source over Deny rule", WingetInstall() with { Source = new RequestSource("msstore") }, Check.UntrustedSource },
        { "Deny rule over ungranted opt-in", WingetInstall(new RequestOptIns { Interactive = true }), Check.DenyRule },
    };

    // oracle: contract CONTRACT.policy.md §precedence
    [Theory]
    [MemberData(nameof(PrecedenceCases))]
    public void PrecedenceOfChecks(string description, PackageRequest request, Check expected)
    {
        Assert.NotNull(description);
        const string Rules = """
            [
                {"Id":"a","Decision":"Allow","Select":{}},
                {"Id":"d","Decision":"Deny","Select":{"Packages":["Contoso.Tool"]}}
            ]
            """;

        Assert.Equal(expected, EvaluateIn(Document(TrustedWinget, Rules), request).Check);
    }

    public static TheoryData<string, PackageRequest, Decision> AuditModeCases => new()
    {
        { "untrusted source", WingetInstall() with { Source = new RequestSource("msstore") }, new(Outcome.Allow, Check.UntrustedSource, NoRules, NoOptIns, true) },
        { "Deny rule", WingetInstall() with { Package = new RequestPackage("Contoso.Banned", "1.2.3") }, new(Outcome.Allow, Check.DenyRule, [new DecisionRule("ban", "Banned")], NoOptIns, true) },
        { "ungranted opt-in", WingetInstall(new RequestOptIns { SkipHashCheck = true }), new(Outcome.Allow, Check.UngrantedOptIn, [new DecisionRule("tools")], [OptIn.SkipHashCheck], true) },
        { "default deny", WingetInstall(new RequestOptIns { Interactive = true }) with { Package = new RequestPackage("Fabrikam.App", "1.2.3") }, new(Outcome.Allow, Check.DefaultDeny, NoRules, [OptIn.Interactive], true) },
        { "allowed request is not audited", WingetInstall(), new(Outcome.Allow, Check.AllowRules, [new DecisionRule("tools")], NoOptIns, false) },
        { "unreadable request", WingetInstall() with { Manager = Manager.Apt }, new(Outcome.Deny, Check.UnreadableRequest, NoRules, NoOptIns, false) },
        { "install location", WingetInstall(new RequestOptIns { CustomInstallLocation = new("\\\\server\\share") }), new(Outcome.Deny, Check.InstallLocation, NoRules, NoOptIns, false) },
        { "missing version", Req("Install", "Winget", "winget", "Contoso.Tool"), new(Outcome.Deny, Check.MissingVersion, NoRules, NoOptIns, false) },
    };

    // oracle: contract CONTRACT.policy.md §audit-mode
    [Theory]
    [MemberData(nameof(AuditModeCases))]
    public void AuditMode(string description, PackageRequest request, Decision expected)
    {
        Assert.NotNull(description);
        const string Rules = """
            [
                {"Id":"tools","Decision":"Allow","Select":{"Packages":["Contoso.*"]}},
                {"Id":"ban","Decision":"Deny","Reason":"Banned","Select":{"Packages":["Contoso.Banned"]}}
            ]
            """;

        Assert.Equal(expected, EvaluateIn(DocumentWith(string.Empty, """{"AuditMode":true}""", TrustedWinget, Rules), request));
    }

    // oracle: contract CONTRACT.policy.md §audit-mode
    [Fact]
    public void AuditModeDoesNotApplyOutsideTheValidityWindow()
    {
        string text = DocumentWith(""","ValidFrom":"2027-01-01T00:00:00Z" """, """{"AuditMode":true}""", TrustAll, "[]");

        Assert.Equal(new Decision(Outcome.Deny, Check.ValidityWindow, NoRules, NoOptIns, false), EvaluateIn(text, WingetInstall()));
    }

    // oracle: contract CONTRACT.policy.md §audit-mode
    [Fact]
    public void AuditModeFalseDenies()
    {
        string text = DocumentWith(string.Empty, """{"AuditMode":false}""", TrustAll, "[]");

        Assert.Equal(new Decision(Outcome.Deny, Check.DefaultDeny, NoRules, NoOptIns, false), EvaluateIn(text, WingetInstall()));
    }

    // oracle: contract CONTRACT.policy.md §decision
    [Fact]
    public void DenyRuleDecisionNamesEveryDenyingRuleInPolicyOrder()
    {
        const string Rules = """
            [
                {"Id":"z-location","Decision":"Deny","Reason":"No locations","Select":{},"Forbids":{"CustomInstallLocation":{"Patterns":["*"]}}},
                {"Id":"allow","Decision":"Allow","Select":{},"Grants":{"Interactive":{},"NoUpgrade":{},"CustomInstallLocation":{"Patterns":["*"]}}},
                {"Id":"a-interactive","Decision":"Deny","Select":{},"Forbids":{"NoUpgrade":{},"Interactive":{}}},
                {"Id":"not-applicable","Decision":"Deny","Select":{"Operations":["Uninstall"]}},
                {"Id":"not-denying","Decision":"Deny","Select":{},"Forbids":{"KillBeforeOperation":{}}}
            ]
            """;
        PackageRequest request = WingetInstall(new RequestOptIns { NoUpgrade = true, Interactive = true, CustomInstallLocation = new("C:\\Apps") });

        Assert.Equal(
            new Decision(
                Outcome.Deny,
                Check.DenyRule,
                [new DecisionRule("z-location", "No locations"), new DecisionRule("a-interactive")],
                [OptIn.Interactive, OptIn.CustomInstallLocation, OptIn.NoUpgrade],
                false),
            Evaluate(Rules, request));
    }

    // oracle: contract CONTRACT.policy.md §decision
    [Fact]
    public void UngrantedOptInDecisionNamesEveryApplicableAllowRule()
    {
        const string Rules = """
            [
                {"Id":"b","Decision":"Allow","Reason":"Kill","Select":{},"Grants":{"KillBeforeOperation":{}}},
                {"Id":"other","Decision":"Allow","Select":{"Operations":["Uninstall"]},"Grants":{"NoUpgrade":{}}},
                {"Id":"a","Decision":"Allow","Select":{"Packages":["Contoso.*"]}}
            ]
            """;
        PackageRequest request = WingetInstall(new RequestOptIns { KillBeforeOperation = new(["tool.exe"]), NoUpgrade = true, SkipHashCheck = true });

        Assert.Equal(
            new Decision(Outcome.Deny, Check.UngrantedOptIn, [new DecisionRule("b", "Kill"), new DecisionRule("a")], [OptIn.SkipHashCheck, OptIn.NoUpgrade], false),
            Evaluate(Rules, request));
    }

    // oracle: contract CONTRACT.policy.md §decision
    [Fact]
    public void AllowDecisionNamesEveryApplicableAllowRule()
    {
        const string Rules = """
            [
                {"Id":"broad","Decision":"Allow","Select":{}},
                {"Id":"narrow","Decision":"Allow","Reason":"Contoso","Select":{"Packages":["Contoso.*"]},"Grants":{"Interactive":{}}},
                {"Id":"other","Decision":"Allow","Select":{"Packages":["Fabrikam.*"]}}
            ]
            """;

        Assert.Equal(
            new Decision(Outcome.Allow, Check.AllowRules, [new DecisionRule("broad"), new DecisionRule("narrow", "Contoso")], NoOptIns, false),
            Evaluate(Rules, WingetInstall(new RequestOptIns { Interactive = true })));
    }

    private static string JsonEscape(string text) => text.Replace("\\", "\\\\", StringComparison.Ordinal);

    /// <summary>Builds a policy document with the metadata extended by <paramref name="metadataExtra"/> and an optional enforcement object.</summary>
    private static string DocumentWith(string metadataExtra, string? enforcement, string trustedSources, string rules)
    {
        string metadata = Metadata.Replace("\"Revision\":1", $"\"Revision\":1{metadataExtra.Trim()}", StringComparison.Ordinal);
        string enforcementMember = enforcement is null ? string.Empty : $",\"Enforcement\":{enforcement}";
        return $$"""{"PolicyFormatVersion":"2.0.0","Metadata":{{metadata}}{{enforcementMember}},"TrustedSources":{{trustedSources}},"Rules":{{rules}} }""";
    }

    private static Decision EvaluateIn(string policyText, PackageRequest request)
        => PolicyEvaluator.Evaluate(ReadPolicy(policyText), request, Time(EvaluationTime));
}