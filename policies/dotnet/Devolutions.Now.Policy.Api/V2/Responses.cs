using System.Text.Json.Serialization;

namespace Devolutions.Now.Policy.Api.V2;

// A response member that the contract makes present only under a condition is nullable here.
// Deserializing rejects a response where the condition and the member disagree.

/// <summary>The identity of a policy, copied from its metadata.</summary>
public sealed class PolicyIdentity
{
    public required string Id { get; init; }

    [JsonConverter(typeof(StrictInt32Converter))]
    public required int Revision { get; init; }
}

/// <summary>A rule a decision names.</summary>
public sealed class DecisionRule
{
    public required string Id { get; init; }

    public string? Reason { get; init; }
}

/// <summary>The result of evaluating a package request against the accepted policy.</summary>
public sealed class Decision
{
    public required Outcome Outcome { get; init; }

    public required Check Check { get; init; }

    public required IReadOnlyList<DecisionRule> Rules { get; init; }

    public required IReadOnlyList<OptInName> OptIns { get; init; }

    public required bool Audited { get; init; }
}

/// <summary>One validation error of a policy document.</summary>
public sealed class PolicyError
{
    public required PolicyErrorCode Code { get; init; }

    /// <summary>A JSON Pointer, possibly empty.</summary>
    public required string Pointer { get; init; }
}

/// <summary>The broker's view of its policy file.</summary>
public sealed class ManagementState
{
    public required PolicyState State { get; init; }

    public required string Path { get; init; }

    public required string StoreToken { get; init; }

    public ReadOnlyReason? ReadOnlyReason { get; init; }

    /// <summary>Present exactly when <see cref="State"/> is <see cref="PolicyState.Active"/>.</summary>
    public string? Document { get; init; }

    /// <summary>Present exactly when <see cref="State"/> is <see cref="PolicyState.Invalid"/>.</summary>
    public InvalidReason? InvalidReason { get; init; }

    /// <summary>Present, and non-empty, exactly when <see cref="InvalidReason"/> is <see cref="V2.InvalidReason.InvalidDocument"/>.</summary>
    public IReadOnlyList<PolicyError>? Errors { get; init; }
}

/// <summary>What a broker supports for one manager.</summary>
public sealed class ManagerCapability
{
    public required Manager Manager { get; init; }

    /// <summary>A non-empty list.</summary>
    public required IReadOnlyList<Operation> Operations { get; init; }

    public required IReadOnlyList<Scope> Scopes { get; init; }

    public required IReadOnlyList<Architecture> Architectures { get; init; }

    public required IReadOnlyList<OptInName> OptIns { get; init; }
}

/// <summary>The body of an error response.</summary>
public sealed class ErrorResponse
{
    public required ErrorCode Code { get; init; }

    /// <summary>A string of at most 2048 bytes, which carries no meaning a client may depend on.</summary>
    public required string Message { get; init; }

    /// <summary>Present exactly when <see cref="Code"/> is <see cref="ErrorCode.NotRunnable"/>.</summary>
    public Decision? Decision { get; init; }

    /// <summary>
    /// Present exactly when <see cref="Code"/> is <see cref="ErrorCode.StaleStoreToken"/>,
    /// <see cref="ErrorCode.PolicyNotWritable"/>, <see cref="ErrorCode.RevisionNotHigher"/> or
    /// <see cref="ErrorCode.ActivationFailed"/>.
    /// </summary>
    public ManagementState? Management { get; init; }

    /// <summary>Present, and non-empty, exactly when <see cref="Code"/> is <see cref="ErrorCode.InvalidPolicy"/>.</summary>
    public IReadOnlyList<PolicyError>? Errors { get; init; }
}

/// <summary>The body of <c>GET /v2/health</c>.</summary>
public sealed class HealthResponse
{
    public required HealthStatus Status { get; init; }
}

/// <summary>The body of <c>GET /v2/capabilities</c>.</summary>
public sealed class CapabilitiesResponse
{
    /// <summary>A string of 1 to 128 bytes.</summary>
    public required string ServerVersion { get; init; }

    /// <summary>An integer from 1 to 2147483647.</summary>
    [JsonConverter(typeof(StrictInt32Converter))]
    public required int OperationTimeoutSeconds { get; init; }

    /// <summary>Each entry names a different manager.</summary>
    public required IReadOnlyList<ManagerCapability> Managers { get; init; }
}

/// <summary>The body of the response to <c>POST /v2/package-requests/evaluate</c>.</summary>
public sealed class EvaluationResponse
{
    public required Decision Decision { get; init; }

    public required PolicyIdentity Policy { get; init; }

    public required Timestamp EvaluatedAt { get; init; }
}

/// <summary>The body of the response to <c>POST /v2/package-requests/execute</c>.</summary>
public sealed class ExecutionResponse
{
    public required Decision Decision { get; init; }

    public required PolicyIdentity Policy { get; init; }

    public required Timestamp EvaluatedAt { get; init; }

    /// <summary>Present exactly when <see cref="Decision.Outcome"/> is <see cref="Outcome.Allow"/>.</summary>
    public string? OperationId { get; init; }

    /// <summary>Present exactly when <see cref="Decision.Outcome"/> is <see cref="Outcome.Allow"/>.</summary>
    public OperationStatus? Status { get; init; }

    /// <summary>Present only when the broker created an event channel, which it does for an allowed request only.</summary>
    public string? EventPipe { get; init; }
}

/// <summary>The body of the response to <c>POST /v2/package-requests/execute-bypass</c>.</summary>
public sealed class BypassResponse
{
    public required string OperationId { get; init; }

    public required OperationStatus Status { get; init; }

    public string? EventPipe { get; init; }
}

/// <summary>The body of the response to <c>GET /v2/operations/{OperationId}</c>.</summary>
public sealed class StatusResponse
{
    public required OperationStatus Status { get; init; }

    public Timestamp? StartedAt { get; init; }

    /// <summary>Present exactly when <see cref="Status"/> is terminal.</summary>
    public Timestamp? CompletedAt { get; init; }

    /// <summary>Present only when <see cref="Status"/> is terminal.</summary>
    [JsonConverter(typeof(StrictNullableInt32Converter))]
    public int? ExitCode { get; init; }

    /// <summary>A string of at most 2048 bytes, which carries no meaning a client may depend on.</summary>
    public string? Message { get; init; }
}

/// <summary>The body of the response to <c>POST /v2/operations/{OperationId}/cancel</c>.</summary>
public sealed class CancelResponse
{
    public required OperationStatus Status { get; init; }
}

/// <summary>The body of the response to <c>GET /v2/policy/management</c>.</summary>
public sealed class ManagementResponse
{
    public required ManagementState Management { get; init; }
}

/// <summary>The body of the response to <c>POST /v2/policy/validate</c>.</summary>
public sealed class ValidationResponse
{
    /// <summary>Empty exactly when the document is valid.</summary>
    public required IReadOnlyList<PolicyError> Errors { get; init; }
}

/// <summary>The body of the response to <c>POST /v2/policy</c>.</summary>
public sealed class ReplacementResponse
{
    /// <summary>The state after the replacement, whose <see cref="ManagementState.State"/> is <see cref="PolicyState.Active"/>.</summary>
    public required ManagementState Management { get; init; }
}