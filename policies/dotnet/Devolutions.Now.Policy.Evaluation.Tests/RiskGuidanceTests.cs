using System.Text;

using Xunit;

namespace Devolutions.Now.Policy.Evaluation.Tests;

public sealed class RiskGuidanceTests
{
    private const string Reviewed = """ "Packages": ["a"] """;

    private static string Document(string rules, string trustedSources = "", bool auditMode = false, bool validUntil = true)
    {
        string until = validUntil ? """, "ValidUntil": "2099-01-01T00:00:00Z" """ : string.Empty;
        string enforcement = auditMode ? """ "Enforcement": {"AuditMode": true}, """ : string.Empty;
        return $$"""
            {"PolicyFormatVersion": "2.0.0", {{enforcement}}
             "Metadata": {"Id": "p", "Publisher": "x", "Revision": 1, "PublishedAt": "2026-01-01T00:00:00Z"{{until}}},
             "TrustedSources": [{{trustedSources}}], "Rules": [{{rules}}]}
            """;
    }

    private static string AllowRule(string select, string? grants = null, string? extra = null, string id = "r")
    {
        string grantsMember = grants is null ? string.Empty : ", \"Grants\": { " + grants + " }";
        return "{\"Id\": \"" + id + "\", \"Decision\": \"Allow\", " + extra + " \"Select\": { " + select + " }" + grantsMember + "}";
    }

    private static IReadOnlyList<RiskWarning> Warnings(string document)
    {
        PolicyReadResult result = PolicyReader.Read(Encoding.UTF8.GetBytes(document));
        Assert.True(result.IsValid, string.Join(", ", result.Errors));
        return RiskGuidance.Evaluate(result.Policy);
    }

    public static TheoryData<string, RiskWarning> GrantRows => new()
    {
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, table row "a grant of PrePostCommands" (High).
        { """ "PrePostCommands": {} """, new(RiskLevel.High, RiskKind.GrantPrePostCommands, "/Rules/0/Grants/PrePostCommands") },
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, table row "a grant of InstallerArguments" (High).
        { """ "InstallerArguments": {} """, new(RiskLevel.High, RiskKind.GrantInstallerArguments, "/Rules/0/Grants/InstallerArguments") },
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, table row "a grant of SkipHashCheck" (High).
        { """ "SkipHashCheck": {} """, new(RiskLevel.High, RiskKind.GrantSkipHashCheck, "/Rules/0/Grants/SkipHashCheck") },
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, table row "a grant of Interactive" (High).
        { """ "Interactive": {} """, new(RiskLevel.High, RiskKind.GrantInteractive, "/Rules/0/Grants/Interactive") },
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, table row "a CustomParameters grant with the pattern *" (High).
        { """ "CustomParameters": {"Patterns": ["*"]} """, new(RiskLevel.High, RiskKind.GrantCustomParametersAny, "/Rules/0/Grants/CustomParameters") },
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, table row "a CustomParameters grant with other patterns" (Medium).
        { """ "CustomParameters": {"Patterns": ["--quiet"]} """, new(RiskLevel.Medium, RiskKind.GrantCustomParametersPatterns, "/Rules/0/Grants/CustomParameters") },
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, table row "a grant of CustomInstallLocation" (Medium).
        { """ "CustomInstallLocation": {"Patterns": ["C:\\Tools\\*"]} """, new(RiskLevel.Medium, RiskKind.GrantCustomInstallLocation, "/Rules/0/Grants/CustomInstallLocation") },
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, table row "a grant of KillBeforeOperation" (Medium).
        { """ "KillBeforeOperation": {} """, new(RiskLevel.Medium, RiskKind.GrantKillBeforeOperation, "/Rules/0/Grants/KillBeforeOperation") },
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, table row "a grant of UninstallPrevious or NoUpgrade" (Low).
        { """ "UninstallPrevious": {} """, new(RiskLevel.Low, RiskKind.GrantUninstallPreviousOrNoUpgrade, "/Rules/0/Grants/UninstallPrevious") },
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, table row "a grant of UninstallPrevious or NoUpgrade" (Low).
        { """ "NoUpgrade": {} """, new(RiskLevel.Low, RiskKind.GrantUninstallPreviousOrNoUpgrade, "/Rules/0/Grants/NoUpgrade") },
    };

