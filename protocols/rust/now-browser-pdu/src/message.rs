//! Message dispatch by class and type.

use alloc::vec::Vec;

use ironrdp_core::{
    ensure_size, invalid_field_err, Decode, DecodeResult, Encode, EncodeResult, IntoOwned as _, ReadCursor, WriteCursor,
};
use now_proto_pdu::{
    NowChannelCloseMsg, NowChannelHeartbeatMsg, NowChannelMsgKind, NowHeader, NowMessageClass, OwnedNowChannelCloseMsg,
};

use crate::{
    NowBrowserCancelMsg, NowBrowserCapsetMsg, NowBrowserChannelMsgKind, NowBrowserDownloadActionMsg,
    NowBrowserDownloadMsgKind, NowBrowserDownloadRemovedMsg, NowBrowserDownloadStateMsg, NowBrowserOmniboxQueryMsg,
    NowBrowserOmniboxResultMsg, NowBrowserPromptCancelMsg, NowBrowserPromptMsgKind, NowBrowserPromptReqMsg,
    NowBrowserPromptRspMsg, NowBrowserResyncMsg, NowBrowserTabClosedMsg, NowBrowserTabCommandMsg,
    NowBrowserTabFindResultMsg, NowBrowserTabFullscreenMsg, NowBrowserTabHistoryReqMsg, NowBrowserTabHistoryRspMsg,
    NowBrowserTabIndicatorsMsg, NowBrowserTabMsgKind, NowBrowserTabStateMsg, NowBrowserTabStatusTextMsg,
};

/// NOW-BROWSER message classes. Their values do not overlap NOW-PROTO's.
pub struct NowBrowserMessageClass;

impl NowBrowserMessageClass {
    pub const CHANNEL: NowMessageClass = NowMessageClass(0x20);
    pub const TAB: NowMessageClass = NowMessageClass(0x21);
    pub const PROMPT: NowMessageClass = NowMessageClass(0x22);
    pub const POPUP: NowMessageClass = NowMessageClass(0x23);
    pub const PICKER: NowMessageClass = NowMessageClass(0x24);
    pub const TRANSFER: NowMessageClass = NowMessageClass(0x25);
    pub const DOWNLOAD: NowMessageClass = NowMessageClass(0x26);
    pub const NOTIFICATION: NowMessageClass = NowMessageClass(0x27);
    pub const HANDOFF: NowMessageClass = NowMessageClass(0x28);
    pub const MEDIA: NowMessageClass = NowMessageClass(0x29);
    pub const ENV: NowMessageClass = NowMessageClass(0x2A);
    pub const TEXT: NowMessageClass = NowMessageClass(0x2B);
    pub const CRED: NowMessageClass = NowMessageClass(0x2C);
}

/// A message of the "Devolutions::Now::Browser" channel.
#[derive(Debug, Clone, PartialEq, Eq)]
pub enum NowBrowserMessage {
    /// NOW-PROTO's channel heartbeat, reused unchanged.
    Heartbeat(NowChannelHeartbeatMsg),
    /// NOW-PROTO's channel close, reused unchanged.
    Close(OwnedNowChannelCloseMsg),
    Capset(NowBrowserCapsetMsg),
    Resync(NowBrowserResyncMsg),
    Cancel(NowBrowserCancelMsg),
    TabState(NowBrowserTabStateMsg),
    TabClosed(NowBrowserTabClosedMsg),
    TabCommand(NowBrowserTabCommandMsg),
    TabIndicators(NowBrowserTabIndicatorsMsg),
    TabFullscreen(NowBrowserTabFullscreenMsg),
    TabStatusText(NowBrowserTabStatusTextMsg),
    TabFindResult(NowBrowserTabFindResultMsg),
    TabHistoryReq(NowBrowserTabHistoryReqMsg),
    TabHistoryRsp(NowBrowserTabHistoryRspMsg),
    OmniboxQuery(NowBrowserOmniboxQueryMsg),
    OmniboxResult(NowBrowserOmniboxResultMsg),
    PromptReq(NowBrowserPromptReqMsg),
    PromptRsp(NowBrowserPromptRspMsg),
    PromptCancel(NowBrowserPromptCancelMsg),
    DownloadState(NowBrowserDownloadStateMsg),
    DownloadAction(NowBrowserDownloadActionMsg),
    DownloadRemoved(NowBrowserDownloadRemovedMsg),
    /// A message this crate does not model, kept as encoded so a receiver can ignore it. NOW-PROTO's
    /// channel capset, which this channel forbids, is a decode error instead.
    Unknown {
        class: NowMessageClass,
        kind: u8,
        flags: u16,
        body: Vec<u8>,
    },
}

