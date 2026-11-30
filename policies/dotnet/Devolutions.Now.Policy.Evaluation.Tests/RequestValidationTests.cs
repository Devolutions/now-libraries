using System.Text;

using Xunit;

namespace Devolutions.Now.Policy.Evaluation.Tests;

public sealed class RequestValidationTests
{
    private const string EmptyPolicy = """
        {"PolicyFormatVersion": "2.0.0", "Metadata": {"Id": "p", "Publisher": "x", "Revision": 1, "PublishedAt": "2026-01-01T00:00:00Z"},
         "TrustedSources": [{"Manager": "Winget", "AnySource": true}], "Rules": [{"Id": "all", "Decision": "Allow", "Select": {}}]}
        """;

    // A lone surrogate is a UTF-16 unit that no UTF-8 encoding has, so no JSON request body can carry it.
    private const string LoneHighSurrogate = "a\uD800b";
    private const string LoneLowSurrogate = "a\uDC00b";

    public static TheoryData<PackageRequest> NotWellFormed => new()
    {
        // Operation outside the enum
        { Valid() with { Operation = (Operation)99 } },
        // Manager outside the enum
        { Valid() with { Manager = (Manager)99 } },
        // Elevation outside the enum
        { Valid() with { Elevation = (Elevation)99 } },
        // Scope outside the enum
        { Valid() with { Scope = (Scope)99 } },
        // Architecture outside the enum
        { WithPackage(Valid().Package with { Architecture = (Architecture)99 }) },
        // Scope Machine with NonElevated
        { Valid() with { Scope = Scope.Machine, Elevation = Elevation.NonElevated } },
        // Source null
        { Valid() with { Source = null! } },
        // Source.Name null
        { Valid() with { Source = new RequestSource(null!) } },
        // Source.Name empty
        { Valid() with { Source = new RequestSource(string.Empty) } },
        // Source.Name 129 bytes
        { Valid() with { Source = new RequestSource(new string('a', 129)) } },
        // Source.Name 129 bytes in 43 characters
        { Valid() with { Source = new RequestSource(new string('€', 43)) } },
        // Source.Name 132 bytes in 33 surrogate pairs
        { Valid() with { Source = new RequestSource(string.Concat(Enumerable.Repeat("\U0001F600", 33))) } },
        // Source.Name with an unpaired high surrogate
        { Valid() with { Source = new RequestSource(LoneHighSurrogate) } },
        // Source.Name with an unpaired low surrogate
        { Valid() with { Source = new RequestSource(LoneLowSurrogate) } },
        // Package null
        { Valid() with { Package = null! } },
        // Package.Id null
        { WithPackage(new RequestPackage(null!)) },
        // Package.Id empty
        { WithPackage(new RequestPackage(string.Empty)) },
        // Package.Id 257 characters
        { WithPackage(new RequestPackage(new string('a', 257))) },
        // Package.Id with a space
        { WithPackage(new RequestPackage("Contoso Tool")) },
        // Package.Id with a letter outside ASCII
        { WithPackage(new RequestPackage("Contoso.Töol")) },
        // Package.Id with a character outside its set
        { WithPackage(new RequestPackage("Contoso*")) },
        // Package.Id with a tilde
        { WithPackage(new RequestPackage("Contoso~Tool")) },
        // Package.Id with a backslash
        { WithPackage(new RequestPackage("Contoso\\Tool")) },
        // Package.Id with a double quote
        { WithPackage(new RequestPackage("Contoso\"Tool")) },
        // Package.Id with an ampersand
        { WithPackage(new RequestPackage("Contoso&Tool")) },
        // Package.Id with an equals sign
        { WithPackage(new RequestPackage("Contoso=Tool")) },
        // Package.Id with parentheses
        { WithPackage(new RequestPackage("Contoso(Tool)")) },
        // Package.Id with a line feed
        { WithPackage(new RequestPackage("Contoso\nTool")) },
        // Package.Version empty
        { WithPackage(new RequestPackage("A", string.Empty)) },
        // Package.Version 129 bytes
        { WithPackage(new RequestPackage("A", new string('1', 129))) },
        // Package.Version with an unpaired surrogate
        { WithPackage(new RequestPackage("A", LoneHighSurrogate)) },
        // Path empty
        { WithOptIns(new RequestOptIns { CustomInstallLocation = new CustomInstallLocation(string.Empty) }) },
        // Path 2049 bytes
        { WithOptIns(new RequestOptIns { CustomInstallLocation = new CustomInstallLocation(new string('a', 2049)) }) },
        // Path with an unpaired surrogate
        { WithOptIns(new RequestOptIns { CustomInstallLocation = new CustomInstallLocation(LoneLowSurrogate) }) },
        // Values null
        { WithOptIns(new RequestOptIns { CustomParameters = new CustomParameters(null!) }) },
        // Values empty
        { WithOptIns(new RequestOptIns { CustomParameters = new CustomParameters([]) }) },
        // Values 65 entries
        { WithOptIns(new RequestOptIns { CustomParameters = new CustomParameters([.. Enumerable.Repeat("--x", 65)]) }) },
        // Values with a null entry
        { WithOptIns(new RequestOptIns { CustomParameters = new CustomParameters(["--x", null!]) }) },
        // Values with an empty entry
        { WithOptIns(new RequestOptIns { CustomParameters = new CustomParameters(["--x", string.Empty]) }) },
        // Values with a 513 byte entry
        { WithOptIns(new RequestOptIns { CustomParameters = new CustomParameters([new string('a', 513)]) }) },
        // Values with an unpaired surrogate
        { WithOptIns(new RequestOptIns { CustomParameters = new CustomParameters([LoneHighSurrogate]) }) },
        // Arguments null
        { WithOptIns(new RequestOptIns { InstallerArguments = new InstallerArguments(null!, InstallerArgumentsMode.Append) }) },
        // Arguments empty
        { WithOptIns(new RequestOptIns { InstallerArguments = new InstallerArguments(string.Empty, InstallerArgumentsMode.Append) }) },
        // Arguments 2049 bytes
        { WithOptIns(new RequestOptIns { InstallerArguments = new InstallerArguments(new string('a', 2049), InstallerArgumentsMode.Replace) }) },
        // Mode outside the enum
        { WithOptIns(new RequestOptIns { InstallerArguments = new InstallerArguments("/quiet", (InstallerArgumentsMode)99) }) },
        // PrePostCommands with neither Pre nor Post
        { WithOptIns(new RequestOptIns { PrePostCommands = new PrePostCommands() }) },
        // Pre empty
        { WithOptIns(new RequestOptIns { PrePostCommands = new PrePostCommands(string.Empty, "x") }) },
        // Post 2049 bytes
        { WithOptIns(new RequestOptIns { PrePostCommands = new PrePostCommands("x", new string('a', 2049)) }) },
        // Processes null
        { WithOptIns(new RequestOptIns { KillBeforeOperation = new KillBeforeOperation(null!) }) },
        // Processes empty
        { WithOptIns(new RequestOptIns { KillBeforeOperation = new KillBeforeOperation([]) }) },
        // Processes 65 entries
        { WithOptIns(new RequestOptIns { KillBeforeOperation = new KillBeforeOperation([.. Enumerable.Repeat("a.exe", 65)]) }) },
        // Processes with an empty entry
        { WithOptIns(new RequestOptIns { KillBeforeOperation = new KillBeforeOperation([string.Empty]) }) },
        // Processes with a 129 byte entry
        { WithOptIns(new RequestOptIns { KillBeforeOperation = new KillBeforeOperation([new string('a', 129)]) }) },
        // Processes with `*`
        { WithOptIns(new RequestOptIns { KillBeforeOperation = new KillBeforeOperation(["a*.exe"]) }) },
        // Processes with `?`
        { WithOptIns(new RequestOptIns { KillBeforeOperation = new KillBeforeOperation(["a?.exe"]) }) },
    };