    // oracle: mutant a wrong RiskKind or pointer in a warning; the contract states the level of each row, and the kind and pointer are the RiskKind and RiskWarning.Pointer documentation's.
    [Theory]
    [MemberData(nameof(GrantRows))]
    public void GrantGivesItsRowAtTheRowsLevel(string grants, RiskWarning expected)
    {
        Assert.Equal([expected], Warnings(Document(AllowRule(Reviewed, grants))));
    }

    public static TheoryData<string, string, RiskWarning> LoweredRows => new()
    {
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, "one level lower ... when its Select has Elevation: NonElevated"; a High grant row becomes Medium.
        { """ "Packages": ["a"], "Elevation": "NonElevated" """, """ "PrePostCommands": {} """, new(RiskLevel.Medium, RiskKind.GrantPrePostCommands, "/Rules/0/Grants/PrePostCommands") },
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, same sentence; a Medium grant row becomes Low.
        { """ "Packages": ["a"], "Elevation": "NonElevated" """, """ "KillBeforeOperation": {} """, new(RiskLevel.Low, RiskKind.GrantKillBeforeOperation, "/Rules/0/Grants/KillBeforeOperation") },
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, same sentence, "never below Low"; a Low grant row stays Low.
        { """ "Packages": ["a"], "Elevation": "NonElevated" """, """ "NoUpgrade": {} """, new(RiskLevel.Low, RiskKind.GrantUninstallPreviousOrNoUpgrade, "/Rules/0/Grants/NoUpgrade") },
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, same sentence; the CustomParameters row with * is High, so it becomes Medium.
        { """ "Packages": ["a"], "Elevation": "NonElevated" """, """ "CustomParameters": {"Patterns": ["*"]} """, new(RiskLevel.Medium, RiskKind.GrantCustomParametersAny, "/Rules/0/Grants/CustomParameters") },
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, same sentence; an Elevated rule is not lowered.
        { """ "Packages": ["a"], "Elevation": "Elevated" """, """ "PrePostCommands": {} """, new(RiskLevel.High, RiskKind.GrantPrePostCommands, "/Rules/0/Grants/PrePostCommands") },
    };

    // oracle: mutant a wrong RiskKind or pointer in a warning; the contract states the level of each row, and the kind and pointer are the RiskKind and RiskWarning.Pointer documentation's.
    [Theory]
    [MemberData(nameof(LoweredRows))]
    public void NonElevatedRuleLowersGrantRowsOneLevelNeverBelowLow(string select, string grants, RiskWarning expected)
    {
        Assert.Equal([expected], Warnings(Document(AllowRule(select, grants))));
    }

    public static TheoryData<string, RiskWarning[]> RuleRows => new()
    {
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, table row "an Allow rule without Packages" (Medium).
        { """ "Operations": ["Install"] """, [new(RiskLevel.Medium, RiskKind.AllowRuleWithoutPackages, "/Rules/0")] },
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, rows "an Allow rule whose Select is {}" (High) and "without Packages" (Medium).
        { string.Empty, [new(RiskLevel.High, RiskKind.AllowRuleSelectsEverything, "/Rules/0"), new(RiskLevel.Medium, RiskKind.AllowRuleWithoutPackages, "/Rules/0")] },
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, row "without Packages" (Medium) lowered by Elevation: NonElevated to Low.
        { """ "Elevation": "NonElevated" """, [new(RiskLevel.Low, RiskKind.AllowRuleWithoutPackages, "/Rules/0")] },
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, row "without Packages" (Medium) lowered by Scopes whose every entry is User to Low.
        { """ "Scopes": ["User"] """, [new(RiskLevel.Low, RiskKind.AllowRuleWithoutPackages, "/Rules/0")] },
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, row "without Packages" (Medium) is not met by a rule with Packages.
        { """ "Packages": ["a"] """, [] },
    };

    // oracle: mutant a wrong RiskKind or pointer in a warning, and the order of a rule's own rows, as RiskGuidance.Evaluate documents it; the contract states the level of each row, and the kind and pointer are the RiskKind and RiskWarning.Pointer documentation's.
    [Theory]
    [MemberData(nameof(RuleRows))]
    public void AllowRuleGivesItsRows(string select, RiskWarning[] expected)
    {
        Assert.Equal(expected, Warnings(Document(AllowRule(select))));
    }