impl NowBrowserMessage {
    const NAME: &'static str = "NOW_BROWSER_MSG";

    /// Decodes the message `frame` holds, header included, whose header is `header` and body `body`.
    fn decode_frame(header: &NowHeader, frame: &[u8], body: &[u8]) -> DecodeResult<Self> {
        let src = &mut ReadCursor::new(body);
        let message = match (header.class, header.kind) {
            (NowMessageClass::CHANNEL, kind) if kind == NowChannelMsgKind::CAPSET.0 => {
                return Err(invalid_field_err!(
                    "msgType",
                    "NOW_CHANNEL_CAPSET_MSG is not allowed on this channel"
                ));
            }
            (NowMessageClass::CHANNEL, kind) if kind == NowChannelMsgKind::HEARTBEAT.0 => {
                Self::Heartbeat(NowChannelHeartbeatMsg::default())
            }
            (NowMessageClass::CHANNEL, kind) if kind == NowChannelMsgKind::CLOSE.0 => {
                // NOW-PROTO's own decoder keeps the status exactly as sent.
                Self::Close(NowChannelCloseMsg::decode(&mut ReadCursor::new(frame))?.into_owned())
            }
            (NowBrowserMessageClass::CHANNEL, NowBrowserChannelMsgKind::CAPSET) => {
                Self::Capset(NowBrowserCapsetMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::CHANNEL, NowBrowserChannelMsgKind::RESYNC) => Self::Resync(NowBrowserResyncMsg),
            (NowBrowserMessageClass::CHANNEL, NowBrowserChannelMsgKind::CANCEL) => {
                Self::Cancel(NowBrowserCancelMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::TAB, NowBrowserTabMsgKind::STATE) => {
                Self::TabState(NowBrowserTabStateMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::TAB, NowBrowserTabMsgKind::CLOSED) => {
                Self::TabClosed(NowBrowserTabClosedMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::TAB, NowBrowserTabMsgKind::COMMAND) => {
                Self::TabCommand(NowBrowserTabCommandMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::TAB, NowBrowserTabMsgKind::INDICATORS) => {
                Self::TabIndicators(NowBrowserTabIndicatorsMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::TAB, NowBrowserTabMsgKind::FULLSCREEN) => {
                Self::TabFullscreen(NowBrowserTabFullscreenMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::TAB, NowBrowserTabMsgKind::STATUS_TEXT) => {
                Self::TabStatusText(NowBrowserTabStatusTextMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::TAB, NowBrowserTabMsgKind::FIND_RESULT) => {
                Self::TabFindResult(NowBrowserTabFindResultMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::TAB, NowBrowserTabMsgKind::HISTORY_REQ) => {
                Self::TabHistoryReq(NowBrowserTabHistoryReqMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::TAB, NowBrowserTabMsgKind::HISTORY_RSP) => {
                Self::TabHistoryRsp(NowBrowserTabHistoryRspMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::TAB, NowBrowserTabMsgKind::OMNIBOX_QUERY) => {
                Self::OmniboxQuery(NowBrowserOmniboxQueryMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::TAB, NowBrowserTabMsgKind::OMNIBOX_RESULT) => {
                Self::OmniboxResult(NowBrowserOmniboxResultMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::PROMPT, NowBrowserPromptMsgKind::REQ) => {
                Self::PromptReq(NowBrowserPromptReqMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::PROMPT, NowBrowserPromptMsgKind::RSP) => {
                Self::PromptRsp(NowBrowserPromptRspMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::PROMPT, NowBrowserPromptMsgKind::CANCEL) => {
                Self::PromptCancel(NowBrowserPromptCancelMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::DOWNLOAD, NowBrowserDownloadMsgKind::STATE) => {
                Self::DownloadState(NowBrowserDownloadStateMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::DOWNLOAD, NowBrowserDownloadMsgKind::ACTION) => {
                Self::DownloadAction(NowBrowserDownloadActionMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::DOWNLOAD, NowBrowserDownloadMsgKind::REMOVED) => {
                Self::DownloadRemoved(NowBrowserDownloadRemovedMsg::decode_body(src)?)
            }
            (class, kind) => Self::Unknown {
                class,
                kind,
                flags: header.flags,
                body: body.to_vec(),
            },
        };
        Ok(message)
    }
}

impl Encode for NowBrowserMessage {
    fn encode(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        match self {
            Self::Heartbeat(message) => message.encode(dst),
            Self::Close(message) => message.encode(dst),
            Self::Capset(message) => message.encode(dst),
            Self::Resync(message) => message.encode(dst),
            Self::Cancel(message) => message.encode(dst),
            Self::TabState(message) => message.encode(dst),
            Self::TabClosed(message) => message.encode(dst),
            Self::TabCommand(message) => message.encode(dst),
            Self::TabIndicators(message) => message.encode(dst),
            Self::TabFullscreen(message) => message.encode(dst),
            Self::TabStatusText(message) => message.encode(dst),
            Self::TabFindResult(message) => message.encode(dst),
            Self::TabHistoryReq(message) => message.encode(dst),
            Self::TabHistoryRsp(message) => message.encode(dst),
            Self::OmniboxQuery(message) => message.encode(dst),
            Self::OmniboxResult(message) => message.encode(dst),
            Self::PromptReq(message) => message.encode(dst),
            Self::PromptRsp(message) => message.encode(dst),
            Self::PromptCancel(message) => message.encode(dst),
            Self::DownloadState(message) => message.encode(dst),
            Self::DownloadAction(message) => message.encode(dst),
            Self::DownloadRemoved(message) => message.encode(dst),
            Self::Unknown {
                class,
                kind,
                flags,
                body,
            } => {
                let header = NowHeader {
                    size: u32::try_from(body.len()).map_err(|_| invalid_field_err!("msgSize", "message too large"))?,
                    class: *class,
                    kind: *kind,
                    flags: *flags,
                };
                ensure_size!(ctx: Self::NAME, in: dst, size: self.size());
                header.encode(dst)?;
                dst.write_slice(body);
                Ok(())
            }
        }
    }

    fn name(&self) -> &'static str {
        match self {
            Self::Heartbeat(message) => message.name(),
            Self::Close(message) => message.name(),
            Self::Capset(message) => message.name(),
            Self::Resync(message) => message.name(),
            Self::Cancel(message) => message.name(),
            Self::TabState(message) => message.name(),
            Self::TabClosed(message) => message.name(),
            Self::TabCommand(message) => message.name(),
            Self::TabIndicators(message) => message.name(),
            Self::TabFullscreen(message) => message.name(),
            Self::TabStatusText(message) => message.name(),
            Self::TabFindResult(message) => message.name(),
            Self::TabHistoryReq(message) => message.name(),
            Self::TabHistoryRsp(message) => message.name(),
            Self::OmniboxQuery(message) => message.name(),
            Self::OmniboxResult(message) => message.name(),
            Self::PromptReq(message) => message.name(),
            Self::PromptRsp(message) => message.name(),
            Self::PromptCancel(message) => message.name(),
            Self::DownloadState(message) => message.name(),
            Self::DownloadAction(message) => message.name(),
            Self::DownloadRemoved(message) => message.name(),
            Self::Unknown { .. } => Self::NAME,
        }
    }

    fn size(&self) -> usize {
        match self {
            Self::Heartbeat(message) => message.size(),
            Self::Close(message) => message.size(),
            Self::Capset(message) => message.size(),
            Self::Resync(message) => message.size(),
            Self::Cancel(message) => message.size(),
            Self::TabState(message) => message.size(),
            Self::TabClosed(message) => message.size(),
            Self::TabCommand(message) => message.size(),
            Self::TabIndicators(message) => message.size(),
            Self::TabFullscreen(message) => message.size(),
            Self::TabStatusText(message) => message.size(),
            Self::TabFindResult(message) => message.size(),
            Self::TabHistoryReq(message) => message.size(),
            Self::TabHistoryRsp(message) => message.size(),
            Self::OmniboxQuery(message) => message.size(),
            Self::OmniboxResult(message) => message.size(),
            Self::PromptReq(message) => message.size(),
            Self::PromptRsp(message) => message.size(),
            Self::PromptCancel(message) => message.size(),
            Self::DownloadState(message) => message.size(),
            Self::DownloadAction(message) => message.size(),
            Self::DownloadRemoved(message) => message.size(),
            Self::Unknown { body, .. } => NowHeader::FIXED_PART_SIZE.saturating_add(body.len()),
        }
    }
}

impl Decode<'_> for NowBrowserMessage {
    /// Decodes one message. Fields a newer minor version appends to a known message are skipped.
    fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        let frame = src.remaining();
        let header = NowHeader::decode(src)?;
        let size =
            usize::try_from(header.size).map_err(|_| invalid_field_err!("msgSize", "message size does not fit"))?;
        ensure_size!(ctx: Self::NAME, in: src, size: size);
        let body = src.read_slice(size);
        let frame = frame
            .get(..NowHeader::FIXED_PART_SIZE.saturating_add(size))
            .ok_or_else(|| invalid_field_err!("msgSize", "message size does not fit"))?;
        Self::decode_frame(&header, frame, body)
    }
}

macro_rules! impl_from_message {
    ($variant:ident, $ty:ty) => {
        impl From<$ty> for NowBrowserMessage {
            fn from(message: $ty) -> Self {
                Self::$variant(message)
            }
        }
    };
}

impl_from_message!(Heartbeat, NowChannelHeartbeatMsg);
impl_from_message!(Close, OwnedNowChannelCloseMsg);
impl_from_message!(Capset, NowBrowserCapsetMsg);
impl_from_message!(Resync, NowBrowserResyncMsg);
impl_from_message!(Cancel, NowBrowserCancelMsg);
impl_from_message!(TabState, NowBrowserTabStateMsg);
impl_from_message!(TabClosed, NowBrowserTabClosedMsg);
impl_from_message!(TabCommand, NowBrowserTabCommandMsg);
impl_from_message!(TabIndicators, NowBrowserTabIndicatorsMsg);
impl_from_message!(TabFullscreen, NowBrowserTabFullscreenMsg);
impl_from_message!(TabStatusText, NowBrowserTabStatusTextMsg);
impl_from_message!(TabFindResult, NowBrowserTabFindResultMsg);
impl_from_message!(TabHistoryReq, NowBrowserTabHistoryReqMsg);
impl_from_message!(TabHistoryRsp, NowBrowserTabHistoryRspMsg);
impl_from_message!(OmniboxQuery, NowBrowserOmniboxQueryMsg);
impl_from_message!(OmniboxResult, NowBrowserOmniboxResultMsg);
impl_from_message!(PromptReq, NowBrowserPromptReqMsg);
impl_from_message!(PromptRsp, NowBrowserPromptRspMsg);
impl_from_message!(PromptCancel, NowBrowserPromptCancelMsg);
impl_from_message!(DownloadState, NowBrowserDownloadStateMsg);
impl_from_message!(DownloadAction, NowBrowserDownloadActionMsg);
impl_from_message!(DownloadRemoved, NowBrowserDownloadRemovedMsg);
