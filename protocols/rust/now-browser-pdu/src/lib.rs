#![doc = include_str!("../README.md")]
#![no_std]

extern crate alloc;

pub use now_proto_pdu;

mod channel;
mod common;
mod message;
mod prompt;
mod wire;

pub use channel::*;
pub use common::*;
pub use message::*;
pub use prompt::*;

/// The name of the dynamic virtual channel NOW-BROWSER runs on.
pub const CHANNEL_NAME: &str = "Devolutions::Now::Browser";
