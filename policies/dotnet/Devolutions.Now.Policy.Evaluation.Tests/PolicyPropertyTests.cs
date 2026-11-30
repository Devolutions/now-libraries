using System.Text;

using CsCheck;

using Xunit;

namespace Devolutions.Now.Policy.Evaluation.Tests;

/// <summary>Properties of the reader and the evaluator over generated policies and requests, mirroring those of the Rust evaluator.</summary>
public sealed class PolicyPropertyTests
{
    private const int Iterations = 5000;

    private static readonly Gen<int> Index = Gen.Int[0, int.MaxValue];

    // oracle: property monotonic
    // oracle: contract policies/CONTRACT.policy.md §monotonicity
    [Fact]
    public void AddingAnAllowRuleNeverDeniesAnAllowedRequest()
        => Gen.Select(PolicyGenerators.Rule(Gen.Const(false)), PolicyGenerators.Policy, Index, PolicyGenerators.Request, PolicyGenerators.Time)
            .Sample(
                (extra, policy, position, request, time) =>
                {
                    (Decision before, Decision after) = WithExtraRule(policy, extra, position, request, time);
                    if (before.Outcome == Outcome.Allow)
                    {
                        Assert.True(after.Outcome == Outcome.Allow, $"before: {before}\nafter: {after}");
                    }
                },
                iter: Iterations);

    // oracle: property monotonic
    // oracle: contract policies/CONTRACT.policy.md §monotonicity
    [Fact]
    public void AddingADenyRuleNeverAllowsADeniedRequest()
        => Gen.Select(PolicyGenerators.Rule(Gen.Const(true)), PolicyGenerators.Policy, Index, PolicyGenerators.Request, PolicyGenerators.Time)
            .Sample(
                (extra, policy, position, request, time) =>
                {
                    (Decision before, Decision after) = WithExtraRule(policy, extra, position, request, time);
                    if (before.Outcome == Outcome.Deny)
                    {
                        Assert.True(after.Outcome == Outcome.Deny, $"before: {before}\nafter: {after}");
                    }
                },
                iter: Iterations);

    // oracle: contract policies/CONTRACT.policy.md §order-independence
    [Fact]
    public void ReorderingListsAndMembersChangesNoDecision()
        => Gen.Select(PolicyGenerators.Policy, Gen.ULong, PolicyGenerators.Request, PolicyGenerators.Time)
            .Sample(
                (policy, seed, request, time) =>
                {
                    Shuffler shuffler = new(seed);
                    GenPolicy reordered = policy.Reordered(shuffler);

                    Decision original = PolicyEvaluator.Evaluate(policy.Parse(), request, time);
                    Decision shuffled = PolicyEvaluator.Evaluate(reordered.Parse(shuffler), request, time);
                    Assert.Equal(Comparable(original), Comparable(shuffled));
                },
                iter: Iterations);

    // oracle: contract policies/CONTRACT.policy.md §errors
    [Fact]
    public void ArbitraryBytesGiveAPolicyOrErrors()
        => Gen.Byte.Array[0, 512].Sample(AssertPolicyOrErrors, iter: Iterations);

    // oracle: contract policies/CONTRACT.policy.md §json
    // A proper prefix of an object written without trailing whitespace is not well-formed.
    [Fact]
    public void TruncatedDocumentsGiveErrors()
        => Gen.Select(PolicyGenerators.Policy, Index).Sample(
            (policy, cut) =>
            {
                byte[] bytes = Encoding.UTF8.GetBytes(policy.ToJson());
                PolicyReadResult result = PolicyReader.Read(bytes.AsSpan(0, cut % bytes.Length));
                Assert.False(result.IsValid);
                Assert.NotEmpty(result.Errors);
            },
            iter: Iterations);

    // oracle: contract policies/CONTRACT.policy.md §errors
    [Fact]
    public void MutatedDocumentsGiveAPolicyOrErrors()
        => Gen.Select(PolicyGenerators.Policy, Gen.Select(Index, Gen.Byte, Gen.Int[0, 2]).Array[1, 7]).Sample(
            (policy, mutations) =>
            {
                List<byte> bytes = [.. Encoding.UTF8.GetBytes(policy.ToJson())];
                foreach ((int position, byte value, int kind) in mutations)
                {
                    switch (kind)
                    {
                        case 0:
                            bytes[position % bytes.Count] = value;
                            break;
                        case 1:
                            bytes.Insert(position % bytes.Count, value);
                            break;
                        default:
                            bytes.RemoveAt(position % bytes.Count);
                            break;
                    }

                    if (bytes.Count == 0)
                    {
                        break;
                    }
                }

                AssertPolicyOrErrors([.. bytes]);
            },
            iter: Iterations);

