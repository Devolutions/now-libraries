#![doc = include_str!("../README.md")]
#![no_std]

extern crate alloc;

pub use now_proto_pdu;

mod channel;
mod common;
mod credential;
mod download;
mod env;
mod handoff;
mod media;
mod message;
mod notification;
mod picker;
mod popup;
mod prompt;
mod tab;
mod text_input;
mod transfer;
mod wire;

pub use channel::*;
pub use common::*;
pub use credential::*;
pub use download::*;
pub use env::*;
pub use handoff::*;
pub use media::*;
pub use message::*;
pub use notification::*;
pub use picker::*;
pub use popup::*;
pub use prompt::*;
pub use tab::*;
pub use text_input::*;
pub use transfer::*;

/// The name of the dynamic virtual channel NOW-BROWSER runs on.
pub const CHANNEL_NAME: &str = "Devolutions::Now::Browser";
