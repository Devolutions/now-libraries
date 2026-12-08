//! The endpoint table of the wire contract ([§endpoints]).
//!
//! [§endpoints]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#endpoints

use super::value::Identifier;

/// An HTTP method of the endpoint table.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
pub enum Method {
    Get,
    Post,
}

impl Method {
    /// Returns the method name as it appears in a request line.
    pub fn as_str(self) -> &'static str {
        match self {
            Self::Get => "GET",
            Self::Post => "POST",
        }
    }
}

/// Who the client must be for an endpoint ([§authentication]).
///
/// [§authentication]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#authentication
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
pub enum ClientRequirement {
    /// Any client.
    Any,
    /// A client process the broker authenticates.
    Authenticated,
    /// An authenticated client with an elevated token that has the Administrators group SID enabled.
    ElevatedAdministrator,
}

/// A row of the endpoint table, which is the closed set of endpoints.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
pub enum Endpoint {
    Health,
    Capabilities,
    Evaluate,
    Execute,
    ExecuteBypass,
    Status,
    Cancel,
    Management,
    Validate,
    Replace,
}

impl Endpoint {
    /// Every endpoint, in the order of the table.
    pub const ALL: [Self; 10] = [
        Self::Health,
        Self::Capabilities,
        Self::Evaluate,
        Self::Execute,
        Self::ExecuteBypass,
        Self::Status,
        Self::Cancel,
        Self::Management,
        Self::Validate,
        Self::Replace,
    ];

    /// Returns the HTTP method.
    pub fn method(self) -> Method {
        match self {
            Self::Health | Self::Capabilities | Self::Status | Self::Management => Method::Get,
            Self::Evaluate | Self::Execute | Self::ExecuteBypass | Self::Cancel | Self::Validate | Self::Replace => {
                Method::Post
            }
        }
    }

    /// Returns the path template, with `{OperationId}` written literally.
    pub fn path(self) -> &'static str {
        match self {
            Self::Health => "/v2/health",
            Self::Capabilities => "/v2/capabilities",
            Self::Evaluate => "/v2/package-requests/evaluate",
            Self::Execute => "/v2/package-requests/execute",
            Self::ExecuteBypass => "/v2/package-requests/execute-bypass",
            Self::Status => "/v2/operations/{OperationId}",
            Self::Cancel => "/v2/operations/{OperationId}/cancel",
            Self::Management => "/v2/policy/management",
            Self::Validate => "/v2/policy/validate",
            Self::Replace => "/v2/policy",
        }
    }

    /// Returns the largest request body in bytes, after decoding the transfer coding.
    ///
    /// An endpoint without a request body has the limit 0.
    pub fn body_limit(self) -> usize {
        match self {
            Self::Evaluate | Self::Execute | Self::ExecuteBypass => 262_144,
            Self::Validate | Self::Replace => 33_554_432,
            Self::Health | Self::Capabilities | Self::Status | Self::Cancel | Self::Management => 0,
        }
    }

    /// Returns who the client must be.
    pub fn client(self) -> ClientRequirement {
        match self {
            Self::Health => ClientRequirement::Any,
            Self::Replace => ClientRequirement::ElevatedAdministrator,
            _ => ClientRequirement::Authenticated,
        }
    }
}

/// Returns the path of the status request of an operation.
pub fn operation_path(operation_id: &Identifier) -> String {
    format!("/v2/operations/{operation_id}")
}

/// Returns the path of the cancel request of an operation.
pub fn operation_cancel_path(operation_id: &Identifier) -> String {
    format!("/v2/operations/{operation_id}/cancel")
}