    // oracle: contract policies/CONTRACT.policy.md §request-input
    // oracle: contract policies/CONTRACT.wire.md §package-request
    // A request that is not well-formed gets an error, and every other one gets a decision, whatever its text.
    // The outcome of a decision follows the check and the audit flag.
    [Fact]
    public void RequestsWithArbitraryTextAreDecidedOrRejected()
        => Gen.Select(PolicyGenerators.Policy, PolicyGenerators.ArbitraryRequest, PolicyGenerators.Time).Sample(
            (policy, request, time) =>
            {
                Policy parsed = policy.Parse();
                if (!IsWellFormed(request))
                {
                    Assert.Throws<BadRequestException>(() => PolicyEvaluator.Evaluate(parsed, request, time));
                    return;
                }

                Decision decision = PolicyEvaluator.Evaluate(parsed, request, time);
                bool allowed = decision.Check == Check.AllowRules || decision.Audited;
                Assert.Equal(allowed, decision.Outcome == Outcome.Allow);
            },
            iter: Iterations);

    /// <summary>Evaluates <paramref name="request"/> against <paramref name="policy"/> and against it with <paramref name="extra"/> inserted at a position under an unused id.</summary>
    private static (Decision Before, Decision After) WithExtraRule(GenPolicy policy, GenRule extra, int position, PackageRequest request, Timestamp time)
    {
        Decision before = PolicyEvaluator.Evaluate(policy.Parse(), request, time);

        List<GenRule> rules = [.. policy.Rules];
        rules.Insert(position % (rules.Count + 1), extra with { Id = "extra" });
        Decision after = PolicyEvaluator.Evaluate((policy with { Rules = [.. rules] }).Parse(), request, time);
        return (before, after);
    }

    /// <summary>A decision as text with its rules sorted, since reordering may change only the order in which a decision names rules.</summary>
    private static string Comparable(Decision decision)
        => $"{decision.Outcome} {decision.Check} audited={decision.Audited} optIns=[{string.Join(',', decision.OptIns)}] rules=["
            + string.Join(',', decision.Rules.OrderBy(rule => rule.Id, StringComparer.Ordinal).Select(rule => $"{rule.Id}:{rule.Reason}"))
            + "]";

    private static void AssertPolicyOrErrors(byte[] bytes)
    {
        PolicyReadResult result = PolicyReader.Read(bytes);
        Assert.True(result.IsValid || result.Errors.Count > 0);
    }

    /// <summary>Whether <paramref name="request"/> is well-formed under the wire contract's tables, written without the library's own check.</summary>
    private static bool IsWellFormed(PackageRequest request)
    {
        const string PackageIdPunctuation = "._+@/:[],#$%{}-";
        static bool Within(string? text, int maxBytes) => Utf8Length(text) is { } bytes && bytes >= 1 && bytes <= maxBytes;
        static bool IdCharacter(char c) => c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') || PackageIdPunctuation.Contains(c);
        static bool List(IReadOnlyList<string>? values, int maxCount, int maxBytes)
            => values is { Count: >= 1 } && values.Count <= maxCount && values.All(value => Within(value, maxBytes));

        RequestOptIns optIns = request.OptIns ?? new RequestOptIns();
        return !(request.Scope == Scope.Machine && request.Elevation == Elevation.NonElevated)
            && Within(request.Source.Name, 128)
            && Within(request.Package.Id, 256)
            && request.Package.Id.All(IdCharacter)
            && (request.Package.Version is null || Within(request.Package.Version, 128))
            && (optIns.CustomInstallLocation is null || Within(optIns.CustomInstallLocation.Path, 2048))
            && (optIns.CustomParameters is null || List(optIns.CustomParameters.Values, 64, 512))
            && (optIns.InstallerArguments is null || Within(optIns.InstallerArguments.Arguments, 2048))
            && (optIns.PrePostCommands is null
                || ((optIns.PrePostCommands.Pre is not null || optIns.PrePostCommands.Post is not null)
                    && (optIns.PrePostCommands.Pre is null || Within(optIns.PrePostCommands.Pre, 2048))
                    && (optIns.PrePostCommands.Post is null || Within(optIns.PrePostCommands.Post, 2048))))
            && (optIns.KillBeforeOperation is null
                || (List(optIns.KillBeforeOperation.Processes, 64, 128)
                    && optIns.KillBeforeOperation.Processes.All(name => !name.Contains('*') && !name.Contains('?'))));
    }

    /// <summary>Returns the length of <paramref name="text"/> in UTF-8, or null when it has no UTF-8 encoding because of an unpaired surrogate.</summary>
    private static int? Utf8Length(string? text)
    {
        try
        {
            return text is null ? null : new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetByteCount(text);
        }
        catch (EncoderFallbackException)
        {
            return null;
        }
    }
}