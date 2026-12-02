using System.Text.Json;

namespace Devolutions.Now.Policy.Api.V2;

/// <summary>
/// Checks a deserialized message against the parts of the contract that the shape of its type does
/// not state: string domains, list sizes, and the conditions under which a member is present.
/// </summary>
internal static class WireValidator
{
    public static void Validate(object value)
    {
        switch (value)
        {
            case EvaluationRequest request:
                PackageRequest(request.Source, request.Package, request.Scope, request.Elevation, request.OptIns);
                break;
            case ExecutionRequest request:
                PackageRequest(request.Source, request.Package, request.Scope, request.Elevation, request.OptIns);
                RequireIdentifier(request.RequestId, nameof(request.RequestId));
                break;
            case BypassRequest request:
                Bypass(request);
                break;
            case ValidationRequest:
                break;
            case ReplacementRequest request:
                StoreToken(request.ExpectedStoreToken, nameof(request.ExpectedStoreToken));
                break;
            case HealthResponse:
                break;
            case CapabilitiesResponse response:
                Capabilities(response);
                break;
            case EvaluationResponse response:
                Decision(response.Decision);
                PolicyIdentity(response.Policy);
                break;
            case ExecutionResponse response:
                Execution(response);
                break;
            case BypassResponse response:
                RequireIdentifier(response.OperationId, nameof(response.OperationId));
                EventPipe(response.EventPipe);
                break;
            case StatusResponse response:
                Status(response);
                break;
            case CancelResponse response:
                Cancel(response);
                break;
            case ManagementResponse response:
                Management(response.Management);
                break;
            case ValidationResponse response:
                PolicyErrors(response.Errors);
                break;
            case ReplacementResponse response:
                Replacement(response);
                break;
            case ErrorResponse response:
                Error(response);
                break;
            default:
                throw new ArgumentException($"{value.GetType().Name} is not a message of the wire contract.", nameof(value));
        }
    }

