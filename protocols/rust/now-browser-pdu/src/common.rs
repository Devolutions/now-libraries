//! Structures several message classes use.

use alloc::string::String;

use ironrdp_core::{ensure_size, invalid_field_err, DecodeResult, EncodeResult, ReadCursor, WriteCursor};

use crate::wire::{read_str, str_size, write_str};

/// The bit set in identifiers the client allocates, so that they never collide with the server's.
///
/// NOW-BROWSER: NOW_BROWSER_ID
pub const CLIENT_ALLOCATED_ID: u32 = 0x8000_0000;

/// The tab and document a message belongs to.
///
/// NOW-BROWSER: NOW_BROWSER_CONTEXT
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct NowBrowserContext {
    pub tab_id: u32,
    /// Changes with every cross-document navigation of the tab, so a request naming an earlier
    /// document is stale.
    pub document_id: u32,
}

impl NowBrowserContext {
    pub(crate) const SIZE: usize = 8;

    pub(crate) fn encode(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: "NOW_BROWSER_CONTEXT", in: dst, size: Self::SIZE);
        dst.write_u32(self.tab_id);
        dst.write_u32(self.document_id);
        Ok(())
    }

    pub(crate) fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_CONTEXT", in: src, size: Self::SIZE);
        Ok(Self {
            tab_id: src.read_u32(),
            document_id: src.read_u32(),
        })
    }
}

/// A web origin as the server computed it.
///
/// NOW-BROWSER: NOW_BROWSER_ORIGIN
#[derive(Debug, Clone, PartialEq, Eq, Default)]
pub struct NowBrowserOrigin {
    /// The origin's ASCII serialization, such as `https://example.com`, for use as a key; `null` for an
    /// opaque origin, and empty where a field allows no origin.
    pub serialized: String,
    /// The text to show the user for the origin.
    pub display: String,
}

impl NowBrowserOrigin {
    pub fn new(serialized: impl Into<String>, display: impl Into<String>) -> Self {
        Self {
            serialized: serialized.into(),
            display: display.into(),
        }
    }

    /// The serialization every opaque origin shares, such as a sandboxed frame's or a `data:` URL's.
    pub const OPAQUE: &'static str = "null";

    pub fn is_empty(&self) -> bool {
        self.serialized.is_empty() && self.display.is_empty()
    }

    /// Whether this is an opaque origin. All opaque origins serialize alike, so one never keys a
    /// stored choice or credential.
    pub fn is_opaque(&self) -> bool {
        self.serialized == Self::OPAQUE
    }

    /// Whether the origin identifies a site, so that choices and credentials may be stored for it:
    /// it is neither empty nor opaque.
    pub fn identifies_site(&self) -> bool {
        !self.serialized.is_empty() && !self.is_opaque()
    }

    pub(crate) fn size(&self) -> usize {
        str_size(&self.serialized).saturating_add(str_size(&self.display))
    }

    pub(crate) fn encode(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        write_str(dst, &self.serialized)?;
        write_str(dst, &self.display)
    }

    pub(crate) fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        Ok(Self {
            serialized: read_str(src)?,
            display: read_str(src)?,
        })
    }
}

/// A rectangle in remote desktop coordinates, in pixels.
///
/// NOW-BROWSER: NOW_BROWSER_RECT
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct NowBrowserRect {
    /// The left edge.
    pub x: i32,
    /// The top edge.
    pub y: i32,
    pub width: u32,
    pub height: u32,
}

impl NowBrowserRect {
    pub(crate) const SIZE: usize = 16;

    pub fn new(x: i32, y: i32, width: u32, height: u32) -> Self {
        Self { x, y, width, height }
    }

    pub(crate) fn encode(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: "NOW_BROWSER_RECT", in: dst, size: Self::SIZE);
        dst.write_i32(self.x);
        dst.write_i32(self.y);
        dst.write_u32(self.width);
        dst.write_u32(self.height);
        Ok(())
    }

    pub(crate) fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_RECT", in: src, size: Self::SIZE);
        Ok(Self {
            x: src.read_i32(),
            y: src.read_i32(),
            width: src.read_u32(),
            height: src.read_u32(),
        })
    }
}

/// An answer to a question the user was asked.
///
/// NOW-BROWSER: NOW_BROWSER_DECISION
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum NowBrowserDecision {
    /// The user closed the question without answering.
    Dismiss,
    Allow,
    Deny,
}

impl NowBrowserDecision {
    pub(crate) fn to_u8(self) -> u8 {
        match self {
            Self::Dismiss => 0,
            Self::Allow => 1,
            Self::Deny => 2,
        }
    }

    pub(crate) fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_DECISION", in: src, size: 1);
        match src.read_u8() {
            0 => Ok(Self::Dismiss),
            1 => Ok(Self::Allow),
            2 => Ok(Self::Deny),
            _ => Err(invalid_field_err!("decision", "unknown decision")),
        }
    }
}
