//! Data models for the Devolutions NOW package broker API.
//!
//! [`v2`] holds the 2.0 wire types of `policies/CONTRACT.wire.md`.
//! [`v1`] holds the earlier encoding and is re-exported at the crate root.

pub mod v1;
pub mod v2;

pub use v1::*;