    private static JsonException Fail(string message) => new(message);

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw Fail(message);
        }
    }

    private static void RequireIdentifier(string value, string member) =>
        Require(WireText.IsIdentifier(value), $"{member} is not an identifier.");

    private static void StoreToken(string value, string member) =>
        Require(WireText.IsToken(value, 512), $"{member} is not a store token.");

    private static void Length(string? value, int max, string member) =>
        Require(WireText.HasUtf8Length(value, max), $"{member} must have 1 to {max} bytes.");

    private static void EventPipe(string? value) =>
        Require(value is null || WireText.IsEventPipeName(value), "EventPipe is not an event pipe name.");

    private static void Message(string? value, string member) =>
        Require(value is null || WireText.Utf8Length(value) <= 2048, $"{member} must have at most 2048 bytes.");

    // Requests.

    private static void PackageRequest(Source? source, Package package, Scope? scope, Elevation elevation, OptIns? optIns)
    {
        if (source is not null)
        {
            Length(source.Name, 128, "Source.Name");
        }

        Require(WireText.IsPackageId(package.Id), "Package.Id is not a package id.");
        if (package.Version is not null)
        {
            Length(package.Version, 128, "Package.Version");
        }

        Require(
            !(scope == Scope.Machine && elevation == Elevation.NonElevated),
            "A Machine scope contradicts a NonElevated request.");

        // A run as administrator would write into folders that the user's non-elevated processes can change.
        Require(
            !(scope == Scope.User && elevation == Elevation.Elevated),
            "A User scope is not allowed with an Elevated request.");

        if (optIns is not null)
        {
            OptInValues(optIns);
        }
    }

    private static void OptInValues(OptIns optIns)
    {
        if (optIns.CustomInstallLocation is { } location)
        {
            Length(location.Path, 2048, "CustomInstallLocation.Path");
        }

        if (optIns.CustomParameters is { } parameters)
        {
            Require(parameters.Values.Count is >= 1 and <= 64, "CustomParameters.Values must have 1 to 64 entries.");
            foreach (string entry in parameters.Values)
            {
                Length(entry, 512, "CustomParameters.Values entry");
            }
        }

        if (optIns.InstallerArguments is { } arguments)
        {
            Length(arguments.Arguments, 2048, "InstallerArguments.Arguments");
        }

        if (optIns.PrePostCommands is { } commands)
        {
            Require(commands.Pre is not null || commands.Post is not null, "PrePostCommands needs Pre or Post.");
            if (commands.Pre is not null)
            {
                Length(commands.Pre, 2048, "PrePostCommands.Pre");
            }

            if (commands.Post is not null)
            {
                Length(commands.Post, 2048, "PrePostCommands.Post");
            }
        }

        if (optIns.KillBeforeOperation is { } kill)
        {
            Require(kill.Processes.Count is >= 1 and <= 64, "KillBeforeOperation.Processes must have 1 to 64 entries.");
            foreach (string image in kill.Processes)
            {
                Length(image, 128, "KillBeforeOperation.Processes entry");
                Require(image.IndexOfAny(['*', '?']) < 0, "An image name has no '*' or '?'.");
            }
        }
    }

    private static void Bypass(BypassRequest request)
    {
        Require(
            !(request.Operation == Operation.Uninstall && request.Source is not null),
            "A bypass request to uninstall has no Source.");
        Require(request.Package.Architecture is null, "A bypass request has no Package.Architecture.");
        if (request.OptIns is { } optIns)
        {
            Require(
                optIns.Interactive is null && optIns.SkipHashCheck is null && optIns.CustomInstallLocation is null &&
                optIns.CustomParameters is null && optIns.InstallerArguments is null && optIns.PrePostCommands is null &&
                optIns.KillBeforeOperation is null && optIns.UninstallPrevious is null,
                "A bypass request has no opt-in other than NoUpgrade.");
        }

        PackageRequest(request.Source, request.Package, request.Scope, request.Elevation, request.OptIns);
        RequireIdentifier(request.RequestId, nameof(request.RequestId));
    }

    // Responses.

    private static void Capabilities(CapabilitiesResponse response)
    {
        Length(response.ServerVersion, 128, "ServerVersion");
        Require(response.OperationTimeoutSeconds >= 1, "OperationTimeoutSeconds is at least 1.");
        var seen = new HashSet<Manager>();
        foreach (ManagerCapability capability in response.Managers)
        {
            Require(seen.Add(capability.Manager), "Managers names a manager twice.");
            Require(capability.Operations.Count > 0, "Operations of a manager capability is not empty.");
        }
    }

    private static void PolicyIdentity(PolicyIdentity policy)
    {
        Require(policy.Id.Length > 0, "Policy.Id is not empty.");
        Require(policy.Revision >= 1, "Policy.Revision is at least 1.");
    }

    private static void Decision(Decision decision)
    {
        foreach (DecisionRule rule in decision.Rules)
        {
            Require(WireText.IsRuleId(rule.Id), "A rule id is not a rule id.");
        }
    }

    private static void Execution(ExecutionResponse response)
    {
        Decision(response.Decision);
        PolicyIdentity(response.Policy);
        bool allowed = response.Decision.Outcome == Outcome.Allow;
        Require(allowed == (response.OperationId is not null), "OperationId is present exactly when the outcome is Allow.");
        Require(allowed == (response.Status is not null), "Status is present exactly when the outcome is Allow.");
        Require(allowed || response.EventPipe is null, "EventPipe is present only when the outcome is Allow.");
        if (response.OperationId is not null)
        {
            RequireIdentifier(response.OperationId, "OperationId");
        }

        EventPipe(response.EventPipe);
    }

    private static bool IsTerminal(OperationStatus status) =>
        status is OperationStatus.Completed or OperationStatus.Failed or OperationStatus.Canceled;

    private static void Status(StatusResponse response)
    {
        bool terminal = IsTerminal(response.Status);
        Require(terminal == (response.CompletedAt is not null), "CompletedAt is present exactly when the status is terminal.");
        Require(terminal || response.ExitCode is null, "ExitCode is present only when the status is terminal.");
        // The manager process is launched from Running on, and a process that exited on its own gives its code.
        Require(
            (response.Status != OperationStatus.Starting || response.StartedAt is null) &&
            (response.Status != OperationStatus.Running || response.StartedAt is not null),
            "StartedAt is absent while the status is Starting and present while it is Running.");
        Require(response.ExitCode is null || response.StartedAt is not null, "ExitCode is present only when StartedAt is.");
        Require(
            response.Status != OperationStatus.Completed || (response.StartedAt is not null && response.ExitCode is not null),
            "A Completed status has StartedAt and ExitCode.");
        Message(response.Message, "Message");
    }

    private static void Cancel(CancelResponse response) =>
        Require(
            response.Status is OperationStatus.Canceling || IsTerminal(response.Status),
            "A cancel response has the status Canceling or a terminal status.");

    private static void Management(ManagementState state)
    {
        Require(state.Path.Length is >= 1 and <= 32767, "Path must have 1 to 32767 UTF-16 code units.");
        StoreToken(state.StoreToken, "StoreToken");
        Require(
            (state.State == PolicyState.Active) == (state.Document is not null),
            "Document is present exactly when State is Active.");
        Require(
            (state.State == PolicyState.Invalid) == (state.InvalidReason is not null),
            "InvalidReason is present exactly when State is Invalid.");
        Require(
            (state.InvalidReason == InvalidReason.InvalidDocument) == (state.Errors is not null),
            "Errors is present exactly when InvalidReason is InvalidDocument.");
        if (state.Errors is not null)
        {
            Require(state.Errors.Count > 0, "Errors is not empty.");
            PolicyErrors(state.Errors);
        }

        Require(
            state.InvalidReason != InvalidReason.MonitoringUnavailable ||
            state.ReadOnlyReason == ReadOnlyReason.MonitoringUnavailable,
            "An Invalid state with the reason MonitoringUnavailable has the read-only reason MonitoringUnavailable.");
    }

    private static void PolicyErrors(IReadOnlyList<PolicyError> errors)
    {
        foreach (PolicyError error in errors)
        {
            Require(WireText.IsJsonPointer(error.Pointer), "Pointer is not a JSON Pointer.");
        }
    }

    private static void Replacement(ReplacementResponse response)
    {
        Management(response.Management);
        Require(response.Management.State == PolicyState.Active, "The state after a replacement is Active.");
    }

    private static void Error(ErrorResponse response)
    {
        Message(response.Message, "Message");
        Require(
            (response.Code == ErrorCode.NotRunnable) == (response.Decision is not null),
            "Decision is present exactly when Code is NotRunnable.");
        bool hasManagement = response.Code is
            ErrorCode.StaleStoreToken or ErrorCode.PolicyNotWritable or ErrorCode.RevisionNotHigher or ErrorCode.ActivationFailed;
        Require(hasManagement == (response.Management is not null), "Management is present exactly when the code carries a management state.");
        Require((response.Code == ErrorCode.InvalidPolicy) == (response.Errors is not null), "Errors is present exactly when Code is InvalidPolicy.");
        if (response.Decision is not null)
        {
            Decision(response.Decision);
            Require(response.Decision.Outcome == Outcome.Allow, "The decision of a NotRunnable response has the outcome Allow.");
        }

        if (response.Management is not null)
        {
            Management(response.Management);
        }

        if (response.Errors is not null)
        {
            Require(response.Errors.Count > 0, "Errors is not empty.");
            PolicyErrors(response.Errors);
        }
    }
}