    public static TheoryData<PackageRequest> WellFormed => new()
    {
        // minimal
        { Valid() },
        // Source.Name 128 bytes
        { Valid() with { Source = new RequestSource(new string('a', 128)) } },
        // Source.Name 128 bytes in 42 euro signs and 2 letters
        { Valid() with { Source = new RequestSource(new string('€', 42) + "ab") } },
        // Source.Name with a surrogate pair
        { Valid() with { Source = new RequestSource("a😀b") } },
        // Source.Name 128 bytes in 32 surrogate pairs
        { Valid() with { Source = new RequestSource(string.Concat(Enumerable.Repeat("\U0001F600", 32))) } },
        // Source.Name 128 bytes in 64 U+07FF
        { Valid() with { Source = new RequestSource(new string('߿', 64)) } },
        // Package.Id 256 characters of every punctuation mark
        { WithPackage(new RequestPackage(new string('a', 241) + ".+_@/:[],#$%{}-")) },
        // Package.Version 128 bytes
        { WithPackage(new RequestPackage("A", new string('1', 128))) },
        // Scope Machine with Elevated
        { Valid() with { Scope = Scope.Machine, Elevation = Elevation.Elevated } },
        // Scope User with NonElevated
        { Valid() with { Scope = Scope.User } },
        // Path 2048 bytes
        { WithOptIns(new RequestOptIns { CustomInstallLocation = new CustomInstallLocation(new string('a', 2048)) }) },
        // Values 64 entries of 512 bytes
        { WithOptIns(new RequestOptIns { CustomParameters = new CustomParameters([.. Enumerable.Repeat(new string('a', 512), 64)]) }) },
        // Pre alone
        { WithOptIns(new RequestOptIns { PrePostCommands = new PrePostCommands("x") }) },
        // Post alone
        { WithOptIns(new RequestOptIns { PrePostCommands = new PrePostCommands(null, "x") }) },
        // Processes 64 entries of 128 bytes
        { WithOptIns(new RequestOptIns { KillBeforeOperation = new KillBeforeOperation([.. Enumerable.Repeat(new string('a', 128), 64)]) }) },
        // every opt-in
        { WithOptIns(new RequestOptIns { Interactive = true, SkipHashCheck = true, UninstallPrevious = true, NoUpgrade = true, InstallerArguments = new InstallerArguments("/quiet", InstallerArgumentsMode.Append) }) },
    };

