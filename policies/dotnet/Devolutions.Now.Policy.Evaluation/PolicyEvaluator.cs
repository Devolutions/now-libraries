using System.Text;

namespace Devolutions.Now.Policy.Evaluation;

/// <summary>A rule a decision names, with its <c>Reason</c> when it has one (§decision).</summary>
/// <param name="Id">The rule id.</param>
/// <param name="Reason">The rule's <c>Reason</c>, or null when it has none.</param>
public sealed record DecisionRule(string Id, string? Reason = null);

/// <summary>The result of evaluating one well-formed request against a policy at an evaluation time (§decision).</summary>
/// <remarks>
/// Evaluating a well-formed request always gives a decision, an unreadable request's included.
/// An error is a result that is not a decision (§error).
/// </remarks>
/// <param name="Outcome">Whether the policy lets the broker run the request; an allowed request may still not run, because the broker may be unable to run it.</param>
/// <param name="Check">The check that produced the decision.</param>
/// <param name="Rules">The rules the decision names, in the order of the policy's <c>Rules</c>.</param>
/// <param name="OptIns">The opt-ins the decision names, in the order of <see cref="OptIn"/>.</param>
/// <param name="Audited">Whether audit mode let a denied request run.</param>
public sealed record Decision(
    Outcome Outcome,
    Check Check,
    IReadOnlyList<DecisionRule> Rules,
    IReadOnlyList<OptIn> OptIns,
    bool Audited)
{
    /// <summary>Returns whether <paramref name="other"/> has the same members, its lists compared by their entries.</summary>
    public bool Equals(Decision? other)
        => other is not null
            && Outcome == other.Outcome
            && Check == other.Check
            && Audited == other.Audited
            && ListEquality.Equal(Rules, other.Rules)
            && ListEquality.Equal(OptIns, other.OptIns);

    public override int GetHashCode()
        => HashCode.Combine(Outcome, Check, Audited, ListEquality.Hash(Rules), ListEquality.Hash(OptIns));
}

/// <summary>Evaluates requests against policies (§evaluation).</summary>
public static class PolicyEvaluator
{
    /// <summary>Returns whether <paramref name="request"/> is well-formed under the wire contract (CONTRACT.wire.md §package-request and §opt-ins).</summary>
    /// <param name="request">The request to check.</param>
    /// <returns>True when <see cref="Evaluate"/> gives a decision for it, and false when it throws <see cref="BadRequestException"/>.</returns>
    public static bool IsWellFormed(PackageRequest? request) => RequestValidation.FindDefect(request) is null;

    /// <summary>Evaluates <paramref name="request"/> against <paramref name="policy"/> at the evaluation time <paramref name="time"/>.</summary>
    /// <remarks>
    /// A request that is not well-formed gets no decision (§request-input), whatever the policy says.
    /// An unreadable request is well-formed and gets a <c>Deny</c> decision with the check <c>UnreadableRequest</c>.
    /// </remarks>
    /// <param name="policy">The policy that decides.</param>
    /// <param name="request">The request to decide.</param>
    /// <param name="time">The evaluation time.</param>
    /// <returns>The decision.</returns>
    /// <exception cref="BadRequestException">The request is not well-formed.</exception>
    public static Decision Evaluate(Policy policy, PackageRequest request, Timestamp time)
    {
        ArgumentNullException.ThrowIfNull(policy);

        if (RequestValidation.FindDefect(request) is { } defect)
        {
            throw new BadRequestException(defect);
        }

        ReadRequest? read = RequestReader.Read(request);
        if (read is null)
        {
            return Decide(policy, Check.UnreadableRequest, [], []);
        }

        bool inForce = !(policy.ValidFrom is { } validFrom && time < validFrom)
            && !(policy.ValidUntil is { } validUntil && validUntil < time);
        if (!inForce)
        {
            return Decide(policy, Check.ValidityWindow, [], []);
        }

        if (read.InstallLocation.Fails)
        {
            return Decide(policy, Check.InstallLocation, [], []);
        }

        if (read.MissingVersion)
        {
            return Decide(policy, Check.MissingVersion, [], []);
        }

        bool installs = read.Operation is Operation.Install or Operation.Update;
        bool trusted = policy.TrustedSources.Any(selector => SelectorMatches(selector, read) == Match.Yes);
        if (installs && !trusted)
        {
            return Decide(policy, Check.UntrustedSource, [], []);
        }

        List<Rule> denyingRules = [];
        HashSet<OptIn> deniedOptIns = [];
        foreach (Rule rule in policy.Rules.Where(static rule => rule.Decision == Outcome.Deny))
        {
            if (!IsApplicable(rule, read))
            {
                continue;
            }

            if (rule.OptIns is null)
            {
                denyingRules.Add(rule);
                continue;
            }

            bool denies = false;
            foreach (OptInPatterns forbid in rule.OptIns)
            {
                if (read.OptIns.Contains(forbid.OptIn) && CoversRequest(forbid, read))
                {
                    deniedOptIns.Add(forbid.OptIn);
                    denies = true;
                }
            }

            if (denies)
            {
                denyingRules.Add(rule);
            }
        }

        if (denyingRules.Count > 0)
        {
            return Decide(policy, Check.DenyRule, denyingRules, deniedOptIns);
        }

        List<Rule> applicableAllowRules = [.. policy.Rules.Where(rule => rule.Decision == Outcome.Allow && IsApplicable(rule, read))];
        if (applicableAllowRules.Count == 0)
        {
            return Decide(policy, Check.DefaultDeny, [], read.OptIns);
        }

        HashSet<OptIn> ungranted = [.. read.OptIns.Where(optIn => !IsGranted(optIn, applicableAllowRules, read))];
        return ungranted.Count > 0
            ? Decide(policy, Check.UngrantedOptIn, applicableAllowRules, ungranted)
            : Decide(policy, Check.AllowRules, applicableAllowRules, []);
    }

