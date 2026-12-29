//! Handoff class messages: external protocols, sharing, and opening links on the other side.

use alloc::string::String;
use alloc::vec::Vec;

use bitflags::bitflags;
use ironrdp_core::{
    ensure_size, Decode as _, DecodeResult, Encode as _, EncodeResult, IntoOwned as _, ReadCursor, WriteCursor,
};
use now_proto_pdu::{NowMessageClass, NowStatus, NowStatusError};

use crate::wire::{count_size, impl_encode_via_body, read_count, read_str, str_size, write_count, write_str, Body};
use crate::{NowBrowserContext, NowBrowserDecision, NowBrowserMessageClass, NowBrowserOrigin};

/// Message types of the handoff class.
pub struct NowBrowserHandoffMsgKind;

impl NowBrowserHandoffMsgKind {
    pub const OPEN_EXTERNAL_REQ: u8 = 0x01;
    pub const OPEN_EXTERNAL_RSP: u8 = 0x02;
    pub const SHARE_REQ: u8 = 0x03;
    pub const SHARE_RSP: u8 = 0x04;
    pub const OPEN_URL: u8 = 0x05;
}

bitflags! {
    /// Handoff class capabilities.
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
    pub struct NowBrowserHandoffCaps: u32 {
        const EXTERNAL = 0x0000_0001;
        const CLIENT_BROWSER = 0x0000_0002;
        const SHARE = 0x0000_0004;
        const SHARE_FILES = 0x0000_0008;
        const OPEN_URL = 0x0000_0010;
    }
}

/// Kind of external URL handoff.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserExternalKind(pub u8);

impl NowBrowserExternalKind {
    /// A scheme the remote browser does not handle (such as `mailto:` or `tel:`).
    pub const EXTERNAL_PROTOCOL: Self = Self(0x01);
    /// A web link the user chose to open in the client's browser.
    pub const CLIENT_BROWSER: Self = Self(0x02);
}

/// Asks the client to open a URL with a local application.
///
/// NOW-BROWSER: NOW_BROWSER_OPEN_EXTERNAL_REQ_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserOpenExternalReqMsg {
    pub user_gesture: bool,
    pub request_id: u32,
    pub context: NowBrowserContext,
    pub kind: NowBrowserExternalKind,
    pub origin: NowBrowserOrigin,
    pub url: String,
}

impl NowBrowserOpenExternalReqMsg {
    const USER_GESTURE: u16 = 0x0001;
    const FIXED_PART_SIZE: usize = 4 + NowBrowserContext::SIZE + 1;

    pub fn new(
        request_id: u32,
        context: NowBrowserContext,
        kind: NowBrowserExternalKind,
        origin: NowBrowserOrigin,
        url: impl Into<String>,
    ) -> Self {
        Self {
            user_gesture: false,
            request_id,
            context,
            kind,
            origin,
            url: url.into(),
        }
    }

    #[must_use]
    pub fn with_user_gesture(mut self, user_gesture: bool) -> Self {
        self.user_gesture = user_gesture;
        self
    }

    pub(crate) fn decode_body(flags: u16, src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_OPEN_EXTERNAL_REQ_MSG", in: src, size: Self::FIXED_PART_SIZE);
        Ok(Self {
            user_gesture: flags & Self::USER_GESTURE != 0,
            request_id: src.read_u32(),
            context: NowBrowserContext::decode(src)?,
            kind: NowBrowserExternalKind(src.read_u8()),
            origin: NowBrowserOrigin::decode(src)?,
            url: read_str(src)?,
        })
    }
}

impl Body for NowBrowserOpenExternalReqMsg {
    const NAME: &'static str = "NOW_BROWSER_OPEN_EXTERNAL_REQ_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::HANDOFF;
    const KIND: u8 = NowBrowserHandoffMsgKind::OPEN_EXTERNAL_REQ;

    fn flags(&self) -> u16 {
        if self.user_gesture {
            Self::USER_GESTURE
        } else {
            0
        }
    }