    // oracle: contract CONTRACT.wire.md §package-request, §opt-ins and §values: lengths count UTF-8 bytes, and a value outside its domain is BadRequest; CONTRACT.policy.md §request-input: such a request gets no decision.
    [Theory]
    [MemberData(nameof(NotWellFormed))]
    public void RequestThatIsNotWellFormedGetsNoDecision(PackageRequest request)
    {
        Policy policy = ReadPolicy();
        Assert.True(Timestamp.TryParse("2026-06-01T00:00:00Z", out Timestamp time));

        Assert.False(PolicyEvaluator.IsWellFormed(request));
        Assert.Throws<BadRequestException>(() => PolicyEvaluator.Evaluate(policy, request, time));
    }

    // oracle: contract CONTRACT.wire.md §package-request and §opt-ins: the largest and smallest values of each member are well-formed, and a request that is well-formed gets a decision.
    [Theory]
    [MemberData(nameof(WellFormed))]
    public void RequestThatIsWellFormedGetsADecision(PackageRequest request)
    {
        Policy policy = ReadPolicy();
        Assert.True(Timestamp.TryParse("2026-06-01T00:00:00Z", out Timestamp time));

        Assert.True(PolicyEvaluator.IsWellFormed(request));
        Assert.NotNull(PolicyEvaluator.Evaluate(policy, request, time));
    }

    // oracle: contract CONTRACT.policy.md §request-input: the form of the report is implementation-defined; this package reports an ArgumentException that names the defect.
    [Fact]
    public void BadRequestExceptionIsAnArgumentExceptionThatNamesTheDefect()
    {
        Policy policy = ReadPolicy();
        Assert.True(Timestamp.TryParse("2026-06-01T00:00:00Z", out Timestamp time));
        PackageRequest request = Valid() with { Source = new RequestSource(LoneHighSurrogate) };

        BadRequestException exception = Assert.Throws<BadRequestException>(() => PolicyEvaluator.Evaluate(policy, request, time));

        Assert.IsAssignableFrom<ArgumentException>(exception);
        Assert.Contains("Source.Name is not valid Unicode", exception.Message, StringComparison.Ordinal);
    }

    // oracle: contract CONTRACT.policy.md §request-input: the evaluator's input is a package request, so no request at all is not one.
    [Fact]
    public void NullRequestIsNotWellFormed()
    {
        Assert.False(PolicyEvaluator.IsWellFormed(null));
        Assert.Throws<BadRequestException>(() => PolicyEvaluator.Evaluate(ReadPolicy(), null!, default));
    }

    private static PackageRequest Valid()
        => new(Operation.Install, Manager.Winget, new RequestSource("winget"), new RequestPackage("Contoso.Tool", "1.2.3"), null, Elevation.NonElevated);

    private static PackageRequest WithPackage(RequestPackage package) => Valid() with { Package = package };

    private static PackageRequest WithOptIns(RequestOptIns optIns) => Valid() with { OptIns = optIns };

    private static Policy ReadPolicy()
    {
        PolicyReadResult result = PolicyReader.Read(Encoding.UTF8.GetBytes(EmptyPolicy));
        Assert.True(result.IsValid);
        return result.Policy;
    }
}