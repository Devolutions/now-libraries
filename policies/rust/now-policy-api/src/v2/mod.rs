//! The 2.0 wire types of the package broker.
//!
//! Each type is one message or nested object of [`CONTRACT.wire.md`], and the item documentation links the section that defines it.
//!
//! Deserializing a request rejects exactly what the contract makes `BadRequest` when it reads the body's text, such as with `serde_json::from_slice`; reading it through `serde_json::Value` first loses repeated keys.
//! Deserializing a response ignores members the contract does not define and rejects a response it does not allow.
//! Serializing validates nothing.
//!
//! [`CONTRACT.wire.md`]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md

// UNTESTED: nothing in `v2` names an item of `v1`, so a later release can delete `v1/` and its re-export.
// No test checks it.
// When changing `v2`, check that it names no `v1` path, and no `crate::` or `super::` path that leaves `v2`, since the crate root re-exports `v1`.
#[macro_use]
mod object;

mod endpoint;
mod enums;
mod request;
mod response;
mod value;

pub use endpoint::*;
pub use enums::*;
pub use request::*;
pub use response::*;
pub use value::*;

/// The name of the broker's named pipe, without the `\\.\pipe\` prefix ([§transport]).
///
/// [§transport]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#transport
pub const PIPE_NAME: &str = "Devolutions.Now.PackageBroker.v1";

/// The full path of the broker's named pipe ([§transport]).
///
/// [§transport]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#transport
pub const PIPE_PATH: &str = r"\\.\pipe\Devolutions.Now.PackageBroker.v1";

/// The prefix of an operation's event channel pipe, which `EventPipe` completes ([§event-channel]).
///
/// [§event-channel]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#event-channel
pub const EVENT_PIPE_PREFIX: &str = r"\\.\pipe\";

/// The header that carries a bypass token ([§bypass]).
///
/// [§bypass]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#bypass
pub const BYPASS_TOKEN_HEADER: &str = "X-Devolutions-Bypass-Token";
