//! Download class messages: download progress, actions and removal.

use alloc::string::String;

use bitflags::bitflags;
use ironrdp_core::{ensure_size, DecodeResult, EncodeResult, ReadCursor, WriteCursor};
use now_proto_pdu::NowMessageClass;

use crate::wire::{impl_encode_via_body, read_str, str_size, write_str, Body};
use crate::{NowBrowserMessageClass, NowBrowserOrigin};

/// Message types of the download class.
pub struct NowBrowserDownloadMsgKind;

impl NowBrowserDownloadMsgKind {
    pub const STATE: u8 = 0x01;
    pub const ACTION: u8 = 0x02;
    pub const REMOVED: u8 = 0x03;
}

bitflags! {
    /// Download class capabilities.
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
    pub struct NowBrowserDownloadCaps: u32 {
        /// The client shows download progress and offers download actions.
        const STATE = 0x0000_0001;
        /// Finished downloads are pushed to the client, which stores them where its user chooses.
        /// Needs the transfer class's push capability.
        const DELIVER = 0x0000_0002;
        /// The client asks its user to keep or discard dangerous downloads.
        const DANGER = 0x0000_0004;
    }
}

/// Where a download stands.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserDownloadState(pub u8);

impl NowBrowserDownloadState {
    pub const IN_PROGRESS: Self = Self(0);
    pub const PAUSED: Self = Self(1);
    pub const COMPLETE: Self = Self(2);
    pub const CANCELLED: Self = Self(3);
    pub const FAILED: Self = Self(4);
    /// Waiting for the user to keep or discard the download.
    pub const WAITING: Self = Self(5);
}

/// Why a download may be dangerous.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserDownloadDanger(pub u8);

impl NowBrowserDownloadDanger {
    pub const SAFE: Self = Self(0);
    pub const DANGEROUS_FILE_TYPE: Self = Self(1);
    pub const KNOWN_MALICIOUS: Self = Self(2);
    pub const UNCOMMON: Self = Self(3);
    pub const BLOCKED_BY_POLICY: Self = Self(4);
    /// An encrypted archive the browser could not scan.
    pub const ENCRYPTED_ARCHIVE: Self = Self(5);
}

/// Announces a download or reports its progress.
///
/// NOW-BROWSER: NOW_BROWSER_DOWNLOAD_STATE_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserDownloadStateMsg {
    pub download_id: u32,
    /// The tab that started the download, or 0.
    pub tab_id: u32,
    pub state: NowBrowserDownloadState,
    pub danger: NowBrowserDownloadDanger,
    /// Bytes received.
    pub received: u64,
    /// The total size in bytes, or [`Self::UNKNOWN_TOTAL`].
    pub total: u64,
    /// The pushed stream delivering the file, once it is open; otherwise 0.
    pub stream_id: u32,
    pub file_name: String,
    /// The origin the file came from.
    pub origin: NowBrowserOrigin,
    /// The server's warning in the negotiated language, empty when safe.
    pub danger_text: String,
}

impl NowBrowserDownloadStateMsg {
    const FIXED_PART_SIZE: usize = 30;

    /// The `total` of a download whose size is unknown.
    pub const UNKNOWN_TOTAL: u64 = u64::MAX;

    /// A safe download in progress with nothing received, of unknown size, started by no tab.
    pub fn new(download_id: u32, file_name: impl Into<String>, origin: NowBrowserOrigin) -> Self {
        Self {
            download_id,
            tab_id: 0,
            state: NowBrowserDownloadState::IN_PROGRESS,
            danger: NowBrowserDownloadDanger::SAFE,
            received: 0,
            total: Self::UNKNOWN_TOTAL,
            stream_id: 0,
            file_name: file_name.into(),
            origin,
            danger_text: String::new(),
        }
    }

