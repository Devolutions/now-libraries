//! Response bodies of the wire contract.
//!
//! Deserializing ignores members the contract does not define and rejects a response the contract does not allow ([§errors]): an absent always-present member, a value of the wrong type or outside its domain, and a violated presence condition.
//! Serializing validates nothing.
//! The HTTP status of a response is the transport's to check, against [`ErrorCode::http_status`].
//!
//! [§errors]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#errors

use std::collections::HashSet;

use super::enums::{
    Architecture, Check, ErrorCode, HealthStatus, InvalidReason, Manager, Operation, OperationStatus, OptInName,
    Outcome, PolicyErrorCode, PolicyState, ReadOnlyReason, Scope,
};
use super::object::{no_check, opt};
use super::value::{
    EventPipe, Identifier, Message, OperationTimeoutSeconds, PolicyPath, Revision, RuleId, ServerVersion, StoreToken,
    Timestamp,
};

object! {
    response, no_check;
    /// The response to a health request ([§health]).
    ///
    /// [§health]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#health
    pub struct HealthResponse {
        pub status: HealthStatus,
    }
}

object! {
    response, check_manager_capability;
    /// What the broker offers for one manager ([§capabilities]).
    ///
    /// [§capabilities]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#capabilities
    pub struct ManagerCapability {
        pub manager: Manager,
        pub operations: Vec<Operation>,
        pub scopes: Vec<Scope>,
        pub architectures: Vec<Architecture>,
        pub opt_ins: Vec<OptInName>,
    }
}

object! {
    response, check_capabilities;
    /// The response to a capabilities request ([§capabilities]).
    ///
    /// [§capabilities]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#capabilities
    pub struct CapabilitiesResponse {
        pub server_version: ServerVersion,
        pub operation_timeout_seconds: OperationTimeoutSeconds,
        pub managers: Vec<ManagerCapability>,
    }
}

object! {
    response, no_check;
    /// A rule a decision names ([§def-decision]).
    ///
    /// [§def-decision]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#def-decision
    pub struct Rule {
        pub id: RuleId,
        #[serde(default, with = "opt", skip_serializing_if = "Option::is_none")]
        pub reason: Option<String>,
    }
}

object! {
    response, no_check;
    /// A decision ([§def-decision]).
    ///
    /// [§def-decision]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#def-decision
    pub struct Decision {
        pub outcome: Outcome,
        pub check: Check,
        pub rules: Vec<Rule>,
        pub opt_ins: Vec<OptInName>,
        pub audited: bool,
    }
}

object! {
    response, check_policy_identity;
    /// The identity of the policy that decided ([§policy-identity]).
    ///
    /// [§policy-identity]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#policy-identity
    pub struct PolicyIdentity {
        pub id: String,
        pub revision: Revision,
    }
}

object! {
    response, no_check;
    /// The response to an evaluation request ([§evaluate]).
    ///
    /// [§evaluate]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#evaluate
    pub struct EvaluationResponse {
        pub decision: Decision,
        pub policy: PolicyIdentity,
        pub evaluated_at: Timestamp,
    }
}

object! {
    response, check_execution_response;
    /// The response to an execution request ([§execute]).
    ///
    /// `operation_id` and `status` are present exactly when the decision's outcome is `Allow`.
    ///
    /// [§execute]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#execute
    pub struct ExecutionResponse {
        pub decision: Decision,
        pub policy: PolicyIdentity,
        pub evaluated_at: Timestamp,
        #[serde(default, with = "opt", skip_serializing_if = "Option::is_none")]
        pub operation_id: Option<Identifier>,
        #[serde(default, with = "opt", skip_serializing_if = "Option::is_none")]
        pub status: Option<OperationStatus>,
        #[serde(default, with = "opt", skip_serializing_if = "Option::is_none")]
        pub event_pipe: Option<EventPipe>,
    }
}

object! {
    response, no_check;
    /// The response to a bypass request ([§bypass]).
    ///
    /// [§bypass]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#bypass
    pub struct BypassResponse {
        pub operation_id: Identifier,
        pub status: OperationStatus,
        #[serde(default, with = "opt", skip_serializing_if = "Option::is_none")]
        pub event_pipe: Option<EventPipe>,
    }
}

