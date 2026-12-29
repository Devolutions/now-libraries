//! Media class messages: media session metadata and system media controls.

use alloc::string::String;

use bitflags::bitflags;
use ironrdp_core::{ensure_size, DecodeResult, EncodeResult, ReadCursor, WriteCursor};
use now_proto_pdu::NowMessageClass;

use crate::wire::{impl_encode_via_body, read_str, str_size, write_str, Body};
use crate::{NowBrowserF64, NowBrowserMessageClass};

bitflags! {
    /// Media class capabilities.
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
    pub struct NowBrowserMediaCaps: u32 {
        const SESSION = 0x0000_0001;
    }
}

/// Playback state reported in [`NowBrowserMediaSessionMsg`].
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct NowBrowserPlaybackState(pub u8);

impl NowBrowserPlaybackState {
    pub const NONE: Self = Self(0);
    pub const PAUSED: Self = Self(1);
    pub const PLAYING: Self = Self(2);
}

/// Action value of [`NowBrowserMediaActionMsg`].
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserMediaAction(pub u8);

impl NowBrowserMediaAction {
    pub const PLAY: Self = Self(0);
    pub const PAUSE: Self = Self(1);
    pub const STOP: Self = Self(2);
    pub const PREVIOUS_TRACK: Self = Self(3);
    pub const NEXT_TRACK: Self = Self(4);
    pub const SEEK_BACKWARD: Self = Self(5);
    pub const SEEK_FORWARD: Self = Self(6);
    pub const SEEK_TO: Self = Self(7);
    pub const SKIP_AD: Self = Self(8);
    pub const TOGGLE_MICROPHONE: Self = Self(9);
    pub const TOGGLE_CAMERA: Self = Self(10);
    pub const HANG_UP: Self = Self(11);
}

bitflags! {
    /// Bitmask of actions supported by a media session (`1 << action`).
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default)]
    pub struct NowBrowserMediaActionMask: u32 {
        const PLAY = 1 << 0;
        const PAUSE = 1 << 1;
        const STOP = 1 << 2;
        const PREVIOUS_TRACK = 1 << 3;
        const NEXT_TRACK = 1 << 4;
        const SEEK_BACKWARD = 1 << 5;
        const SEEK_FORWARD = 1 << 6;
        const SEEK_TO = 1 << 7;
        const SKIP_AD = 1 << 8;
        const TOGGLE_MICROPHONE = 1 << 9;
        const TOGGLE_CAMERA = 1 << 10;
        const HANG_UP = 1 << 11;
    }
}

/// Reports a tab's active media session metadata and playback state.
///
/// NOW-BROWSER: NOW_BROWSER_MEDIA_SESSION_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserMediaSessionMsg {
    pub tab_id: u32,
    pub playback: NowBrowserPlaybackState,
    pub actions: NowBrowserMediaActionMask,
    /// Duration in milliseconds, or 0 when unknown or live.
    pub duration_ms: u64,
    pub position_ms: u64,
    pub rate: NowBrowserF64,
    /// NOW_BROWSER_IMAGE_REF, 0 for none.
    pub artwork: u32,
    pub title: String,
    pub artist: String,
    pub album: String,
}

impl NowBrowserMediaSessionMsg {
    const FIXED_PART_SIZE: usize = 37;

    pub fn new(tab_id: u32, playback: NowBrowserPlaybackState) -> Self {
        Self {
            tab_id,
            playback,
            actions: NowBrowserMediaActionMask::empty(),
            duration_ms: 0,
            position_ms: 0,
            rate: NowBrowserF64::new(1.0).expect("1.0 is finite"),
            artwork: 0,
            title: String::new(),
            artist: String::new(),
            album: String::new(),
        }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_MEDIA_SESSION_MSG", in: src, size: Self::FIXED_PART_SIZE);
        let tab_id = src.read_u32();
        let playback = NowBrowserPlaybackState(src.read_u8());
        let actions = NowBrowserMediaActionMask::from_bits_retain(src.read_u32());
        let duration_ms = src.read_u64();
        let position_ms = src.read_u64();
        let rate = NowBrowserF64::decode(src)?;
        let artwork = src.read_u32();
        let title = read_str(src)?;
        let artist = read_str(src)?;
        let album = read_str(src)?;
        Ok(Self {
            tab_id,
            playback,
            actions,
            duration_ms,
            position_ms,
            rate,
            artwork,
            title,
            artist,
            album,
        })
    }
}

