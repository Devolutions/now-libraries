using Xunit;

namespace Devolutions.Now.Policy.Evaluation.Tests;

public sealed class ValueEqualityTests
{
    private static Decision DecisionWith(DecisionRule[] rules, OptIn[] optIns, Outcome outcome = Outcome.Allow, Check check = Check.AllowRules, bool audited = false)
        => new(outcome, check, rules, optIns, audited);

    // oracle: contract policies/CONTRACT.policy.md §agreement; two decisions with the same members are equal, and their lists are compared by entry because they are separate instances.
    [Fact]
    public void DecisionsWithTheSameMembersAreEqual()
    {
        Decision a = DecisionWith([new("r1"), new("r2", "why")], [OptIn.Interactive, OptIn.NoUpgrade]);
        Decision b = DecisionWith([new("r1"), new("r2", "why")], [OptIn.Interactive, OptIn.NoUpgrade]);

        Assert.True(a.Equals(b));
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    // oracle: contract policies/CONTRACT.policy.md §agreement; each member is part of a decision's identity.
    [Fact]
    public void DecisionsDifferingInAnyMemberAreNotEqual()
    {
        Decision decision = DecisionWith([new("r1")], [OptIn.Interactive]);

        Assert.NotEqual(decision, DecisionWith([new("r1")], [OptIn.Interactive], outcome: Outcome.Deny));
        Assert.NotEqual(decision, DecisionWith([new("r1")], [OptIn.Interactive], check: Check.DefaultDeny));
        Assert.NotEqual(decision, DecisionWith([new("r1")], [OptIn.Interactive], audited: true));
        Assert.NotEqual(decision, DecisionWith([new("r2")], [OptIn.Interactive]));
        Assert.NotEqual(decision, DecisionWith([new("r1", "reason")], [OptIn.Interactive]));
        Assert.NotEqual(decision, DecisionWith([new("r1"), new("r2")], [OptIn.Interactive]));
        Assert.NotEqual(decision, DecisionWith([new("r1")], [OptIn.NoUpgrade]));
        Assert.NotEqual(decision, DecisionWith([new("r1")], []));
        Assert.False(decision.Equals(null));
    }

    // oracle: contract policies/CONTRACT.policy.md §decision; the order of the rules and of the opt-ins is part of its value.
    [Fact]
    public void DecisionListsAreOrdered()
    {
        Assert.NotEqual(
            DecisionWith([new("a"), new("b")], [OptIn.Interactive, OptIn.NoUpgrade]),
            DecisionWith([new("b"), new("a")], [OptIn.Interactive, OptIn.NoUpgrade]));
        Assert.NotEqual(
            DecisionWith([new("a")], [OptIn.Interactive, OptIn.NoUpgrade]),
            DecisionWith([new("a")], [OptIn.NoUpgrade, OptIn.Interactive]));
    }

    // oracle: contract policies/CONTRACT.wire.md §equal-requests; two lists are equal when they have equal entries in the same order.
    [Fact]
    public void CustomParametersWithTheSameValuesAreEqual()
    {
        var a = new CustomParameters(["/qn", "/norestart"]);
        var b = new CustomParameters(["/qn", "/norestart"]);

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, new CustomParameters(["/norestart", "/qn"]));
        Assert.NotEqual(a, new CustomParameters(["/qn"]));
        Assert.False(a.Equals(null));
    }

    // oracle: contract policies/CONTRACT.wire.md §equal-requests; two lists are equal when they have equal entries in the same order.
    [Fact]
    public void KillBeforeOperationWithTheSameProcessesIsEqual()
    {
        var a = new KillBeforeOperation(["a.exe", "b.exe"]);
        var b = new KillBeforeOperation(["a.exe", "b.exe"]);

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, new KillBeforeOperation(["b.exe", "a.exe"]));
        Assert.NotEqual(a, new KillBeforeOperation(["a.exe"]));
        Assert.False(a.Equals(null));
    }

    // oracle: contract policies/CONTRACT.wire.md §equal-requests; a request is equal to another with the same members, those with lists included.
    [Fact]
    public void RequestsWithTheSameListMembersAreEqual()
    {
        static PackageRequest Build() => RequestFixtures.WingetInstall(new RequestOptIns
        {
            CustomParameters = new CustomParameters(["/qn"]),
            KillBeforeOperation = new KillBeforeOperation(["a.exe"]),
        });

        Assert.Equal(Build().OptIns, Build().OptIns);
        Assert.Equal(Build().OptIns!.GetHashCode(), Build().OptIns!.GetHashCode());
        Assert.Equal(Build(), Build());
    }
}