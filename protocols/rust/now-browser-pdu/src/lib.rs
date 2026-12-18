#![doc = include_str!("../README.md")]
#![no_std]

extern crate alloc;

pub use now_proto_pdu;

mod channel;
mod common;
mod download;
mod message;
mod prompt;
mod tab;
mod wire;

pub use channel::*;
pub use common::*;
pub use download::*;
pub use message::*;
pub use prompt::*;
pub use tab::*;

/// The name of the dynamic virtual channel NOW-BROWSER runs on.
pub const CHANNEL_NAME: &str = "Devolutions::Now::Browser";
