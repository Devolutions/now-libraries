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
/// <param name="Level">The level of the row, one lower for a grant or an Allow rule whose <c>Select</c> has <c>Elevation: NonElevated</c>.</param>
/// <param name="Kind">The row.</param>
/// <param name="Pointer">The RFC 6901 JSON Pointer to the construct: a grant key, a trusted-source entry, a rule, <c>/Enforcement/AuditMode</c>, or <c>/Metadata</c> for a missing <c>ValidUntil</c>.</param>
public readonly record struct RiskWarning(RiskLevel Level, RiskKind Kind, string Pointer);

/// <summary>Finds the constructs of a policy that the risk guidance of the contract warns about (§risk-guidance).</summary>
public static class RiskGuidance
{
    /// <summary>Returns the warnings of a valid policy.</summary>
    /// <param name="policy">The policy.</param>
    /// <returns>
    /// The warnings in the order of the top-level keys <c>Metadata</c>, <c>Enforcement</c>, <c>TrustedSources</c> and <c>Rules</c>, each list in document order, and for a rule its own rows before its grants.
    /// </returns>
    public static IReadOnlyList<RiskWarning> Evaluate(Policy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);

        List<RiskWarning> warnings = [];

        if (policy.ValidUntil is null)
        {
            warnings.Add(new RiskWarning(RiskLevel.Low, RiskKind.NoValidUntil, "/Metadata"));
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
        bool nonElevated = rule.Select.Elevation == Elevation.NonElevated;

        foreach (RiskKind kind in Readings.RuleRows(rule.Select))
        {
            RiskLevel level = kind == RiskKind.AllowRuleSelectsEverything ? RiskLevel.High : RiskLevel.Medium;
            warnings.Add(new RiskWarning(Lowered(level, nonElevated), kind, rulePointer));
        }

        foreach (OptInPatterns grant in rule.OptIns ?? [])
        {
            if (GrantRow(grant) is { } row)
            {
                warnings.Add(new RiskWarning(Lowered(row.Level, nonElevated), row.Kind, $"{rulePointer}/Grants/{ClosedSet.NameOf(grant.OptIn)}"));
            }
        }
    }

    private static (RiskLevel Level, RiskKind Kind)? GrantRow(OptInPatterns grant) => grant.OptIn switch
    {
        OptIn.PrePostCommands => (RiskLevel.High, RiskKind.GrantPrePostCommands),
        OptIn.InstallerArguments => (RiskLevel.High, RiskKind.GrantInstallerArguments),
        OptIn.SkipHashCheck => (RiskLevel.High, RiskKind.GrantSkipHashCheck),
        OptIn.Interactive => (RiskLevel.High, RiskKind.GrantInteractive),
        OptIn.CustomParameters => Readings.HasAnyPattern(grant)
            ? (RiskLevel.High, RiskKind.GrantCustomParametersAny)
            : (RiskLevel.Medium, RiskKind.GrantCustomParametersPatterns),
        OptIn.CustomInstallLocation => (RiskLevel.Medium, RiskKind.GrantCustomInstallLocation),
        OptIn.KillBeforeOperation => (RiskLevel.Medium, RiskKind.GrantKillBeforeOperation),
        OptIn.UninstallPrevious or OptIn.NoUpgrade => (RiskLevel.Low, RiskKind.GrantUninstallPreviousOrNoUpgrade),
        _ => null,
    };

    private static RiskLevel Lowered(RiskLevel level, bool nonElevated)
        => nonElevated && level > RiskLevel.Low ? level - 1 : level;

    /// <summary>
    /// The readings of §risk-guidance that its text leaves open.
    /// Each rests on the sentence "Each row that a construct matches gives one warning at the row's level."
    /// </summary>
    private static class Readings
    {
        /// <summary>
        /// Whether a <c>CustomParameters</c> grant is the "with the pattern <c>*</c>" row: at least one pattern is made only of <c>*</c>.
        /// "With other patterns" then means none of the patterns is, so such a grant matches the High row only and not the Medium row.
        /// </summary>
        internal static bool HasAnyPattern(OptInPatterns grant) => grant.Patterns.Any(static pattern => pattern.Length > 0 && pattern.All(static c => c == '*'));

        /// <summary>
        /// Whether a rule is checked at all: a disabled rule (<c>Enabled: false</c>) warns like an enabled one, because no row excludes it.
        /// </summary>
        internal static bool RuleWarns(Rule rule) => true;

        /// <summary>
        /// The rows an Allow rule's <c>Select</c> matches: <c>{}</c> is also an Allow rule without <c>Packages</c>, so it matches both rows and gets both warnings.
        /// </summary>
        internal static IEnumerable<RiskKind> RuleRows(Selection select)
        {
            if (select == new Selection(null, null, null, null, null, null, null))
            {
                yield return RiskKind.AllowRuleSelectsEverything;
            }

            if (select.Packages is null)
            {
                yield return RiskKind.AllowRuleWithoutPackages;
            }
        }
    }
}