    /// <summary>Builds the decision a check produces, naming <paramref name="rules"/> in policy order and <paramref name="optIns"/> in opt-in order.</summary>
    private static Decision Decide(Policy policy, Check check, IReadOnlyCollection<Rule> rules, IEnumerable<OptIn> optIns)
    {
        // Rules come in policy order already, and the opt-ins are put in the order of the opt-in table.
        HashSet<OptIn> named = [.. optIns];
        bool audited = policy.AuditMode && check is Check.UntrustedSource or Check.DenyRule or Check.UngrantedOptIn or Check.DefaultDeny;
        Outcome outcome = check == Check.AllowRules || audited ? Outcome.Allow : Outcome.Deny;
        return new Decision(
            outcome,
            check,
            [.. rules.Select(static rule => new DecisionRule(rule.Id, rule.Reason))],
            [.. Enum.GetValues<OptIn>().Where(named.Contains)],
            audited);
    }

    private static Match FromBool(bool holds) => holds ? Match.Yes : Match.No;

    /// <summary>Combines entries of which one matching suffices: list conditions and <c>Except</c> lists (§applicability).</summary>
    private static Match Any(IEnumerable<Match> entries)
    {
        Match result = Match.No;
        foreach (Match entry in entries)
        {
            if (entry == Match.Yes)
            {
                return Match.Yes;
            }

            if (entry == Match.Unknown)
            {
                result = Match.Unknown;
            }
        }

        return result;
    }

    /// <summary>Combines conditions that must all hold: the conditions of a selection (§applicability).</summary>
    private static Match All(IEnumerable<Match> conditions)
    {
        Match result = Match.Yes;
        foreach (Match condition in conditions)
        {
            if (condition == Match.No)
            {
                return Match.No;
            }

            if (condition == Match.Unknown)
            {
                result = Match.Unknown;
            }
        }

        return result;
    }

    private static bool IsApplicable(Rule rule, ReadRequest request)
    {
        if (!rule.Enabled)
        {
            return false;
        }

        Match select = SelectionMatches(rule.Select, request);
        Match except = Any(rule.Except.Select(selection => SelectionMatches(selection, request)));

        return rule.Decision == Outcome.Allow
            ? select == Match.Yes && except == Match.No
            : select != Match.No && except != Match.Yes;
    }

    private static Match SelectionMatches(Selection selection, ReadRequest request)
    {
        List<Match> conditions = [];

        if (selection.Operations is { } operations)
        {
            conditions.Add(FromBool(operations.Contains(request.Operation)));
        }

        if (selection.Sources is { } sources)
        {
            conditions.Add(Any(sources.Select(selector => SelectorMatches(selector, request))));
        }

        if (selection.Packages is { } packages)
        {
            conditions.Add(PackagesMatch(packages, request));
        }

        if (selection.Version is { } version)
        {
            conditions.Add(VersionMatches(version, request));
        }

        if (selection.Scopes is { } scopes)
        {
            conditions.Add(request.Scope is { } scope ? FromBool(scopes.Contains(scope)) : Match.Unknown);
        }

        if (selection.Architectures is { } architectures)
        {
            conditions.Add(request.Architecture is { } architecture ? FromBool(architectures.Contains(architecture)) : Match.Unknown);
        }

        if (selection.Elevation is { } elevation)
        {
            conditions.Add(FromBool(elevation == request.Elevation));
        }

        return All(conditions);
    }