    fn body_size(&self) -> usize {
        Self::FIXED_PART_SIZE
            .saturating_add(self.origin.size())
            .saturating_add(str_size(&self.url))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::FIXED_PART_SIZE);
        dst.write_u32(self.request_id);
        self.context.encode(dst)?;
        dst.write_u8(self.kind.0);
        self.origin.encode(dst)?;
        write_str(dst, &self.url)
    }
}

impl_encode_via_body!(NowBrowserOpenExternalReqMsg);

/// Client's answer to a [`NowBrowserOpenExternalReqMsg`].
///
/// NOW-BROWSER: NOW_BROWSER_OPEN_EXTERNAL_RSP_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserOpenExternalRspMsg {
    request_id: u32,
    status: NowStatus<'static>,
    decision: NowBrowserDecision,
}

impl NowBrowserOpenExternalRspMsg {
    pub fn new(request_id: u32, decision: NowBrowserDecision) -> Self {
        Self {
            request_id,
            status: NowStatus::new_success(),
            decision,
        }
    }

    pub fn from_error(request_id: u32, error: impl Into<NowStatusError>) -> Self {
        Self {
            request_id,
            status: NowStatus::new_error(error),
            decision: NowBrowserDecision::Dismiss,
        }
    }

    pub fn to_result(&self) -> Result<(), NowStatusError> {
        self.status.to_result()
    }

    pub fn request_id(&self) -> u32 {
        self.request_id
    }

    pub fn decision(&self) -> NowBrowserDecision {
        self.decision
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_OPEN_EXTERNAL_RSP_MSG", in: src, size: 4);
        let request_id = src.read_u32();
        let status = NowStatus::decode(src)?.into_owned();
        let decision = NowBrowserDecision::decode(src)?;
        Ok(Self {
            request_id,
            status,
            decision,
        })
    }
}

impl Body for NowBrowserOpenExternalRspMsg {
    const NAME: &'static str = "NOW_BROWSER_OPEN_EXTERNAL_RSP_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::HANDOFF;
    const KIND: u8 = NowBrowserHandoffMsgKind::OPEN_EXTERNAL_RSP;

    fn body_size(&self) -> usize {
        5usize.saturating_add(self.status.size())
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: 4);
        dst.write_u32(self.request_id);
        self.status.encode(dst)?;
        ensure_size!(ctx: Self::NAME, in: dst, size: 1);
        dst.write_u8(self.decision.to_u8());
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserOpenExternalRspMsg);

/// Shares data through the client's share sheet (`navigator.share()`).
///
/// NOW-BROWSER: NOW_BROWSER_SHARE_REQ_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserShareReqMsg {
    pub request_id: u32,
    pub context: NowBrowserContext,
    pub origin: NowBrowserOrigin,
    pub title: String,
    pub text: String,
    pub url: String,
    pub files: Vec<u32>,
}

impl NowBrowserShareReqMsg {
    const FIXED_PART_SIZE: usize = 4 + NowBrowserContext::SIZE;

    pub fn new(
        request_id: u32,
        context: NowBrowserContext,
        origin: NowBrowserOrigin,
        title: impl Into<String>,
        text: impl Into<String>,
        url: impl Into<String>,
        files: Vec<u32>,
    ) -> Self {
        Self {
            request_id,
            context,
            origin,
            title: title.into(),
            text: text.into(),
            url: url.into(),
            files,
        }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_SHARE_REQ_MSG", in: src, size: Self::FIXED_PART_SIZE);
        let request_id = src.read_u32();
        let context = NowBrowserContext::decode(src)?;
        let origin = NowBrowserOrigin::decode(src)?;
        let title = read_str(src)?;
        let text = read_str(src)?;
        let url = read_str(src)?;
        let count = read_count(src)?;
        ensure_size!(ctx: "NOW_BROWSER_SHARE_REQ_MSG", in: src, size: count.saturating_mul(4));
        let files = (0..count).map(|_| src.read_u32()).collect();
        Ok(Self {
            request_id,
            context,
            origin,
            title,
            text,
            url,
            files,
        })
    }
}

impl Body for NowBrowserShareReqMsg {
    const NAME: &'static str = "NOW_BROWSER_SHARE_REQ_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::HANDOFF;
    const KIND: u8 = NowBrowserHandoffMsgKind::SHARE_REQ;

