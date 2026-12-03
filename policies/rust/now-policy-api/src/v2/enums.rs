//! Closed sets of the wire contract.
//!
//! Each value matches only with its exact characters.

use core::fmt;

use serde::Serialize;

// Derived serde enums also read a unit variant from a one-member object such as `{"Install": null}`, so deserialization reads a string only.
macro_rules! closed_set {
    ($(#[$meta:meta])* pub enum $name:ident { $($(#[$variant_meta:meta])* $variant:ident),* $(,)? }) => {
        $(#[$meta])*
        #[derive(Debug, Clone, Copy, PartialEq, Eq, PartialOrd, Ord, Hash, Serialize)]
        pub enum $name {
            $($(#[$variant_meta])* $variant),*
        }

        impl<'de> serde::Deserialize<'de> for $name {
            fn deserialize<D: serde::Deserializer<'de>>(deserializer: D) -> Result<Self, D::Error> {
                const VARIANTS: &[&str] = &[$(stringify!($variant)),*];

                struct Visitor;

                impl serde::de::Visitor<'_> for Visitor {
                    type Value = $name;

                    fn expecting(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
                        formatter.write_str(concat!("a ", stringify!($name), " string"))
                    }

                    fn visit_str<E: serde::de::Error>(self, value: &str) -> Result<$name, E> {
                        match value {
                            $(stringify!($variant) => Ok($name::$variant),)*
                            _ => Err(E::unknown_variant(value, VARIANTS)),
                        }
                    }
                }

                deserializer.deserialize_str(Visitor)
            }
        }

        #[cfg(test)]
        impl $name {
            /// Every value, in the order of the declaration.
            #[allow(dead_code, reason = "only some closed sets have a fixture to compare with")]
            const ALL: &[Self] = &[$(Self::$variant),*];
        }
    };
}

closed_set! {
    /// An operation, from [§request-properties].
    ///
    /// [§request-properties]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.policy.md#request-properties
    pub enum Operation { Install, Update, Uninstall }
}

closed_set! {
    /// A manager identifier, from [§managers].
    ///
    /// [§managers]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.policy.md#managers
    pub enum Manager {
        Winget, PowerShell, PowerShell7, Apt, Bun, Cargo, Chocolatey, Dnf, Dotnet, Flatpak, Homebrew, Npm, Pacman,
        Pip, Scoop, Snap, Vcpkg,
    }
}

closed_set! {
    /// A scope, from [§request-properties].
    ///
    /// [§request-properties]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.policy.md#request-properties
    pub enum Scope { User, Machine }
}

closed_set! {
    /// An architecture, from [§request-properties].
    ///
    /// [§request-properties]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.policy.md#request-properties
    pub enum Architecture { X86, X64, Arm64, Neutral }
}

closed_set! {
    /// An elevation, from [§request-properties].
    ///
    /// [§request-properties]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.policy.md#request-properties
    pub enum Elevation { NonElevated, Elevated }
}

closed_set! {
    /// An opt-in name, from [§opt-ins], in the order of its table.
    ///
    /// [§opt-ins]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.policy.md#opt-ins
    pub enum OptInName {
        Interactive, SkipHashCheck, CustomInstallLocation, CustomParameters, InstallerArguments, PrePostCommands,
        KillBeforeOperation, UninstallPrevious, NoUpgrade,
    }
}

closed_set! {
    /// How installer arguments combine with the manager's own, from [§opt-ins].
    ///
    /// [§opt-ins]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#opt-ins
    pub enum InstallerArgumentsMode { Append, Replace }
}

closed_set! {
    /// A decision's outcome, from [§def-decision].
    ///
    /// [§def-decision]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#def-decision
    pub enum Outcome { Allow, Deny }
}

closed_set! {
    /// The check that produced a decision, from [§precedence].
    ///
    /// [§precedence]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.policy.md#precedence
    pub enum Check {
        UnreadableRequest, ValidityWindow, InstallLocation, MissingVersion, UntrustedSource, DenyRule,
        UngrantedOptIn, DefaultDeny, AllowRules,
    }
}

closed_set! {
    /// The status of an operation, from [§operations].
    ///
    /// [§operations]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#operations
    pub enum OperationStatus { Starting, Running, Canceling, Completed, Failed, Canceled }
}

impl OperationStatus {
    /// Returns whether the status is terminal, so that it never changes.
    pub fn is_terminal(self) -> bool {
        matches!(self, Self::Completed | Self::Failed | Self::Canceled)
    }
}

closed_set! {
    /// The status in a health response, from [§health].
    ///
    /// [§health]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#health
    pub enum HealthStatus { Ready, Paused }
}

closed_set! {
    /// The state of the policy file, from [§management-state].
    ///
    /// [§management-state]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#management-state
    pub enum PolicyState { Active, Missing, Invalid }
}

closed_set! {
    /// Why the policy file is invalid, from [§management-state].
    ///
    /// [§management-state]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#management-state
    pub enum InvalidReason {
        ReadFailed, UnsupportedPath, InsecureStorage, InvalidDocument, Unconvertible, MonitoringUnavailable,
    }
}

closed_set! {
    /// Why the broker cannot write the policy file, from [§management-state].
    ///
    /// [§management-state]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#management-state
    pub enum ReadOnlyReason {
        MonitoringUnavailable, UnsupportedPath, UnsafePath, InsufficientPermissions, UnsupportedFileSystem,
    }
}

closed_set! {
    /// A policy validation error code, from [§errors].
    ///
    /// [§errors]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.policy.md#errors
    pub enum PolicyErrorCode {
        DocumentTooLarge, MalformedDocument, DuplicateKey, UnsupportedFormatVersion, MissingKey, UnknownKey,
        ConflictingKeys, WrongType, InvalidValue, DuplicateRuleId,
    }
}

closed_set! {
    /// An error code, from [§errors], in the order of its table.
    ///
    /// [§errors]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#errors
    pub enum ErrorCode {
        BrokerBusy, UnknownEndpoint, UnsupportedMediaType, Unauthenticated, AdministratorRequired, RequestTooLarge,
        BadRequest, PolicyUnavailable, RequestIdConflict, NotRunnable, BypassTokenRejected, ProtectedPackage,
        BypassRequestUnreadable, OperationNotFound, StaleStoreToken, PolicyNotWritable, InvalidPolicy,
        RevisionNotHigher, PersistenceFailed, ActivationFailed, InternalError,
    }
}

impl ErrorCode {
    /// Returns the HTTP status of an error response with this code.
    pub fn http_status(self) -> u16 {
        match self {
            Self::BrokerBusy | Self::PolicyUnavailable => 503,
            Self::UnknownEndpoint | Self::OperationNotFound => 404,
            Self::UnsupportedMediaType => 415,
            Self::Unauthenticated => 401,
            Self::AdministratorRequired | Self::BypassTokenRejected => 403,
            Self::RequestTooLarge => 413,
            Self::BadRequest => 400,
            Self::RequestIdConflict | Self::StaleStoreToken | Self::PolicyNotWritable | Self::RevisionNotHigher => 409,
            Self::NotRunnable | Self::ProtectedPackage | Self::BypassRequestUnreadable | Self::InvalidPolicy => 422,
            Self::PersistenceFailed | Self::ActivationFailed | Self::InternalError => 500,
        }
    }
}

#[cfg(test)]
#[allow(clippy::unwrap_used)]
mod tests {
    use super::ErrorCode;

    // oracle: contract policies/CONTRACT.wire.md §errors, through the shared fixture of its code table.
    // Catches a variant the table does not have or one out of the table's order, which reading each fixture row cannot reveal.
    #[test]
    fn error_codes_are_exactly_the_table_in_order() {
        let path = concat!(
            env!("CARGO_MANIFEST_DIR"),
            "/../../test-data/wire-conformance/error-codes.json"
        );
        let fixture: serde_json::Value = serde_json::from_str(&std::fs::read_to_string(path).unwrap()).unwrap();
        let table: Vec<serde_json::Value> = fixture["errorCodes"]
            .as_array()
            .unwrap()
            .iter()
            .map(|row| row["code"].clone())
            .collect();

        let declared: Vec<serde_json::Value> = ErrorCode::ALL
            .iter()
            .map(|code| serde_json::to_value(code).unwrap())
            .collect();

        assert_eq!(declared, table);
    }
}