object! {
    response, check_status_response;
    /// The response to a status request ([§status]).
    ///
    /// [§status]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#status
    pub struct StatusResponse {
        pub status: OperationStatus,
        #[serde(default, with = "opt", skip_serializing_if = "Option::is_none")]
        pub started_at: Option<Timestamp>,
        #[serde(default, with = "opt", skip_serializing_if = "Option::is_none")]
        pub completed_at: Option<Timestamp>,
        #[serde(default, with = "opt", skip_serializing_if = "Option::is_none")]
        pub exit_code: Option<i32>,
        #[serde(default, with = "opt", skip_serializing_if = "Option::is_none")]
        pub message: Option<Message>,
    }
}

object! {
    response, check_cancel_response;
    /// The response to a cancel request ([§cancel]).
    ///
    /// [§cancel]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#cancel
    pub struct CancelResponse {
        pub status: OperationStatus,
    }
}

object! {
    response, check_policy_error;
    /// A policy error ([§policy-errors]).
    ///
    /// [§policy-errors]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#policy-errors
    pub struct PolicyError {
        pub code: PolicyErrorCode,
        /// A JSON Pointer, possibly empty.
        pub pointer: String,
    }
}

object! {
    response, check_policy_management;
    /// The broker's policy management state ([§management-state]).
    ///
    /// [§management-state]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#management-state
    pub struct PolicyManagement {
        pub state: PolicyState,
        pub path: PolicyPath,
        pub store_token: StoreToken,
        #[serde(default, with = "opt", skip_serializing_if = "Option::is_none")]
        pub read_only_reason: Option<ReadOnlyReason>,
        #[serde(default, with = "opt", skip_serializing_if = "Option::is_none")]
        pub document: Option<String>,
        #[serde(default, with = "opt", skip_serializing_if = "Option::is_none")]
        pub invalid_reason: Option<InvalidReason>,
        #[serde(default, with = "opt", skip_serializing_if = "Option::is_none")]
        pub errors: Option<Vec<PolicyError>>,
    }
}

object! {
    response, no_check;
    /// The response to a policy management request ([§management]).
    ///
    /// [§management]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#management
    pub struct ManagementResponse {
        pub management: PolicyManagement,
    }
}

object! {
    response, no_check;
    /// The response to a policy validation request ([§validation]).
    ///
    /// `errors` is empty exactly when the document is valid.
    ///
    /// [§validation]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#validation
    pub struct ValidationResponse {
        pub errors: Vec<PolicyError>,
    }
}

object! {
    response, check_replacement_response;
    /// The response to a policy replacement request ([§replacement]).
    ///
    /// [§replacement]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#replacement
    pub struct ReplacementResponse {
        pub management: PolicyManagement,
    }
}

object! {
    response, check_error_response;
    /// An error response ([§errors]).
    ///
    /// [§errors]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#errors
    pub struct ErrorResponse {
        pub code: ErrorCode,
        pub message: Message,
        #[serde(default, with = "opt", skip_serializing_if = "Option::is_none")]
        pub decision: Option<Decision>,
        #[serde(default, with = "opt", skip_serializing_if = "Option::is_none")]
        pub management: Option<PolicyManagement>,
        #[serde(default, with = "opt", skip_serializing_if = "Option::is_none")]
        pub errors: Option<Vec<PolicyError>>,
    }
}

fn check_manager_capability(value: &ManagerCapability) -> Result<(), &'static str> {
    if value.operations.is_empty() {
        Err("Operations is empty")
    } else {
        Ok(())
    }
}

fn check_capabilities(value: &CapabilitiesResponse) -> Result<(), &'static str> {
    let mut seen = HashSet::new();

    if value.managers.iter().all(|capability| seen.insert(capability.manager)) {
        Ok(())
    } else {
        Err("Managers names a manager twice")
    }
}

fn check_execution_response(value: &ExecutionResponse) -> Result<(), &'static str> {
    let allowed = value.decision.outcome == Outcome::Allow;

    if value.operation_id.is_some() != allowed || value.status.is_some() != allowed {
        return Err("OperationId and Status are present exactly when the outcome is Allow");
    }

    if !allowed && value.event_pipe.is_some() {
        return Err("EventPipe is present only when an operation started");
    }

    Ok(())
}