    // oracle: contract policies/CONTRACT.policy.md §risk-guidance, "For a row about a grant or an Allow rule ... one level lower ... when ... one of its Except entries has Elevation: Elevated and no other key"; the rows "whose Select is {}" (High) and "without Packages" (Medium) become Medium and Low.
    [Fact]
    public void ExceptOnElevatedLowersTheRulesOwnRows()
    {
        string rule = AllowRule(string.Empty, extra: """ "Except": [{"Elevation": "Elevated"}], """);

        Assert.Equal(
            [
                new RiskWarning(RiskLevel.Medium, RiskKind.AllowRuleSelectsEverything, "/Rules/0"),
                new RiskWarning(RiskLevel.Low, RiskKind.AllowRuleWithoutPackages, "/Rules/0"),
            ],
            Warnings(Document(rule)));
    }

    public static TheoryData<string, RiskWarning[]> CustomParameterReadings => new()
    {
        // oracle: mutant the reading RiskGuidance.Readings.CustomParametersRows, which gives the High row only for a * pattern among others; the contract does not say whether the Medium row also applies.
        { """ "Patterns": ["--quiet", "*"] """, [new(RiskLevel.High, RiskKind.GrantCustomParametersAny, "/Rules/0/Grants/CustomParameters")] },
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, "A pattern * means a pattern made only of * characters"; ** is such a pattern.
        { """ "Patterns": ["**"] """, [new(RiskLevel.High, RiskKind.GrantCustomParametersAny, "/Rules/0/Grants/CustomParameters")] },
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, same sentence; a pattern with a * and other characters is not a * pattern.
        { """ "Patterns": ["--x*"] """, [new(RiskLevel.Medium, RiskKind.GrantCustomParametersPatterns, "/Rules/0/Grants/CustomParameters")] },
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, same sentence; a * in Except is not a granted pattern.
        { """ "Patterns": ["--x"], "Except": ["*"] """, [new(RiskLevel.Medium, RiskKind.GrantCustomParametersPatterns, "/Rules/0/Grants/CustomParameters")] },
    };

    // oracle: mutant a wrong RiskKind or pointer in a warning; the contract states the level of each row, and the kind and pointer are the RiskKind and RiskWarning.Pointer documentation's.
    [Theory]
    [MemberData(nameof(CustomParameterReadings))]
    public void CustomParametersGrantGivesOneWarning(string grant, RiskWarning[] expected)
    {
        Assert.Equal(expected, Warnings(Document(AllowRule(Reviewed, "\"CustomParameters\": { " + grant + " }"))));
    }

    public static TheoryData<string, string, string, RiskLevel> ElevationNarrowings => new()
    {
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, "one level lower ... when ... its Select has Scopes whose every entry is User"; a High grant row becomes Medium.
        { "Select Scopes User lowers", """ "Packages": ["a"], "Scopes": ["User"] """, string.Empty, RiskLevel.Medium },
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, same sentence, "every entry"; Machine among the scopes keeps the level.
        { "Select Scopes User and Machine keeps the level", """ "Packages": ["a"], "Scopes": ["User", "Machine"] """, string.Empty, RiskLevel.High },
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, same sentence; Scopes Machine keeps the level.
        { "Select Scopes Machine keeps the level", """ "Packages": ["a"], "Scopes": ["Machine"] """, string.Empty, RiskLevel.High },
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, "one of its Except entries has Elevation: Elevated and no other key"; a High grant row becomes Medium.
        { "Except Elevated alone lowers", Reviewed, """ "Except": [{"Elevation": "Elevated"}], """, RiskLevel.Medium },
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, same sentence, "one of its Except entries"; another entry beside it does not matter.
        { "Except Elevated beside another entry lowers", Reviewed, """ "Except": [{"Packages": ["b"]}, {"Elevation": "Elevated"}], """, RiskLevel.Medium },
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, same sentence, "and no other key"; an entry with another key keeps the level.
        { "Except Elevated with another key keeps the level", Reviewed, """ "Except": [{"Elevation": "Elevated", "Packages": ["b"]}], """, RiskLevel.High },
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, same sentence; an entry excluding NonElevated keeps the level.
        { "Except NonElevated keeps the level", Reviewed, """ "Except": [{"Elevation": "NonElevated"}], """, RiskLevel.High },
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, "one level lower"; two of the cases together still lower by one level.
        { "Two cases together lower by one level", """ "Packages": ["a"], "Elevation": "NonElevated" """, """ "Except": [{"Elevation": "Elevated"}], """, RiskLevel.Medium },
        // oracle: mutant the reading RiskGuidance.Readings.LowersRuleRows, under which a rule that excludes elevated requests in a way the sentence does not list keeps the full level; the contract does not say what such a rule gives.
        { "Except Scopes Machine keeps the level", Reviewed, """ "Except": [{"Scopes": ["Machine"]}], """, RiskLevel.High },
    };

