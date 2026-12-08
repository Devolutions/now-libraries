using System.Text.Json.Serialization;

namespace Devolutions.Now.Policy.Api.V2;

// Every enum is a closed set of the 2.0 wire contract. Members are spelled exactly as on the wire,
// and StrictEnumConverter matches them by exact characters only.

/// <summary>A package operation.</summary>
[JsonConverter(typeof(StrictEnumConverter<Operation>))]
public enum Operation
{
    Install,
    Update,
    Uninstall,
}

/// <summary>A package manager identifier.</summary>
[JsonConverter(typeof(StrictEnumConverter<Manager>))]
public enum Manager
{
    Winget,
    PowerShell,
    PowerShell7,
    Apt,
    Bun,
    Cargo,
    Chocolatey,
    Dnf,
    Dotnet,
    Flatpak,
    Homebrew,
    Npm,
    Pacman,
    Pip,
    Scoop,
    Snap,
    Vcpkg,
}

/// <summary>An installation scope.</summary>
[JsonConverter(typeof(StrictEnumConverter<Scope>))]
public enum Scope
{
    User,
    Machine,
}

/// <summary>A package architecture.</summary>
[JsonConverter(typeof(StrictEnumConverter<Architecture>))]
public enum Architecture
{
    X86,
    X64,
    Arm64,
    Neutral,
}

/// <summary>Whether a request runs with administrator rights.</summary>
[JsonConverter(typeof(StrictEnumConverter<Elevation>))]
public enum Elevation
{
    NonElevated,
    Elevated,
}

/// <summary>How installer arguments combine with the arguments the manager passes.</summary>
[JsonConverter(typeof(StrictEnumConverter<InstallerArgumentsMode>))]
public enum InstallerArgumentsMode
{
    Append,
    Replace,
}

/// <summary>The outcome of a decision.</summary>
[JsonConverter(typeof(StrictEnumConverter<Outcome>))]
public enum Outcome
{
    Allow,
    Deny,
}

/// <summary>The check that produced a decision.</summary>
[JsonConverter(typeof(StrictEnumConverter<Check>))]
public enum Check
{
    UnreadableRequest,
    ValidityWindow,
    InstallLocation,
    MissingVersion,
    UntrustedSource,
    DenyRule,
    UngrantedOptIn,
    DefaultDeny,
    AllowRules,
}

/// <summary>An opt-in name, the key a request uses in <c>OptIns</c>.</summary>
[JsonConverter(typeof(StrictEnumConverter<OptInName>))]
public enum OptInName
{
    Interactive,
    SkipHashCheck,
    CustomInstallLocation,
    CustomParameters,
    InstallerArguments,
    PrePostCommands,
    KillBeforeOperation,
    UninstallPrevious,
    NoUpgrade,
}

/// <summary>The status of an operation.</summary>
[JsonConverter(typeof(StrictEnumConverter<OperationStatus>))]
public enum OperationStatus
{
    Starting,
    Running,
    Canceling,
    Completed,
    Failed,
    Canceled,
}

/// <summary>The health of the broker.</summary>
[JsonConverter(typeof(StrictEnumConverter<HealthStatus>))]
public enum HealthStatus
{
    Ready,
    Paused,
}

/// <summary>The state of the policy file.</summary>
[JsonConverter(typeof(StrictEnumConverter<PolicyState>))]
public enum PolicyState
{
    Active,
    Missing,
    Invalid,
}

/// <summary>Why the policy file is invalid.</summary>
[JsonConverter(typeof(StrictEnumConverter<InvalidReason>))]
public enum InvalidReason
{
    ReadFailed,
    UnsupportedPath,
    InsecureStorage,
    InvalidDocument,
    Unconvertible,
    MonitoringUnavailable,
}

/// <summary>Why the broker cannot write the policy file.</summary>
[JsonConverter(typeof(StrictEnumConverter<ReadOnlyReason>))]
public enum ReadOnlyReason
{
    MonitoringUnavailable,
    UnsupportedPath,
    UnsafePath,
    InsufficientPermissions,
    UnsupportedFileSystem,
}

/// <summary>A validation error code of a policy document.</summary>
[JsonConverter(typeof(StrictEnumConverter<PolicyErrorCode>))]
public enum PolicyErrorCode
{
    DocumentTooLarge,
    MalformedDocument,
    DuplicateKey,
    UnsupportedFormatVersion,
    MissingKey,
    UnknownKey,
    ConflictingKeys,
    WrongType,
    InvalidValue,
    DuplicateRuleId,
}

/// <summary>The code of an error response.</summary>
[JsonConverter(typeof(StrictEnumConverter<ErrorCode>))]
public enum ErrorCode
{
    BrokerBusy,
    UnknownEndpoint,
    UnsupportedMediaType,
    Unauthenticated,
    AdministratorRequired,
    RequestTooLarge,
    BadRequest,
    PolicyUnavailable,
    RequestIdConflict,
    NotRunnable,
    BypassTokenRejected,
    ProtectedPackage,
    BypassRequestUnreadable,
    OperationNotFound,
    StaleStoreToken,
    PolicyNotWritable,
    InvalidPolicy,
    RevisionNotHigher,
    PersistenceFailed,
    ActivationFailed,
    InternalError,
}