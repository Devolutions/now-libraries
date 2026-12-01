//! Closed sets of the wire contract.
//!
//! Each value matches only with its exact characters.

use core::fmt;

use serde::Serialize;

// Derived serde enums also read a unit variant from a one-member object such as `{"Install": null}`,
// so deserialization reads a string only.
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
    };
}

closed_set! {
    /// An operation, from "Request properties" of the policy contract.
    pub enum Operation { Install, Update, Uninstall }
}

closed_set! {
    /// A manager identifier, from "Managers" of the policy contract.
    pub enum Manager {
        Winget, PowerShell, PowerShell7, Apt, Bun, Cargo, Chocolatey, Dnf, Dotnet, Flatpak, Homebrew, Npm, Pacman,
        Pip, Scoop, Snap, Vcpkg,
    }
}

closed_set! {
    /// A scope, from "Request properties" of the policy contract.
    pub enum Scope { User, Machine }
}

closed_set! {
    /// An architecture, from "Request properties" of the policy contract.
    pub enum Architecture { X86, X64, Arm64, Neutral }
}

closed_set! {
    /// An elevation, from "Request properties" of the policy contract.
    pub enum Elevation { NonElevated, Elevated }
}

closed_set! {
    /// An opt-in name, from "Opt-ins" of the policy contract, in the order of its table.
    pub enum OptInName {
        Interactive, SkipHashCheck, CustomInstallLocation, CustomParameters, InstallerArguments, PrePostCommands,
        KillBeforeOperation, UninstallPrevious, NoUpgrade,
    }
}

closed_set! {
    /// How installer arguments combine with the manager's own, from "Opt-ins" of the wire contract.
    pub enum InstallerArgumentsMode { Append, Replace }
}

closed_set! {
    /// A decision's outcome, from "Decision" of the wire contract.
    pub enum Outcome { Allow, Deny }
}

closed_set! {
    /// The check that produced a decision, from "Outcomes and precedence" of the policy contract.
    pub enum Check {
        UnreadableRequest, ValidityWindow, InstallLocation, MissingVersion, UntrustedSource, DenyRule,
        UngrantedOptIn, DefaultDeny, AllowRules,
    }
}

closed_set! {
    /// The status of an operation, from "Operations" of the wire contract.
    pub enum OperationStatus { Starting, Running, Canceling, Completed, Failed, Canceled }
}

impl OperationStatus {
    /// Returns whether the status is terminal, so that it never changes.
    pub fn is_terminal(self) -> bool {
        matches!(self, Self::Completed | Self::Failed | Self::Canceled)
    }
}

closed_set! {
    /// The status in a health response, from "Health" of the wire contract.
    pub enum HealthStatus { Ready, Paused }
}

closed_set! {
    /// The state of the policy file, from "Policy management state" of the wire contract.
    pub enum PolicyState { Active, Missing, Invalid }
}

closed_set! {
    /// Why the policy file is invalid, from "Policy management state" of the wire contract.
    pub enum InvalidReason {
        ReadFailed, UnsupportedPath, InsecureStorage, InvalidDocument, Unconvertible, MonitoringUnavailable,
    }
}

closed_set! {
    /// Why the broker cannot write the policy file, from "Policy management state" of the wire contract.
    pub enum ReadOnlyReason {
        MonitoringUnavailable, UnsupportedPath, UnsafePath, InsufficientPermissions, UnsupportedFileSystem,
    }
}

closed_set! {
    /// A policy validation error code, from "Validation errors" of the policy contract.
    pub enum PolicyErrorCode {
        DocumentTooLarge, MalformedDocument, DuplicateKey, UnsupportedFormatVersion, MissingKey, UnknownKey,
        ConflictingKeys, WrongType, InvalidValue, DuplicateRuleId,
    }
}

closed_set! {
    /// An error code, from "Errors" of the wire contract, in the order of its table.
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
