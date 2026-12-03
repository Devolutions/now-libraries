//! Request bodies of the wire contract.
//!
//! Deserializing rejects every request the contract makes `BadRequest` ([§json] and the endpoint sections of the wire contract), so a broker answers `BadRequest` from any error.
//! An optional member is absent and never `null`.
//!
//! [§json]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#json

use super::enums::{Architecture, Elevation, InstallerArgumentsMode, Manager, Operation, Scope};
use super::object::no_check;
use super::value::{
    CommandText, CustomParameter, Identifier, ImageName, InstallPath, InstallerArgumentsText, PackageId,
    PackageVersion, SourceName, StoreToken,
};

object! {
    request, no_check;
    /// An object with no member, such as the value of the `Interactive` opt-in.
    pub struct Empty {}
}

object! {
    request, no_check;
    /// The source of a package request ([§package-request]).
    ///
    /// [§package-request]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#package-request
    pub struct Source {
        pub name: SourceName,
    }
}

object! {
    request, no_check;
    /// A package object ([§package-request]).
    ///
    /// [§package-request]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#package-request
    pub struct Package {
        pub id: PackageId,
        #[serde(default, with = "super::object::opt", skip_serializing_if = "Option::is_none")]
        pub version: Option<PackageVersion>,
        #[serde(default, with = "super::object::opt", skip_serializing_if = "Option::is_none")]
        pub architecture: Option<Architecture>,
    }
}

object! {
    request, no_check;
    /// A package object of a bypass request, which has no architecture ([§bypass]).
    ///
    /// [§bypass]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#bypass
    pub struct BypassPackage {
        pub id: PackageId,
        #[serde(default, with = "super::object::opt", skip_serializing_if = "Option::is_none")]
        pub version: Option<PackageVersion>,
    }
}

object! {
    request, no_check;
    /// The `CustomInstallLocation` opt-in ([§opt-ins]).
    ///
    /// [§opt-ins]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#opt-ins
    pub struct CustomInstallLocation {
        pub path: InstallPath,
    }
}

object! {
    request, check_custom_parameters;
    /// The `CustomParameters` opt-in ([§opt-ins]).
    ///
    /// [§opt-ins]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#opt-ins
    pub struct CustomParameters {
        pub values: Vec<CustomParameter>,
    }
}

object! {
    request, no_check;
    /// The `InstallerArguments` opt-in ([§opt-ins]).
    ///
    /// [§opt-ins]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#opt-ins
    pub struct InstallerArguments {
        pub arguments: InstallerArgumentsText,
        pub mode: InstallerArgumentsMode,
    }
}

object! {
    request, check_pre_post_commands;
    /// The `PrePostCommands` opt-in, which has at least one command ([§opt-ins]).
    ///
    /// [§opt-ins]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#opt-ins
    pub struct PrePostCommands {
        #[serde(default, with = "super::object::opt", skip_serializing_if = "Option::is_none")]
        pub pre: Option<CommandText>,
        #[serde(default, with = "super::object::opt", skip_serializing_if = "Option::is_none")]
        pub post: Option<CommandText>,
    }
}

object! {
    request, check_kill_before_operation;
    /// The `KillBeforeOperation` opt-in ([§opt-ins]).
    ///
    /// [§opt-ins]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#opt-ins
    pub struct KillBeforeOperation {
        pub processes: Vec<ImageName>,
    }
}

object! {
    request, no_check;
    /// The opt-ins of a package request, keyed as a policy's `Grants` are ([§opt-ins]).
    ///
    /// A key present asks for its opt-in.
    ///
    /// [§opt-ins]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#opt-ins
    pub struct OptIns {
        #[serde(default, with = "super::object::opt", skip_serializing_if = "Option::is_none")]
        pub interactive: Option<Empty>,
        #[serde(default, with = "super::object::opt", skip_serializing_if = "Option::is_none")]
        pub skip_hash_check: Option<Empty>,
        #[serde(default, with = "super::object::opt", skip_serializing_if = "Option::is_none")]
        pub custom_install_location: Option<CustomInstallLocation>,
        #[serde(default, with = "super::object::opt", skip_serializing_if = "Option::is_none")]
        pub custom_parameters: Option<CustomParameters>,
        #[serde(default, with = "super::object::opt", skip_serializing_if = "Option::is_none")]
        pub installer_arguments: Option<InstallerArguments>,
        #[serde(default, with = "super::object::opt", skip_serializing_if = "Option::is_none")]
        pub pre_post_commands: Option<PrePostCommands>,
        #[serde(default, with = "super::object::opt", skip_serializing_if = "Option::is_none")]
        pub kill_before_operation: Option<KillBeforeOperation>,
        #[serde(default, with = "super::object::opt", skip_serializing_if = "Option::is_none")]
        pub uninstall_previous: Option<Empty>,
        #[serde(default, with = "super::object::opt", skip_serializing_if = "Option::is_none")]
        pub no_upgrade: Option<Empty>,
    }
}

object! {
    request, no_check;
    /// The only opt-ins a bypass request may have ([§bypass]).
    ///
    /// [§bypass]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#bypass
    pub struct BypassOptIns {
        #[serde(default, with = "super::object::opt", skip_serializing_if = "Option::is_none")]
        pub no_upgrade: Option<Empty>,
    }
}

