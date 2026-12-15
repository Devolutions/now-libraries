//! This module contains `NOW-PROTO` core types definitions.
//!
//! The types are public so that protocols sharing NOW-PROTO's encodings, such as NOW-BROWSER, use
//! one implementation of them.

mod buffer;
mod guid;
mod header;
mod number;
mod status;
mod string;

pub use buffer::NowVarBuf;
pub use guid::NowGuid;
pub use header::{NowHeader, NowMessageClass};
pub use number::VarU32;
pub use status::{NowProtoError, NowStatus, NowStatusError, NowStatusErrorKind};
pub use string::NowVarStr;
