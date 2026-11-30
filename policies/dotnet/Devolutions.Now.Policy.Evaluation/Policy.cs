using System.Diagnostics.CodeAnalysis;

namespace Devolutions.Now.Policy.Evaluation;

/// <summary>A valid policy document in format 2.x.</summary>
public sealed class Policy
{
    internal Policy(
        PolicyMetadata metadata,
        bool auditMode,
        IReadOnlyList<SourceSelector> trustedSources,
        IReadOnlyList<Rule> rules)
    {
        Id = metadata.Id;
        Publisher = metadata.Publisher;
        Revision = metadata.Revision;
        PublishedAt = metadata.PublishedAt;
        ValidFrom = metadata.ValidFrom;
        ValidUntil = metadata.ValidUntil;
        Description = metadata.Description;
        SupportUrl = metadata.SupportUrl;
        AuditMode = auditMode;
        TrustedSources = trustedSources;
        Rules = rules;
    }

    /// <summary>Gets the <c>Id</c> of the document's metadata.</summary>
    public string Id { get; }

    /// <summary>Gets the <c>Publisher</c> of the document's metadata.</summary>
    public string Publisher { get; }

    /// <summary>Gets the <c>Revision</c> of the document's metadata.</summary>
    public int Revision { get; }

    /// <summary>Gets the <c>PublishedAt</c> of the document's metadata.</summary>
    public Timestamp PublishedAt { get; }

    /// <summary>Gets the start of the validity window, or null when it is open (§validity-window).</summary>
    public Timestamp? ValidFrom { get; }

    /// <summary>Gets the end of the validity window, or null when it is open (§validity-window).</summary>
    public Timestamp? ValidUntil { get; }

    /// <summary>Gets the <c>Description</c> of the document's metadata, or null when it has none.</summary>
    public string? Description { get; }

    /// <summary>Gets the <c>SupportUrl</c> of the document's metadata, or null when it has none.</summary>
    public string? SupportUrl { get; }

    /// <summary>Gets whether audit mode is on (§audit-mode).</summary>
    public bool AuditMode { get; }

    internal IReadOnlyList<SourceSelector> TrustedSources { get; }

    internal IReadOnlyList<Rule> Rules { get; }
}

/// <summary>A validation error of a policy document: its code and an RFC 6901 JSON Pointer to where it is, empty for the whole document (§errors).</summary>
/// <remarks>It is an error, not a decision: a document with validation errors has no policy to decide with.</remarks>
public readonly record struct ValidationError(ErrorCode Code, string Pointer)
{
    public override string ToString() => $"{ClosedSet.NameOf(Code)} at \"{Pointer}\"";
}

/// <summary>The result of reading a policy document: the policy, or the non-empty list of its validation errors.</summary>
public sealed class PolicyReadResult
{
    internal PolicyReadResult(Policy? policy, IReadOnlyList<ValidationError> errors)
    {
        Policy = policy;
        Errors = errors;
    }

    /// <summary>Gets the policy when the document is valid, and null otherwise.</summary>
    public Policy? Policy { get; }

    /// <summary>Gets the validation errors, which are empty exactly when the document is valid.</summary>
    public IReadOnlyList<ValidationError> Errors { get; }

    /// <summary>Gets whether the document is valid.</summary>
    [MemberNotNullWhen(true, nameof(Policy))]
    public bool IsValid => Policy is not null;
}

internal sealed record PolicyMetadata(
    string Id,
    string Publisher,
    int Revision,
    Timestamp PublishedAt,
    Timestamp? ValidFrom,
    Timestamp? ValidUntil,
    string? Description,
    string? SupportUrl);

/// <summary>A source selector (§source-selector).</summary>
/// <param name="Manager">The manager the selector names.</param>
/// <param name="Source">The source name, or null for <c>AnySource</c>.</param>
internal sealed record SourceSelector(Manager Manager, string? Source);

/// <summary>A rule (§rules).</summary>
/// <param name="Id">The rule id.</param>
/// <param name="Enabled">Whether the rule can be applicable.</param>
/// <param name="Decision">Whether the rule allows or denies.</param>
/// <param name="Reason">The <c>Reason</c> a decision naming the rule carries.</param>
/// <param name="Select">The requests the rule applies to.</param>
/// <param name="Except">The selections that exclude requests from <paramref name="Select"/>.</param>
/// <param name="OptIns">The rule's grants on an Allow rule, or its forbids on a Deny rule; null when the rule has neither key.</param>
internal sealed record Rule(
    string Id,
    bool Enabled,
    Outcome Decision,
    string? Reason,
    Selection Select,
    IReadOnlyList<Selection> Except,
    IReadOnlyList<OptInPatterns>? OptIns);

/// <summary>The grant or forbid of one opt-in (§grants), with the patterns of an opt-in that has them.</summary>
/// <param name="OptIn">The opt-in.</param>
/// <param name="Patterns">The <c>Patterns</c>; empty for an opt-in whose grant has no keys.</param>
/// <param name="Except">The <c>Except</c> patterns.</param>
internal sealed record OptInPatterns(OptIn OptIn, IReadOnlyList<string> Patterns, IReadOnlyList<string> Except);

/// <summary>A selection (§selection); a null condition places no constraint.</summary>
internal sealed record Selection(
    IReadOnlyList<Operation>? Operations,
    IReadOnlyList<SourceSelector>? Sources,
    IReadOnlyList<string>? Packages,
    VersionCondition? Version,
    IReadOnlyList<Scope>? Scopes,
    IReadOnlyList<Architecture>? Architectures,
    Elevation? Elevation)
{
    /// <summary>The selection <c>{}</c>, which places no constraint.</summary>
    internal static Selection Empty { get; } = new(null, null, null, null, null, null, null);
}

/// <summary>A version condition (§version-condition).</summary>
internal sealed record VersionCondition(PolicyVersion? Minimum, PolicyVersion? Maximum, bool ExcludePrerelease);