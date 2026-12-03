namespace Devolutions.Now.Policy.Evaluation;

/// <summary>A request to install, update or uninstall one package through one manager (§request-input).</summary>
/// <remarks>
/// It mirrors the package request of <c>CONTRACT.wire.md</c> §package-request without its <c>RequestId</c>.
/// The types allow requests that the wire contract rejects as <c>BadRequest</c>: a member outside its lengths, a <c>Package.Id</c> outside its character set, <c>PrePostCommands</c> with neither <c>Pre</c> nor <c>Post</c>, a <c>*</c> or <c>?</c> in <c>Processes</c>, an enum value that is not a defined member, a null where a value is required, a string that is not valid Unicode, and <c>Scope</c> <c>Machine</c> with <c>Elevation</c> <c>NonElevated</c>.
/// <see cref="PolicyEvaluator.Evaluate"/> throws <see cref="BadRequestException"/> for such a request, whatever the policy says.
/// </remarks>
/// <param name="Operation">What the request asks to do with the package.</param>
/// <param name="Manager">The package manager the request goes through.</param>
/// <param name="Source">The source of the package.</param>
/// <param name="Package">The package the request names.</param>
/// <param name="Scope">The scope the request names, or null to leave it to the manager's reading.</param>
/// <param name="Elevation">Whether the request asks to run with administrator rights.</param>
/// <param name="OptIns">The opt-ins the request asks for, or null for none.</param>
public sealed record PackageRequest(
    Operation Operation,
    Manager Manager,
    RequestSource Source,
    RequestPackage Package,
    Scope? Scope,
    Elevation Elevation,
    RequestOptIns? OptIns = null);

/// <summary>The source of the package.</summary>
/// <param name="Name">A name of 1 to 128 bytes in UTF-8.</param>
public sealed record RequestSource(string Name);

/// <summary>The package a request names.</summary>
/// <param name="Id">A string of 1 to 256 ASCII letters, digits and <c>.</c>, <c>_</c>, <c>+</c>, <c>@</c>, <c>/</c>, <c>:</c>, <c>[</c>, <c>]</c>, <c>,</c>, <c>#</c>, <c>$</c>, <c>%</c>, <c>{</c>, <c>}</c> and <c>-</c>.</param>
/// <param name="Version">A string of 1 to 128 bytes in UTF-8, or null.</param>
/// <param name="Architecture">The architecture the request names, or null.</param>
public sealed record RequestPackage(string Id, string? Version = null, Architecture? Architecture = null);

/// <summary>The opt-ins a request asks for, one member per key of the wire contract's <c>OptIns</c> (§opt-ins).</summary>
/// <remarks>
/// A request asks for an opt-in exactly when its member is set.
/// An opt-in with no value is a <see cref="bool"/>, because its wire value is <c>{}</c>, which says nothing beyond its presence.
/// </remarks>
public sealed record RequestOptIns
{
    public bool Interactive { get; init; }

    public bool SkipHashCheck { get; init; }

    public CustomInstallLocation? CustomInstallLocation { get; init; }

    public CustomParameters? CustomParameters { get; init; }

    public InstallerArguments? InstallerArguments { get; init; }

    public PrePostCommands? PrePostCommands { get; init; }

    public KillBeforeOperation? KillBeforeOperation { get; init; }

    public bool UninstallPrevious { get; init; }

    public bool NoUpgrade { get; init; }
}

/// <summary>Where the package is installed.</summary>
/// <param name="Path">A string of 1 to 2048 bytes in UTF-8.</param>
public sealed record CustomInstallLocation(string Path);

/// <summary>Parameters the manager receives as they are.</summary>
/// <param name="Values">1 to 64 strings of 1 to 512 bytes in UTF-8.</param>
public sealed record CustomParameters(IReadOnlyList<string> Values)
{
    /// <summary>Returns whether <paramref name="other"/> has the same values in the same order.</summary>
    public bool Equals(CustomParameters? other) => other is not null && ListEquality.Equal(Values, other.Values);

    public override int GetHashCode() => ListEquality.Hash(Values);
}

/// <summary>Arguments the installer itself receives.</summary>
/// <param name="Arguments">A string of 1 to 2048 bytes in UTF-8.</param>
/// <param name="Mode">Whether WinGet appends the arguments or replaces its own.</param>
public sealed record InstallerArguments(string Arguments, InstallerArgumentsMode Mode);

/// <summary>Commands the broker runs around the manager process.</summary>
/// <param name="Pre">A string of 1 to 2048 bytes in UTF-8, or null.</param>
/// <param name="Post">A string of 1 to 2048 bytes in UTF-8, or null; at least one of <paramref name="Pre"/> and <paramref name="Post"/> is set.</param>
public sealed record PrePostCommands(string? Pre = null, string? Post = null);

/// <summary>Processes the broker stops before the manager process.</summary>
/// <param name="Processes">1 to 64 image names of 1 to 128 bytes in UTF-8, without <c>*</c> or <c>?</c>.</param>
public sealed record KillBeforeOperation(IReadOnlyList<string> Processes)
{
    /// <summary>Returns whether <paramref name="other"/> has the same processes in the same order.</summary>
    public bool Equals(KillBeforeOperation? other) => other is not null && ListEquality.Equal(Processes, other.Processes);

    public override int GetHashCode() => ListEquality.Hash(Processes);
}

/// <summary>The request is not well-formed under the wire contract, so it gets no decision (§request-input).</summary>
/// <remarks>The contract leaves the form of an evaluator's report of such a request to the implementation, and this exception is the form this package gives it (§error).</remarks>
public sealed class BadRequestException : ArgumentException
{
    /// <summary>Initializes a new instance of the <see cref="BadRequestException"/> class.</summary>
    /// <param name="defect">What makes the request not well-formed.</param>
    public BadRequestException(string defect)
        : base("The request is not well-formed: " + defect, "request")
    {
    }
}