    fn body_size(&self) -> usize {
        Self::FIXED_PART_SIZE
            .saturating_add(self.origin.size())
            .saturating_add(str_size(&self.title))
            .saturating_add(str_size(&self.text))
            .saturating_add(str_size(&self.url))
            .saturating_add(count_size(self.files.len()))
            .saturating_add(self.files.len().saturating_mul(4))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::FIXED_PART_SIZE);
        dst.write_u32(self.request_id);
        self.context.encode(dst)?;
        self.origin.encode(dst)?;
        write_str(dst, &self.title)?;
        write_str(dst, &self.text)?;
        write_str(dst, &self.url)?;
        write_count(dst, self.files.len())?;
        ensure_size!(ctx: Self::NAME, in: dst, size: self.files.len().saturating_mul(4));
        for stream_id in &self.files {
            dst.write_u32(*stream_id);
        }
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserShareReqMsg);

/// Client's answer to a [`NowBrowserShareReqMsg`].
///
/// NOW-BROWSER: NOW_BROWSER_SHARE_RSP_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserShareRspMsg {
    request_id: u32,
    status: NowStatus<'static>,
    decision: NowBrowserDecision,
}

impl NowBrowserShareRspMsg {
    pub fn new(request_id: u32, decision: NowBrowserDecision) -> Self {
        Self {
            request_id,
            status: NowStatus::new_success(),
            decision,
        }
    }

    pub fn from_error(request_id: u32, error: impl Into<NowStatusError>) -> Self {
        Self {
            request_id,
            status: NowStatus::new_error(error),
            decision: NowBrowserDecision::Dismiss,
        }
    }

    pub fn to_result(&self) -> Result<(), NowStatusError> {
        self.status.to_result()
    }

    pub fn request_id(&self) -> u32 {
        self.request_id
    }

    pub fn decision(&self) -> NowBrowserDecision {
        self.decision
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_SHARE_RSP_MSG", in: src, size: 4);
        let request_id = src.read_u32();
        let status = NowStatus::decode(src)?.into_owned();
        let decision = NowBrowserDecision::decode(src)?;
        Ok(Self {
            request_id,
            status,
            decision,
        })
    }
}

impl Body for NowBrowserShareRspMsg {
    const NAME: &'static str = "NOW_BROWSER_SHARE_RSP_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::HANDOFF;
    const KIND: u8 = NowBrowserHandoffMsgKind::SHARE_RSP;

    fn body_size(&self) -> usize {
        5usize.saturating_add(self.status.size())
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: 4);
        dst.write_u32(self.request_id);
        self.status.encode(dst)?;
        ensure_size!(ctx: Self::NAME, in: dst, size: 1);
        dst.write_u8(self.decision.to_u8());
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserShareRspMsg);

/// Opens an `http:` or `https:` URL from the client in the remote browser.
///
/// NOW-BROWSER: NOW_BROWSER_OPEN_URL_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserOpenUrlMsg {
    /// Disposition as in [`crate::NowBrowserTabCommandMsg`] (`0` current, `1` foreground tab, `2` background tab, `3` window).
    pub disposition: u8,
    pub url: String,
}

impl NowBrowserOpenUrlMsg {
    pub fn new(disposition: u8, url: impl Into<String>) -> Self {
        Self {
            disposition,
            url: url.into(),
        }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_OPEN_URL_MSG", in: src, size: 1);
        Ok(Self {
            disposition: src.read_u8(),
            url: read_str(src)?,
        })
    }
}

impl Body for NowBrowserOpenUrlMsg {
    const NAME: &'static str = "NOW_BROWSER_OPEN_URL_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::HANDOFF;
    const KIND: u8 = NowBrowserHandoffMsgKind::OPEN_URL;

    fn body_size(&self) -> usize {
        1usize.saturating_add(str_size(&self.url))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: self.body_size());
        dst.write_u8(self.disposition);
        write_str(dst, &self.url)
    }
}

impl_encode_via_body!(NowBrowserOpenUrlMsg);