    // oracle: mutant a wrong RiskKind or pointer in a warning; the contract states the level of each row, and the kind and pointer are the RiskKind and RiskWarning.Pointer documentation's.
    [Theory]
    [MemberData(nameof(ElevationNarrowings))]
    public void RuleThatCannotSelectElevatedRequestsLowersItsRows(string label, string select, string except, RiskLevel expected)
    {
        _ = label;
        string rule = AllowRule(select, """ "PrePostCommands": {} """, extra: except);

        Assert.Equal([new RiskWarning(expected, RiskKind.GrantPrePostCommands, "/Rules/0/Grants/PrePostCommands")], Warnings(Document(rule)));
    }

    // oracle: mutant the reading RiskGuidance.Readings.RuleWarns, under which a disabled rule matches the same rows at the same level; the contract does not say whether a disabled rule warns.
    // oracle: mutant the order and the pointer of the warnings, as RiskGuidance.Evaluate and RiskWarning.Pointer document them.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DisabledRuleWarnsLikeAnEnabledRule(bool enabled)
    {
        string rule = AllowRule(string.Empty, """ "PrePostCommands": {} """, $"\"Enabled\": {(enabled ? "true" : "false")},");

        Assert.Equal(
            [
                new RiskWarning(RiskLevel.High, RiskKind.AllowRuleSelectsEverything, "/Rules/0"),
                new RiskWarning(RiskLevel.Medium, RiskKind.AllowRuleWithoutPackages, "/Rules/0"),
                new RiskWarning(RiskLevel.High, RiskKind.GrantPrePostCommands, "/Rules/0/Grants/PrePostCommands"),
            ],
            Warnings(Document(rule)));
    }

    public static TheoryData<string> DenyRules => new()
    {
        // oracle: contract policies/CONTRACT.policy.md §risk-guidance, rows about "an Allow rule"; a Deny rule without Packages and with an empty Select is not one.
        { """{"Id": "r", "Decision": "Deny", "Select": {}}""" },
        // oracle: contract policies/CONTRACT.policy.md §grants, Grants belong to Allow rules; a Deny rule's Forbids are not grants and match no row.
        { """{"Id": "r", "Decision": "Deny", "Select": {"Packages": ["a"]}, "Forbids": {"PrePostCommands": {}, "SkipHashCheck": {}}}""" },
    };

    [Theory]
    [MemberData(nameof(DenyRules))]
    public void DenyRuleNeverWarns(string rule)
    {
        Assert.Empty(Warnings(Document(rule)));
    }

    // oracle: contract policies/CONTRACT.policy.md §risk-guidance, rows "an AnySource trusted source for Scoop" (High) and "for another manager" (Medium).
    // oracle: mutant a wrong RiskKind or pointer in a warning; the contract states the level of each row, and the kind and pointer are the RiskKind and RiskWarning.Pointer documentation's.
    [Theory]
    [InlineData("Scoop", RiskLevel.High, RiskKind.TrustedAnySourceScoop)]
    [InlineData("Winget", RiskLevel.Medium, RiskKind.TrustedAnySourceOther)]
    public void AnySourceTrustedSourceGivesItsRow(string manager, RiskLevel level, RiskKind kind)
    {
        string trusted = $$"""{"Manager": "Winget", "Source": "winget"}, {"Manager": "{{manager}}", "AnySource": true}""";

        Assert.Equal([new RiskWarning(level, kind, "/TrustedSources/1")], Warnings(Document(string.Empty, trusted)));
    }

    // oracle: contract policies/CONTRACT.policy.md §risk-guidance, rows "Enforcement.AuditMode set to true" (High) and "no Metadata.ValidUntil" (Low).
    // oracle: mutant the pointers, including /Metadata/ValidUntil for a missing member, and the order of the two warnings, as RiskWarning.Pointer and RiskGuidance.Evaluate document them.
    [Fact]
    public void AuditModeAndMissingValidUntilGiveTheirRows()
    {
        Assert.Equal(
            [
                new RiskWarning(RiskLevel.Low, RiskKind.NoValidUntil, "/Metadata/ValidUntil"),
                new RiskWarning(RiskLevel.High, RiskKind.AuditModeOn, "/Enforcement/AuditMode"),
            ],
            Warnings(Document(string.Empty, auditMode: true, validUntil: false)));
    }

