using System.Text.Json;

namespace Devolutions.Now.Policy.Api;

/// <summary>Constants shared by package broker API clients and implementations.</summary>
public static class BrokerApi
{
    public const string Version = "1.0";

    public const string DefaultPipeName = "Devolutions.Now.PackageBroker.v1";

    /// <summary>Maximum complete HTTP request-body size for policy validation and replacement.</summary>
    public const int MaxPolicyManagementBodyBytes = 16 * 1024 * 1024;

    // The bypass header, path and response kind keep their 1.x wire names, which shipped brokers send and accept.

    /// <summary>Header carrying the single-use bypass token; sent only to <see cref="ExecuteBypassPath"/>.</summary>
    public const string BypassTokenHeaderName = "X-Devolutions-Package-Grant";

    /// <summary>Route that runs a package operation a bypass token authorizes, without evaluating policy.</summary>
    public const string ExecuteBypassPath = "/v1/package-operations/execute-grant";

    public const string PackageRequestKind = "PackageRequest";
    public const string StatusRequestKind = "StatusRequest";
    public const string CancelRequestKind = "CancelRequest";
    public const string PolicyValidationRequestKind = "PolicyValidationRequest";
    public const string PolicyReplacementRequestKind = "PolicyReplacementRequest";

    public const string HealthResponseKind = "HealthResponse";
    public const string CapabilitiesResponseKind = "CapabilitiesResponse";
    public const string EvaluationResponseKind = "EvaluationResponse";
    public const string ExecutionResponseKind = "ExecutionResponse";
    public const string BypassExecutionResponseKind = "GrantExecutionResponse";
    public const string StatusResponseKind = "StatusResponse";
    public const string CancelResponseKind = "CancelResponse";
    public const string PolicyResponseKind = "PolicyResponse";
    public const string PolicyManagementResponseKind = "PolicyManagementResponse";
    public const string PolicyValidationResponseKind = "PolicyValidationResponse";
    public const string PolicyReplacementResponseKind = "PolicyReplacementResponse";
    public const string ErrorResponseKind = "ErrorResponse";

    internal static string ValidateMessageKind(string? value, string expected, string propertyName)
    {
        if (value == expected)
        {
            return value;
        }

        throw new JsonException($"{propertyName} must be '{expected}', but was '{value ?? "<null>"}'.");
    }
}