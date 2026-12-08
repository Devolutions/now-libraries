using System.Diagnostics;

namespace Devolutions.Now.Policy.Evaluation;

/// <summary>The level of a risk warning (§risk-guidance).</summary>
public enum RiskLevel
{
    Low,
    Medium,
    High,
}

/// <summary>The row of the §risk-guidance table that a risk warning comes from.</summary>
public enum RiskKind
{
    /// <summary>A grant of <c>PrePostCommands</c>.</summary>
    GrantPrePostCommands,

    /// <summary>A grant of <c>InstallerArguments</c>.</summary>
    GrantInstallerArguments,

    /// <summary>A grant of <c>SkipHashCheck</c>.</summary>
    GrantSkipHashCheck,

    /// <summary>A grant of <c>Interactive</c>.</summary>
    GrantInteractive,

    /// <summary>A <c>CustomParameters</c> grant with the pattern <c>*</c>.</summary>
    GrantCustomParametersAny,

    /// <summary>A <c>CustomParameters</c> grant with other patterns.</summary>
    GrantCustomParametersPatterns,

    /// <summary>A grant of <c>CustomInstallLocation</c>.</summary>
    GrantCustomInstallLocation,

    /// <summary>A grant of <c>KillBeforeOperation</c>.</summary>
    GrantKillBeforeOperation,

    /// <summary>A grant of <c>UninstallPrevious</c> or <c>NoUpgrade</c>.</summary>
    GrantUninstallPreviousOrNoUpgrade,

    /// <summary>An <c>AnySource</c> trusted source for <c>Scoop</c>.</summary>
    TrustedAnySourceScoop,

    /// <summary>An <c>AnySource</c> trusted source for another manager.</summary>
    TrustedAnySourceOther,

    /// <summary>An Allow rule whose <c>Select</c> is <c>{}</c>.</summary>
    AllowRuleSelectsEverything,

    /// <summary>An Allow rule without <c>Packages</c>.</summary>
    AllowRuleWithoutPackages,

    /// <summary><c>Enforcement.AuditMode</c> set to <c>true</c>.</summary>
    AuditModeOn,

    /// <summary>No <c>Metadata.ValidUntil</c>.</summary>
    NoValidUntil,
}

/// <summary>A risk warning about a valid policy (§risk-guidance).</summary>
/// <param name="Level">The level of the row, one lower, never below Low, for a grant or an Allow rule whose <c>Select</c> has <c>Elevation: NonElevated</c> or only <c>User</c> in <c>Scopes</c>, or whose <c>Except</c> has an entry that is exactly <c>{"Elevation": "Elevated"}</c>.</param>
/// <param name="Kind">The row.</param>
/// <param name="Pointer">The RFC 6901 JSON Pointer to the construct: a grant key, a trusted-source entry, a rule, <c>/Enforcement/AuditMode</c>, or <c>/Metadata/ValidUntil</c> for a missing <c>ValidUntil</c>.</param>
public readonly record struct RiskWarning(RiskLevel Level, RiskKind Kind, string Pointer);

/// <summary>Finds the constructs of a policy that the risk guidance of the contract warns about (§risk-guidance).</summary>
public static class RiskGuidance
{
    /// <summary>Returns the warnings of a valid policy.</summary>
    /// <param name="policy">The policy.</param>
    /// <returns>
    /// The warnings in the order of the top-level keys <c>Metadata</c>, <c>Enforcement</c>, <c>TrustedSources</c> and <c>Rules</c>, each list in document order, and for a rule its own rows before its grants, which come in the order of the opt-ins table of §opt-ins whatever the order of the keys in the document.
    /// </returns>
    public static IReadOnlyList<RiskWarning> Evaluate(Policy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);

        List<RiskWarning> warnings = [];

        if (policy.ValidUntil is null)
        {
            warnings.Add(new RiskWarning(RiskLevel.Low, RiskKind.NoValidUntil, "/Metadata/ValidUntil"));
        }

        if (policy.AuditMode)
        {
            warnings.Add(new RiskWarning(RiskLevel.High, RiskKind.AuditModeOn, "/Enforcement/AuditMode"));
        }

        for (int i = 0; i < policy.TrustedSources.Count; i++)
        {
            SourceSelector source = policy.TrustedSources[i];
            if (source.Source is null)
            {
                warnings.Add(source.Manager == Manager.Scoop
                    ? new RiskWarning(RiskLevel.High, RiskKind.TrustedAnySourceScoop, $"/TrustedSources/{i}")
                    : new RiskWarning(RiskLevel.Medium, RiskKind.TrustedAnySourceOther, $"/TrustedSources/{i}"));
            }
        }

        for (int i = 0; i < policy.Rules.Count; i++)
        {
            Rule rule = policy.Rules[i];
            if (rule.Decision == Outcome.Allow && Readings.RuleWarns(rule))
            {
                AddAllowRuleWarnings(warnings, rule, $"/Rules/{i}");
            }
        }