fn check_status_response(value: &StatusResponse) -> Result<(), &'static str> {
    let terminal = value.status.is_terminal();

    if value.completed_at.is_some() != terminal {
        return Err("CompletedAt is present exactly when the status is terminal");
    }

    if value.exit_code.is_some() && !terminal {
        return Err("ExitCode is present only when the status is terminal");
    }

    // `Starting` means the manager process was not launched yet, `Running` that it was, and an exit code that it exited on its own, so it was launched.
    if value.exit_code.is_some() && value.started_at.is_none() {
        return Err("ExitCode is present while StartedAt is absent");
    }

    match value.status {
        OperationStatus::Starting if value.started_at.is_some() => {
            Err("StartedAt is present while the status is Starting")
        }
        OperationStatus::Running if value.started_at.is_none() => {
            Err("StartedAt is absent while the status is Running")
        }
        OperationStatus::Completed if value.started_at.is_none() || value.exit_code.is_none() => {
            Err("a Completed status has StartedAt and ExitCode")
        }
        _ => Ok(()),
    }
}

/// A policy's `Id` is a non-empty string ([§metadata]).
///
/// [§metadata]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.policy.md#metadata
fn check_policy_identity(value: &PolicyIdentity) -> Result<(), &'static str> {
    if value.id.is_empty() {
        return Err("policy Id is empty");
    }

    Ok(())
}

/// `Pointer` is an RFC 6901 JSON Pointer: empty, or `/` reference tokens where `~` is followed by `0` or `1`.
fn check_policy_error(value: &PolicyError) -> Result<(), &'static str> {
    let pointer = value.pointer.as_str();

    if !pointer.is_empty() && !pointer.starts_with('/') {
        return Err("Pointer does not start with `/`");
    }

    let mut chars = pointer.chars();
    while let Some(c) = chars.next() {
        if c == '~' && !matches!(chars.next(), Some('0' | '1')) {
            return Err("Pointer has `~` not followed by `0` or `1`");
        }
    }

    Ok(())
}

/// The status after a cancel request is `Canceling` or a terminal one.
fn check_cancel_response(value: &CancelResponse) -> Result<(), &'static str> {
    if value.status == OperationStatus::Canceling || value.status.is_terminal() {
        Ok(())
    } else {
        Err("Status is neither Canceling nor terminal")
    }
}

fn check_policy_management(value: &PolicyManagement) -> Result<(), &'static str> {
    if value.document.is_some() != (value.state == PolicyState::Active) {
        return Err("Document is present exactly when State is Active");
    }

    if value.invalid_reason.is_some() != (value.state == PolicyState::Invalid) {
        return Err("InvalidReason is present exactly when State is Invalid");
    }

    match (&value.errors, value.invalid_reason) {
        (Some(errors), Some(InvalidReason::InvalidDocument)) if !errors.is_empty() => {}
        (None, reason) if reason != Some(InvalidReason::InvalidDocument) => {}
        _ => return Err("Errors is a non-empty list exactly when InvalidReason is InvalidDocument"),
    }

    if value.invalid_reason == Some(InvalidReason::MonitoringUnavailable)
        && value.read_only_reason != Some(ReadOnlyReason::MonitoringUnavailable)
    {
        return Err("InvalidReason MonitoringUnavailable needs the ReadOnlyReason MonitoringUnavailable");
    }

    Ok(())
}

fn check_replacement_response(value: &ReplacementResponse) -> Result<(), &'static str> {
    if value.management.state == PolicyState::Active {
        Ok(())
    } else {
        Err("State is not Active")
    }
}

fn check_error_response(value: &ErrorResponse) -> Result<(), &'static str> {
    let code = value.code;

    // A not-runnable request was allowed.
    let decision_ok = match &value.decision {
        Some(decision) => code == ErrorCode::NotRunnable && decision.outcome == Outcome::Allow,
        None => code != ErrorCode::NotRunnable,
    };

    if !decision_ok {
        return Err("Decision is present exactly when Code is NotRunnable, and then allows");
    }

    let has_management = matches!(
        code,
        ErrorCode::StaleStoreToken
            | ErrorCode::PolicyNotWritable
            | ErrorCode::RevisionNotHigher
            | ErrorCode::ActivationFailed
    );

    if value.management.is_some() != has_management {
        return Err("Management is present exactly for the codes that report the policy state");
    }

    let errors_ok = match &value.errors {
        Some(errors) => code == ErrorCode::InvalidPolicy && !errors.is_empty(),
        None => code != ErrorCode::InvalidPolicy,
    };

    if !errors_ok {
        return Err("Errors is a non-empty list exactly when Code is InvalidPolicy");
    }

    Ok(())
}
