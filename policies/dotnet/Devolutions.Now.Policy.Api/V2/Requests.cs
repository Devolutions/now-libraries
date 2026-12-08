namespace Devolutions.Now.Policy.Api.V2;

/// <summary>Marks the types the broker reads: deserializing one rejects every member the contract does not define.</summary>
public interface IWireRequest;

/// <summary>The source a package request names.</summary>
public sealed class Source
{
    /// <summary>A string of 1 to 128 bytes in UTF-8.</summary>
    public required string Name { get; init; }
}

/// <summary>The package a request names.</summary>
public sealed class Package
{
    /// <summary>A string of 1 to 256 ASCII letters, digits and the punctuation the contract lists.</summary>
    public required string Id { get; init; }

    /// <summary>A string of 1 to 128 bytes in UTF-8.</summary>
    public string? Version { get; init; }

    public Architecture? Architecture { get; init; }
}

/// <summary>An opt-in whose value is the empty object.</summary>
public sealed class EmptyOptIn;

public sealed class CustomInstallLocationOptIn
{
    /// <summary>A string of 1 to 2048 bytes in UTF-8.</summary>
    public required string Path { get; init; }
}

public sealed class CustomParametersOptIn
{
    /// <summary>1 to 64 strings of 1 to 512 bytes each.</summary>
    public required IReadOnlyList<string> Values { get; init; }
}

public sealed class InstallerArgumentsOptIn
{
    /// <summary>A string of 1 to 2048 bytes in UTF-8.</summary>
    public required string Arguments { get; init; }

    public required InstallerArgumentsMode Mode { get; init; }
}

public sealed class PrePostCommandsOptIn
{
    /// <summary>A string of 1 to 2048 bytes in UTF-8; at least one of <see cref="Pre"/> and <see cref="Post"/> is present.</summary>
    public string? Pre { get; init; }

    /// <summary>A string of 1 to 2048 bytes in UTF-8.</summary>
    public string? Post { get; init; }
}

public sealed class KillBeforeOperationOptIn
{
    /// <summary>1 to 64 image names of 1 to 128 bytes each, without <c>*</c> or <c>?</c>.</summary>
    public required IReadOnlyList<string> Processes { get; init; }
}

/// <summary>
/// The opt-ins a request asks for. An opt-in is asked for exactly when its member is present, so
/// an absent <see cref="OptIns"/> member of a request and one set to <c>{}</c> both ask for none, and
/// they stay distinct because two requests are equal only when they have the same members.
/// </summary>
public sealed class OptIns
{
    public EmptyOptIn? Interactive { get; init; }

    public EmptyOptIn? SkipHashCheck { get; init; }

    public CustomInstallLocationOptIn? CustomInstallLocation { get; init; }

    public CustomParametersOptIn? CustomParameters { get; init; }

    public InstallerArgumentsOptIn? InstallerArguments { get; init; }

    public PrePostCommandsOptIn? PrePostCommands { get; init; }

    public KillBeforeOperationOptIn? KillBeforeOperation { get; init; }

    public EmptyOptIn? UninstallPrevious { get; init; }

    public EmptyOptIn? NoUpgrade { get; init; }
}

/// <summary>The members every package request has: the request that the policy evaluates.</summary>
public abstract class PackageRequest : IWireRequest
{
    public required Operation Operation { get; init; }

    public required Manager Manager { get; init; }

    public required Source Source { get; init; }

    public required Package Package { get; init; }

    public Scope? Scope { get; init; }

    public required Elevation Elevation { get; init; }

    public OptIns? OptIns { get; init; }
}

/// <summary>The body of <c>POST /v2/package-requests/evaluate</c>.</summary>
public sealed class EvaluationRequest : PackageRequest;

/// <summary>The body of <c>POST /v2/package-requests/execute</c>.</summary>
public sealed class ExecutionRequest : PackageRequest
{
    /// <summary>An identifier the owner chooses, new for each operation it wants started.</summary>
    public required string RequestId { get; init; }
}

/// <summary>
/// The body of <c>POST /v2/package-requests/execute-bypass</c>: an execution request whose
/// <see cref="Source"/> is optional for an install or update and absent for an uninstall, whose
/// <see cref="OptIns"/> has no member other than <c>NoUpgrade</c>, and whose package has no architecture.
/// </summary>
public sealed class BypassRequest : IWireRequest
{
    public required Operation Operation { get; init; }

    public required Manager Manager { get; init; }

    public Source? Source { get; init; }

    public required Package Package { get; init; }

    public Scope? Scope { get; init; }

    public required Elevation Elevation { get; init; }

    public OptIns? OptIns { get; init; }

    /// <summary>The identifier the bypass token binds, which Devolutions Agent chooses.</summary>
    public required string RequestId { get; init; }
}

/// <summary>The body of <c>POST /v2/policy/validate</c>.</summary>
public sealed class ValidationRequest : IWireRequest
{
    /// <summary>The text of a policy document.</summary>
    public required string Document { get; init; }
}

/// <summary>The body of <c>POST /v2/policy</c>.</summary>
public sealed class ReplacementRequest : IWireRequest
{
    /// <summary>The store token of the policy file the client read.</summary>
    public required string ExpectedStoreToken { get; init; }

    /// <summary>The text of a policy document.</summary>
    public required string Document { get; init; }
}