        return warnings;
    }

    private static void AddAllowRuleWarnings(List<RiskWarning> warnings, Rule rule, string rulePointer)
    {
        bool lowered = Readings.LowersRuleRows(rule);

        foreach ((RiskLevel level, RiskKind kind) in Readings.RuleRows(rule.Select))
        {
            warnings.Add(new RiskWarning(Lowered(level, lowered), kind, rulePointer));
        }

        // OptIn declares its members in the order of the §opt-ins table.
        foreach (OptInPatterns grant in (rule.OptIns ?? []).OrderBy(static grant => grant.OptIn))
        {
            foreach ((RiskLevel level, RiskKind kind) in GrantRows(grant))
            {
                warnings.Add(new RiskWarning(Lowered(level, lowered), kind, $"{rulePointer}/Grants/{ClosedSet.NameOf(grant.OptIn)}"));
            }
        }
    }

    private static IEnumerable<(RiskLevel Level, RiskKind Kind)> GrantRows(OptInPatterns grant) => grant.OptIn switch
    {
        OptIn.PrePostCommands => [(RiskLevel.High, RiskKind.GrantPrePostCommands)],
        OptIn.InstallerArguments => [(RiskLevel.High, RiskKind.GrantInstallerArguments)],
        OptIn.SkipHashCheck => [(RiskLevel.High, RiskKind.GrantSkipHashCheck)],
        OptIn.Interactive => [(RiskLevel.High, RiskKind.GrantInteractive)],
        OptIn.CustomParameters => Readings.CustomParametersRows(grant),
        OptIn.CustomInstallLocation => [(RiskLevel.Medium, RiskKind.GrantCustomInstallLocation)],
        OptIn.KillBeforeOperation => [(RiskLevel.Medium, RiskKind.GrantKillBeforeOperation)],
        OptIn.UninstallPrevious or OptIn.NoUpgrade => [(RiskLevel.Low, RiskKind.GrantUninstallPreviousOrNoUpgrade)],
        _ => throw new UnreachableException(),
    };

    private static RiskLevel Lowered(RiskLevel level, bool lowered)
        => lowered && level > RiskLevel.Low ? level - 1 : level;

    /// <summary>The readings of §risk-guidance that a later wording of the contract may change; each is answered in one place.</summary>
    private static class Readings
    {
        /// <summary>
        /// The rows a <c>CustomParameters</c> grant matches.
        /// Reading: "A pattern `*` means a pattern made only of `*` characters." and the rows "with the pattern `*`" and "with other patterns".
        /// A grant with at least one such pattern matches the High row only, since the Medium row is read as "with no such pattern".
        /// </summary>
        internal static IEnumerable<(RiskLevel Level, RiskKind Kind)> CustomParametersRows(OptInPatterns grant)
            => grant.Patterns.Any(static pattern => pattern.All(static c => c == '*'))
                ? [(RiskLevel.High, RiskKind.GrantCustomParametersAny)]
                : [(RiskLevel.Medium, RiskKind.GrantCustomParametersPatterns)];

        /// <summary>
        /// Whether a rule is checked at all.
        /// Reading: "A rule whose `Enabled` is `false` is never applicable." (§rules) says what a disabled rule does to a request, while "Each row that a construct matches gives one warning at the row's level." speaks of constructs, and no row excludes a disabled rule, so a disabled rule warns like an enabled one.
        /// </summary>
        internal static bool RuleWarns(Rule rule) => true;

        /// <summary>
        /// Whether the rows of an Allow rule and its grants are one level lower.
        /// Reading: "the level applies when the rule can select `Elevated` requests, and is one level lower, never below Low, when its `Select` has `Elevation: NonElevated`, its `Select` has `Scopes` whose every entry is `User`, or one of its `Except` entries has `Elevation: Elevated` and no other key."
        /// A rule that cannot select an <c>Elevated</c> request in another way, such as through <c>Except: [{"Scopes": ["Machine"]}]</c>, fits none of these cases and keeps the full level, the more cautious answer.
        /// </summary>
        internal static bool LowersRuleRows(Rule rule)
            => rule.Select.Elevation == Elevation.NonElevated
                || (rule.Select.Scopes is { } scopes && scopes.All(static scope => scope == Scope.User))
                || rule.Except.Contains(ExcludesElevated);

        /// <summary>The <c>Except</c> entry <c>{"Elevation": "Elevated"}</c>, which has no other key.</summary>
        private static readonly Selection ExcludesElevated = Selection.Empty with { Elevation = Elevation.Elevated };

        /// <summary>
        /// The rows an Allow rule's <c>Select</c> matches.
        /// Reading: "Each row that a construct matches gives one warning at the row's level."
        /// <c>{}</c> is also an Allow rule without <c>Packages</c>, so it matches both rows and gets both warnings.
        /// </summary>
        internal static IEnumerable<(RiskLevel Level, RiskKind Kind)> RuleRows(Selection select)
        {
            if (select == Selection.Empty)
            {
                yield return (RiskLevel.High, RiskKind.AllowRuleSelectsEverything);
            }

            if (select.Packages is null)
            {
                yield return (RiskLevel.Medium, RiskKind.AllowRuleWithoutPackages);
            }
        }
    }
}