    /// <summary>Matches a source selector against a request (§source-selector).</summary>
    private static Match SelectorMatches(SourceSelector selector, ReadRequest request)
    {
        if (selector.Manager != request.Manager)
        {
            return Match.No;
        }

        if (selector.Source is not { } name)
        {
            return Match.Yes;
        }

        if (request.Source is not { } source)
        {
            return Match.Unknown;
        }

        // A Scoop manifest source compares with exact characters, and a name that differs only in case is unknown.
        if (request.ManifestSource)
        {
            if (string.Equals(name, source, StringComparison.Ordinal))
            {
                return Match.Yes;
            }

            return Text.EqualsIgnoreCase(name, source) ? Match.Unknown : Match.No;
        }

        return FromBool(Text.EqualsIgnoreCase(name, source));
    }

    /// <summary>Matches <c>Packages</c> patterns against the request's package names (§package-identity).</summary>
    private static Match PackagesMatch(IReadOnlyList<string> patterns, ReadRequest request)
    {
        // No canonical form changes a character across a `*`, so the whole pattern canonicalizes like its segments between stars.
        string[] canonical = [.. patterns.Select(pattern => RequestReader.Canonicalize(request.CanonicalForm, CollapseStars(pattern)))];

        bool allMatch = true;
        bool noneMatch = true;
        foreach (string name in request.PackageNames)
        {
            Match nameMatch;
            if (canonical.Any(pattern => Text.PatternMatchesExact(pattern, name)))
            {
                nameMatch = Match.Yes;
            }
            else if (canonical.Any(pattern => Text.PatternMatchesIgnoreCase(pattern, name)))
            {
                nameMatch = Match.Unknown;
            }
            else
            {
                nameMatch = Match.No;
            }

            allMatch &= nameMatch == Match.Yes;
            noneMatch &= nameMatch == Match.No;
        }

        if (allMatch)
        {
            return Match.Yes;
        }

        return noneMatch ? Match.No : Match.Unknown;
    }

    /// <summary>Returns <paramref name="pattern"/> with each run of <c>*</c> replaced by one, which matches the same values; a pattern with no run is returned as it is.</summary>
    private static string CollapseStars(string pattern)
    {
        if (!pattern.Contains("**", StringComparison.Ordinal))
        {
            return pattern;
        }

        StringBuilder collapsed = new();
        foreach (char c in pattern)
        {
            if (c != '*' || collapsed.Length == 0 || collapsed[^1] != '*')
            {
                collapsed.Append(c);
            }
        }

        return collapsed.ToString();
    }

    /// <summary>Matches a version condition against the request's version (§version-condition).</summary>
    private static Match VersionMatches(VersionCondition condition, ReadRequest request)
    {
        if (request.Version is not { } text || !PolicyVersion.TryParse(text, out PolicyVersion? version))
        {
            return Match.Unknown;
        }

        bool isPrerelease = version.HasPrerelease && request.Manager != Manager.Winget;

        return FromBool(
            (condition.Minimum is null || condition.Minimum.CompareTo(version) <= 0)
            && (condition.Maximum is null || version.CompareTo(condition.Maximum) <= 0)
            && !(condition.ExcludePrerelease && isPrerelease));
    }

    /// <summary>Returns whether a request that uses the opt-in of <paramref name="patterns"/> is covered by a forbid of it (§grants).</summary>
    private static bool CoversRequest(OptInPatterns patterns, ReadRequest request) => patterns.OptIn switch
    {
        OptIn.CustomParameters => request.CustomParameters.Any(parameter => CoversValue(patterns, parameter)),
        OptIn.CustomInstallLocation => request.InstallLocation.Normalized is { } location && CoversValue(patterns, location),
        _ => true,
    };

    /// <summary>Returns whether <paramref name="optIn"/>, which the request uses, is granted by the applicable Allow rules (§opt-in-evaluation).</summary>
    private static bool IsGranted(OptIn optIn, IReadOnlyList<Rule> applicableAllowRules, ReadRequest request)
    {
        OptInPatterns[] grants =
        [
            .. applicableAllowRules
                .Where(static rule => rule.OptIns is not null)
                .SelectMany(static rule => rule.OptIns!)
                .Where(grant => grant.OptIn == optIn),
        ];

        bool Covered(string value) => grants.Any(grant => CoversValue(grant, value));

        return optIn switch
        {
            OptIn.CustomParameters => request.CustomParameters.All(Covered),
            OptIn.CustomInstallLocation => request.InstallLocation.Normalized is { } location && Covered(location),
            _ => grants.Length > 0,
        };
    }

    /// <summary>Returns whether <paramref name="value"/> matches one of the <c>Patterns</c> and none of the <c>Except</c> patterns, ignoring case.</summary>
    private static bool CoversValue(OptInPatterns patterns, string value)
        => patterns.Patterns.Any(pattern => Text.PatternMatchesIgnoreCase(pattern, value))
            && !patterns.Except.Any(pattern => Text.PatternMatchesIgnoreCase(pattern, value));

    /// <summary>Whether a condition, a selection or an <c>Except</c> list matches (§applicability).</summary>
    private enum Match
    {
        Yes,
        No,
        Unknown,
    }
}