    /// The total size in bytes, `None` if unknown.
    pub fn known_total(&self) -> Option<u64> {
        (self.total != Self::UNKNOWN_TOTAL).then_some(self.total)
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_DOWNLOAD_STATE_MSG", in: src, size: Self::FIXED_PART_SIZE);
        Ok(Self {
            download_id: src.read_u32(),
            tab_id: src.read_u32(),
            state: NowBrowserDownloadState(src.read_u8()),
            danger: NowBrowserDownloadDanger(src.read_u8()),
            received: src.read_u64(),
            total: src.read_u64(),
            stream_id: src.read_u32(),
            file_name: read_str(src)?,
            origin: NowBrowserOrigin::decode(src)?,
            danger_text: read_str(src)?,
        })
    }
}

impl Body for NowBrowserDownloadStateMsg {
    const NAME: &'static str = "NOW_BROWSER_DOWNLOAD_STATE_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::DOWNLOAD;
    const KIND: u8 = NowBrowserDownloadMsgKind::STATE;

    fn body_size(&self) -> usize {
        Self::FIXED_PART_SIZE
            .saturating_add(str_size(&self.file_name))
            .saturating_add(self.origin.size())
            .saturating_add(str_size(&self.danger_text))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: self.body_size());
        dst.write_u32(self.download_id);
        dst.write_u32(self.tab_id);
        dst.write_u8(self.state.0);
        dst.write_u8(self.danger.0);
        dst.write_u64(self.received);
        dst.write_u64(self.total);
        dst.write_u32(self.stream_id);
        write_str(dst, &self.file_name)?;
        self.origin.encode(dst)?;
        write_str(dst, &self.danger_text)
    }
}

impl_encode_via_body!(NowBrowserDownloadStateMsg);

/// What a [`NowBrowserDownloadActionMsg`] asks.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserDownloadAction(pub u8);

impl NowBrowserDownloadAction {
    pub const PAUSE: Self = Self(0);
    pub const RESUME: Self = Self(1);
    pub const CANCEL: Self = Self(2);
    /// Keep a dangerous download.
    pub const KEEP: Self = Self(3);
    /// Discard a dangerous download.
    pub const DISCARD: Self = Self(4);
    /// Push the download to the client now.
    pub const DELIVER: Self = Self(5);
    /// Remove the download from the list.
    pub const REMOVE: Self = Self(6);
}

/// Asks the server to act on a download.
///
/// NOW-BROWSER: NOW_BROWSER_DOWNLOAD_ACTION_MSG
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserDownloadActionMsg {
    pub download_id: u32,
    pub action: NowBrowserDownloadAction,
}

impl NowBrowserDownloadActionMsg {
    const SIZE: usize = 5;

    pub fn new(download_id: u32, action: NowBrowserDownloadAction) -> Self {
        Self { download_id, action }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_DOWNLOAD_ACTION_MSG", in: src, size: Self::SIZE);
        Ok(Self {
            download_id: src.read_u32(),
            action: NowBrowserDownloadAction(src.read_u8()),
        })
    }
}

impl Body for NowBrowserDownloadActionMsg {
    const NAME: &'static str = "NOW_BROWSER_DOWNLOAD_ACTION_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::DOWNLOAD;
    const KIND: u8 = NowBrowserDownloadMsgKind::ACTION;

    fn body_size(&self) -> usize {
        Self::SIZE
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::SIZE);
        dst.write_u32(self.download_id);
        dst.write_u8(self.action.0);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserDownloadActionMsg);

/// Reports that a download left the server's list.
///
/// NOW-BROWSER: NOW_BROWSER_DOWNLOAD_REMOVED_MSG
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserDownloadRemovedMsg {
    pub download_id: u32,
}

impl NowBrowserDownloadRemovedMsg {
    const SIZE: usize = 4;

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_DOWNLOAD_REMOVED_MSG", in: src, size: Self::SIZE);
        Ok(Self {
            download_id: src.read_u32(),
        })
    }
}

impl Body for NowBrowserDownloadRemovedMsg {
    const NAME: &'static str = "NOW_BROWSER_DOWNLOAD_REMOVED_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::DOWNLOAD;
    const KIND: u8 = NowBrowserDownloadMsgKind::REMOVED;

    fn body_size(&self) -> usize {
        Self::SIZE
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::SIZE);
        dst.write_u32(self.download_id);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserDownloadRemovedMsg);