    // oracle: contract policies/CONTRACT.policy.md §risk-guidance, "Enforcement.AuditMode set to true": audit mode off and a ValidUntil give no warning.
    [Fact]
    public void SafePolicyGivesNoWarning()
    {
        Assert.Empty(Warnings(Document(AllowRule(Reviewed), """{"Manager": "Winget", "Source": "winget"}""")));
    }

    // oracle: contract policies/CONTRACT.policy.md §risk-guidance, "For a row about a grant or an Allow rule" is lowered; the rows about a trusted source, audit mode and ValidUntil are not, whatever the rules select.
    // oracle: mutant the order and the pointers of the four warnings, as RiskGuidance.Evaluate and RiskWarning.Pointer document them.
    [Fact]
    public void NonElevatedRuleDoesNotLowerRowsThatAreNotAboutAGrantOrAnAllowRule()
    {
        string rule = AllowRule(""" "Packages": ["a"], "Elevation": "NonElevated" """);

        Assert.Equal(
            [
                new RiskWarning(RiskLevel.Low, RiskKind.NoValidUntil, "/Metadata/ValidUntil"),
                new RiskWarning(RiskLevel.High, RiskKind.AuditModeOn, "/Enforcement/AuditMode"),
                new RiskWarning(RiskLevel.High, RiskKind.TrustedAnySourceScoop, "/TrustedSources/0"),
                new RiskWarning(RiskLevel.Medium, RiskKind.TrustedAnySourceOther, "/TrustedSources/1"),
            ],
            Warnings(Document(rule, """{"Manager": "Scoop", "AnySource": true}, {"Manager": "Winget", "AnySource": true}""", auditMode: true, validUntil: false)));
    }

    // oracle: mutant the order Metadata, Enforcement, TrustedSources, then each rule with its own rows before its grants, as the RiskGuidance.Evaluate documentation states it; the contract specifies no order.
    [Fact]
    public void WarningsComeByTopLevelKeyThenRuleThenOptInTable()
    {
        string rules = AllowRule(Reviewed, """ "NoUpgrade": {}, "SkipHashCheck": {} """) + ", " + AllowRule(string.Empty, id: "s");

        Assert.Equal(
            [
                new RiskWarning(RiskLevel.Low, RiskKind.NoValidUntil, "/Metadata/ValidUntil"),
                new RiskWarning(RiskLevel.High, RiskKind.AuditModeOn, "/Enforcement/AuditMode"),
                new RiskWarning(RiskLevel.Medium, RiskKind.TrustedAnySourceOther, "/TrustedSources/0"),
                new RiskWarning(RiskLevel.High, RiskKind.GrantSkipHashCheck, "/Rules/0/Grants/SkipHashCheck"),
                new RiskWarning(RiskLevel.Low, RiskKind.GrantUninstallPreviousOrNoUpgrade, "/Rules/0/Grants/NoUpgrade"),
                new RiskWarning(RiskLevel.High, RiskKind.AllowRuleSelectsEverything, "/Rules/1"),
                new RiskWarning(RiskLevel.Medium, RiskKind.AllowRuleWithoutPackages, "/Rules/1"),
            ],
            Warnings(Document(rules, """{"Manager": "Winget", "AnySource": true}""", auditMode: true, validUntil: false)));
    }

    // oracle: mutant the order of a rule's grants, the opt-ins table order of policies/CONTRACT.policy.md §opt-ins, as the RiskGuidance.Evaluate documentation states it; the contract specifies no order for warnings, so the order is the code's.
    [Fact]
    public void GrantsComeInOptInTableOrderWhateverTheKeyOrder()
    {
        string forward = Document(AllowRule(Reviewed, """ "Interactive": {}, "NoUpgrade": {}, "PrePostCommands": {} """));
        string reversed = Document(AllowRule(Reviewed, """ "PrePostCommands": {}, "NoUpgrade": {}, "Interactive": {} """));

        RiskWarning[] expected =
        [
            new(RiskLevel.High, RiskKind.GrantInteractive, "/Rules/0/Grants/Interactive"),
            new(RiskLevel.High, RiskKind.GrantPrePostCommands, "/Rules/0/Grants/PrePostCommands"),
            new(RiskLevel.Low, RiskKind.GrantUninstallPreviousOrNoUpgrade, "/Rules/0/Grants/NoUpgrade"),
        ];
        Assert.Equal(expected, Warnings(forward));
        Assert.Equal(expected, Warnings(reversed));
    }
}