object! {
    request, check_package_request;
    /// A package request ([§package-request]).
    ///
    /// Two package requests are equal under `==` exactly when [§equal-requests] says so.
    ///
    /// [§package-request]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#package-request
    /// [§equal-requests]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#equal-requests
    pub struct PackageRequest {
        pub operation: Operation,
        pub manager: Manager,
        pub source: Source,
        pub package: Package,
        #[serde(default, with = "super::object::opt", skip_serializing_if = "Option::is_none")]
        pub scope: Option<Scope>,
        pub elevation: Elevation,
        #[serde(default, with = "super::object::opt", skip_serializing_if = "Option::is_none")]
        pub opt_ins: Option<OptIns>,
    }
}

/// An evaluation request is a package request without a `RequestId` ([§evaluate]).
///
/// [§evaluate]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#evaluate
pub type EvaluationRequest = PackageRequest;

object! {
    request, check_execution_request;
    /// An execution request: a package request with the `RequestId` the owner chose ([§execute]).
    ///
    /// [§execute]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#execute
    pub struct ExecutionRequest {
        pub request_id: Identifier,
        pub operation: Operation,
        pub manager: Manager,
        pub source: Source,
        pub package: Package,
        #[serde(default, with = "super::object::opt", skip_serializing_if = "Option::is_none")]
        pub scope: Option<Scope>,
        pub elevation: Elevation,
        #[serde(default, with = "super::object::opt", skip_serializing_if = "Option::is_none")]
        pub opt_ins: Option<OptIns>,
    }
}

impl ExecutionRequest {
    /// Returns the package request without its `RequestId`, which is what [§equal-requests] compares.
    ///
    /// [§equal-requests]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#equal-requests
    pub fn package_request(&self) -> PackageRequest {
        PackageRequest {
            operation: self.operation,
            manager: self.manager,
            source: self.source.clone(),
            package: self.package.clone(),
            scope: self.scope,
            elevation: self.elevation,
            opt_ins: self.opt_ins.clone(),
        }
    }
}

object! {
    request, check_bypass_request;
    /// The body of a bypass request ([§bypass]).
    ///
    /// The bypass token travels in a header, not in the body.
    ///
    /// [§bypass]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#bypass
    pub struct BypassRequest {
        pub request_id: Identifier,
        pub operation: Operation,
        pub manager: Manager,
        #[serde(default, with = "super::object::opt", skip_serializing_if = "Option::is_none")]
        pub source: Option<Source>,
        pub package: BypassPackage,
        #[serde(default, with = "super::object::opt", skip_serializing_if = "Option::is_none")]
        pub scope: Option<Scope>,
        pub elevation: Elevation,
        #[serde(default, with = "super::object::opt", skip_serializing_if = "Option::is_none")]
        pub opt_ins: Option<BypassOptIns>,
    }
}

object! {
    request, no_check;
    /// A policy validation request ([§validation]).
    ///
    /// [§validation]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#validation
    pub struct ValidationRequest {
        pub document: String,
    }
}

object! {
    request, no_check;
    /// A policy replacement request ([§replacement]).
    ///
    /// [§replacement]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#replacement
    pub struct ReplacementRequest {
        pub expected_store_token: StoreToken,
        pub document: String,
    }
}

fn check_custom_parameters(value: &CustomParameters) -> Result<(), &'static str> {
    if (1..=64).contains(&value.values.len()) {
        Ok(())
    } else {
        Err("CustomParameters.Values is empty or has more than 64 entries")
    }
}

fn check_kill_before_operation(value: &KillBeforeOperation) -> Result<(), &'static str> {
    if (1..=64).contains(&value.processes.len()) {
        Ok(())
    } else {
        Err("KillBeforeOperation.Processes is empty or has more than 64 entries")
    }
}

fn check_pre_post_commands(value: &PrePostCommands) -> Result<(), &'static str> {
    if value.pre.is_some() || value.post.is_some() {
        Ok(())
    } else {
        Err("PrePostCommands has neither Pre nor Post")
    }
}

/// A package request whose `Scope` is `Machine` contradicts itself when it is non-elevated.
/// One whose `Scope` is `User` must not be elevated, because a run as administrator would write into folders that the user's non-elevated processes can change.
fn check_scope_elevation(scope: Option<Scope>, elevation: Elevation) -> Result<(), &'static str> {
    match (scope, elevation) {
        (Some(Scope::Machine), Elevation::NonElevated) => Err("Scope Machine contradicts Elevation NonElevated"),
        (Some(Scope::User), Elevation::Elevated) => Err("Scope User is not allowed with Elevation Elevated"),
        _ => Ok(()),
    }
}

fn check_package_request(value: &PackageRequest) -> Result<(), &'static str> {
    check_scope_elevation(value.scope, value.elevation)
}

fn check_execution_request(value: &ExecutionRequest) -> Result<(), &'static str> {
    check_scope_elevation(value.scope, value.elevation)
}

fn check_bypass_request(value: &BypassRequest) -> Result<(), &'static str> {
    if value.operation == Operation::Uninstall && value.source.is_some() {
        return Err("an Uninstall has no Source");
    }

    check_scope_elevation(value.scope, value.elevation)
}
