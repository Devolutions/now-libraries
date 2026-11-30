namespace Devolutions.Now.Policy.Api.V2;

/// <summary>Who a client must be to use an endpoint.</summary>
public enum ClientRequirement
{
    /// <summary>Any client, authenticated or not.</summary>
    Any,

    /// <summary>A client process the broker authenticates.</summary>
    Authenticated,

    /// <summary>An authenticated client whose token is elevated and has the Administrators group SID enabled.</summary>
    Administrator,
}

/// <summary>One row of the closed endpoint table.</summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="PathTemplate">The path, with <c>{OperationId}</c> written literally for the operation id.</param>
/// <param name="BodyLimit">The largest request body in bytes, counted after decoding the transfer coding.</param>
/// <param name="Client">Who the client must be.</param>
/// <param name="RequestType">The type of the request body, or <see langword="null"/> when there is none.</param>
/// <param name="ResponseType">The type of the response body of a response that is not an error response.</param>
public sealed record Endpoint(
    string Method,
    string PathTemplate,
    int BodyLimit,
    ClientRequirement Client,
    Type? RequestType,
    Type ResponseType);

/// <summary>The constants and tables of the 2.0 wire contract that are not messages.</summary>
public static class BrokerV2
{
    /// <summary>The name of the broker's named pipe, without the <c>\\.\pipe\</c> prefix.</summary>
    public const string PipeName = "Devolutions.Now.PackageBroker.v1";

    /// <summary>The prefix that turns a pipe name into a path, as in an event pipe's.</summary>
    public const string PipePathPrefix = @"\\.\pipe\";

    /// <summary>The header of a bypass request that carries the bypass token.</summary>
    public const string BypassTokenHeader = "X-Devolutions-Bypass-Token";

    private const int PackageRequestBodyLimit = 262144;
    private const int PolicyBodyLimit = 33554432;

    /// <summary>The closed set of endpoints, in the order of the contract's table.</summary>
    public static IReadOnlyList<Endpoint> Endpoints { get; } =
    [
        new("GET", "/v2/health", 0, ClientRequirement.Any, null, typeof(HealthResponse)),
        new("GET", "/v2/capabilities", 0, ClientRequirement.Authenticated, null, typeof(CapabilitiesResponse)),
        new("POST", "/v2/package-requests/evaluate", PackageRequestBodyLimit, ClientRequirement.Authenticated, typeof(EvaluationRequest), typeof(EvaluationResponse)),
        new("POST", "/v2/package-requests/execute", PackageRequestBodyLimit, ClientRequirement.Authenticated, typeof(ExecutionRequest), typeof(ExecutionResponse)),
        new("POST", "/v2/package-requests/execute-bypass", PackageRequestBodyLimit, ClientRequirement.Authenticated, typeof(BypassRequest), typeof(BypassResponse)),
        new("GET", "/v2/operations/{OperationId}", 0, ClientRequirement.Authenticated, null, typeof(StatusResponse)),
        new("POST", "/v2/operations/{OperationId}/cancel", 0, ClientRequirement.Authenticated, null, typeof(CancelResponse)),
        new("GET", "/v2/policy/management", 0, ClientRequirement.Authenticated, null, typeof(ManagementResponse)),
        new("POST", "/v2/policy/validate", PolicyBodyLimit, ClientRequirement.Authenticated, typeof(ValidationRequest), typeof(ValidationResponse)),
        new("POST", "/v2/policy", PolicyBodyLimit, ClientRequirement.Administrator, typeof(ReplacementRequest), typeof(ReplacementResponse)),
    ];

    /// <summary>The path of the status endpoint of an operation.</summary>
    /// <exception cref="ArgumentException">The id is not an identifier, so no operation has it.</exception>
    public static string OperationPath(string operationId) => "/v2/operations/" + RequireIdentifier(operationId);

    /// <summary>The path of the cancel endpoint of an operation.</summary>
    /// <exception cref="ArgumentException">The id is not an identifier, so no operation has it.</exception>
    public static string OperationCancelPath(string operationId) => OperationPath(operationId) + "/cancel";

    /// <summary>The path of the pipe that carries the frames of an operation, from the <c>EventPipe</c> the response names.</summary>
    /// <exception cref="ArgumentException">The name is not an event pipe name.</exception>
    public static string EventPipePath(string eventPipe) =>
        WireText.IsEventPipeName(eventPipe)
            ? PipePathPrefix + eventPipe
            : throw new ArgumentException("Not an event pipe name.", nameof(eventPipe));

    /// <summary>The HTTP status of an error response with this code.</summary>
    public static int HttpStatus(this ErrorCode code) => code switch
    {
        ErrorCode.BrokerBusy => 503,
        ErrorCode.UnknownEndpoint => 404,
        ErrorCode.UnsupportedMediaType => 415,
        ErrorCode.Unauthenticated => 401,
        ErrorCode.AdministratorRequired => 403,
        ErrorCode.RequestTooLarge => 413,
        ErrorCode.BadRequest => 400,
        ErrorCode.PolicyUnavailable => 503,
        ErrorCode.RequestIdConflict => 409,
        ErrorCode.NotRunnable => 422,
        ErrorCode.BypassTokenRejected => 403,
        ErrorCode.ProtectedPackage => 422,
        ErrorCode.BypassRequestUnreadable => 422,
        ErrorCode.OperationNotFound => 404,
        ErrorCode.StaleStoreToken => 409,
        ErrorCode.PolicyNotWritable => 409,
        ErrorCode.InvalidPolicy => 422,
        ErrorCode.RevisionNotHigher => 409,
        ErrorCode.PersistenceFailed => 500,
        ErrorCode.ActivationFailed => 500,
        ErrorCode.InternalError => 500,
        _ => throw new ArgumentOutOfRangeException(nameof(code), code, "Not an error code."),
    };

    private static string RequireIdentifier(string operationId) =>
        WireText.IsIdentifier(operationId)
            ? operationId
            : throw new ArgumentException("Not an identifier.", nameof(operationId));
}

/// <summary>The bypass token of a bypass request, which travels in <see cref="BrokerV2.BypassTokenHeader"/>.</summary>
public static class BypassToken
{
    /// <summary>
    /// Whether a string is a bypass token: 1 to 2048 ASCII letters, digits, <c>.</c>, <c>_</c>, <c>~</c>,
    /// <c>:</c> and <c>-</c>, whose first character is an ASCII letter or digit.
    /// </summary>
    public static bool IsValid(string? value) => WireText.IsToken(value, 2048);
}