impl Body for NowBrowserMediaSessionMsg {
    const NAME: &'static str = "NOW_BROWSER_MEDIA_SESSION_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::MEDIA;
    const KIND: u8 = NowBrowserMediaMsgKind::SESSION;

    fn body_size(&self) -> usize {
        Self::FIXED_PART_SIZE
            .saturating_add(str_size(&self.title))
            .saturating_add(str_size(&self.artist))
            .saturating_add(str_size(&self.album))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::FIXED_PART_SIZE);
        dst.write_u32(self.tab_id);
        dst.write_u8(self.playback.0);
        dst.write_u32(self.actions.bits());
        dst.write_u64(self.duration_ms);
        dst.write_u64(self.position_ms);
        self.rate.encode(dst)?;
        dst.write_u32(self.artwork);
        write_str(dst, &self.title)?;
        write_str(dst, &self.artist)?;
        write_str(dst, &self.album)
    }
}

impl_encode_via_body!(NowBrowserMediaSessionMsg);

/// Clears a tab's media session metadata on the client.
///
/// NOW-BROWSER: NOW_BROWSER_MEDIA_CLEARED_MSG
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserMediaClearedMsg {
    pub tab_id: u32,
}

impl NowBrowserMediaClearedMsg {
    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_MEDIA_CLEARED_MSG", in: src, size: 4);
        Ok(Self { tab_id: src.read_u32() })
    }
}

impl Body for NowBrowserMediaClearedMsg {
    const NAME: &'static str = "NOW_BROWSER_MEDIA_CLEARED_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::MEDIA;
    const KIND: u8 = NowBrowserMediaMsgKind::CLEARED;

    fn body_size(&self) -> usize {
        4
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: 4);
        dst.write_u32(self.tab_id);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserMediaClearedMsg);

/// Invokes a media control action on a tab from the client.
///
/// NOW-BROWSER: NOW_BROWSER_MEDIA_ACTION_MSG
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserMediaActionMsg {
    pub tab_id: u32,
    pub action: NowBrowserMediaAction,
    /// Target position for `SEEK_TO` or offset for `SEEK_BACKWARD`/`SEEK_FORWARD` (0 for default).
    pub seek_ms: u64,
}

impl NowBrowserMediaActionMsg {
    const SIZE: usize = 13;

    pub fn new(tab_id: u32, action: NowBrowserMediaAction, seek_ms: u64) -> Self {
        Self {
            tab_id,
            action,
            seek_ms,
        }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_MEDIA_ACTION_MSG", in: src, size: Self::SIZE);
        Ok(Self {
            tab_id: src.read_u32(),
            action: NowBrowserMediaAction(src.read_u8()),
            seek_ms: src.read_u64(),
        })
    }
}

impl Body for NowBrowserMediaActionMsg {
    const NAME: &'static str = "NOW_BROWSER_MEDIA_ACTION_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::MEDIA;
    const KIND: u8 = NowBrowserMediaMsgKind::ACTION;

    fn body_size(&self) -> usize {
        Self::SIZE
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::SIZE);
        dst.write_u32(self.tab_id);
        dst.write_u8(self.action.0);
        dst.write_u64(self.seek_ms);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserMediaActionMsg);

/// Message types of the media class.
pub struct NowBrowserMediaMsgKind;

impl NowBrowserMediaMsgKind {
    pub const SESSION: u8 = 0x01;
    pub const CLEARED: u8 = 0x02;
    pub const ACTION: u8 = 0x03;
}
