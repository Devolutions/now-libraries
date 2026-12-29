//! Tab class messages: tab states, indicators, fullscreen, address bar suggestions and the commands
//! of a client that draws the browser interface.

use alloc::string::String;
use alloc::vec::Vec;

use bitflags::bitflags;
use ironrdp_core::{
    ensure_size, invalid_field_err, Decode as _, DecodeResult, Encode as _, EncodeResult, IntoOwned as _, ReadCursor,
    WriteCursor,
};
use now_proto_pdu::{NowMessageClass, NowStatus, NowStatusError};

use crate::wire::{
    count_size, impl_encode_via_body, read_count, read_record, read_str, record_size, str_size, write_count,
    write_record, write_str, Body,
};
use crate::{NowBrowserContext, NowBrowserMessageClass, NowBrowserOrigin, NowBrowserRect};

/// Message types of the tab class.
pub struct NowBrowserTabMsgKind;

impl NowBrowserTabMsgKind {
    pub const STATE: u8 = 0x01;
    pub const CLOSED: u8 = 0x02;
    pub const COMMAND: u8 = 0x03;
    pub const INDICATORS: u8 = 0x04;
    pub const FULLSCREEN: u8 = 0x05;
    pub const STATUS_TEXT: u8 = 0x06;
    pub const FIND_RESULT: u8 = 0x07;
    pub const HISTORY_REQ: u8 = 0x08;
    pub const HISTORY_RSP: u8 = 0x09;
    pub const OMNIBOX_QUERY: u8 = 0x0A;
    pub const OMNIBOX_RESULT: u8 = 0x0B;
}

bitflags! {
    /// Tab class capabilities.
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
    pub struct NowBrowserTabCaps: u32 {
        /// The client draws the tab strip, toolbar and address bar; the remote desktop is the page viewport.
        const CLIENT_CHROME = 0x0000_0001;
        const INDICATORS = 0x0000_0002;
        const FULLSCREEN = 0x0000_0004;
        const STATUS_TEXT = 0x0000_0008;
        const FIND = 0x0000_0010;
        const OMNIBOX = 0x0000_0020;
        const HISTORY = 0x0000_0040;
        /// The client follows tab states without drawing any tab interface.
        const STATE = 0x0000_0080;
    }
}

bitflags! {
    /// The fields a [`NowBrowserTabStateMsg`] changes.
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
    pub struct NowBrowserTabChanged: u32 {
        const STATE = 0x0000_0001;
        const INDEX = 0x0000_0002;
        const LOAD_PROGRESS = 0x0000_0004;
        const ZOOM = 0x0000_0008;
        const SECURITY = 0x0000_0010;
        const FAVICON = 0x0000_0020;
        const TITLE = 0x0000_0040;
        const URL = 0x0000_0080;
        /// A navigation committed: the context names a new document.
        const DOCUMENT = 0x0000_0100;
    }
}

bitflags! {
    /// A tab's state flags.
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default)]
    pub struct NowBrowserTabFlags: u32 {
        /// The tab is the one shown in the remote desktop.
        const ACTIVE = 0x0000_0001;
        const LOADING = 0x0000_0002;
        const CAN_GO_BACK = 0x0000_0004;
        const CAN_GO_FORWARD = 0x0000_0008;
        const AUDIBLE = 0x0000_0010;
        const MUTED = 0x0000_0020;
        /// The tab's renderer process ended.
        const CRASHED = 0x0000_0040;
        const PINNED = 0x0000_0080;
        /// A modal prompt blocks the tab.
        const BLOCKED = 0x0000_0100;
    }
}

/// The connection security of a tab's page.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct NowBrowserSecurity(pub u8);

impl NowBrowserSecurity {
    /// Not secure (HTTP), or not applicable.
    pub const NONE: Self = Self(0);
    /// HTTPS with a valid certificate.
    pub const SECURE: Self = Self(1);
    /// Secure with warnings, such as mixed passive content.
    pub const WARNING: Self = Self(2);
    /// A certificate error was bypassed, or the site is known to be malicious.
    pub const DANGEROUS: Self = Self(3);
    /// An internal page of the browser.
    pub const INTERNAL: Self = Self(4);
}

/// Announces a tab or reports changes to it. Every field is always present: the first message for
/// a tab sets every bit of `changed`, and later ones repeat the fields they do not change.
///
/// NOW-BROWSER: NOW_BROWSER_TAB_STATE_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserTabStateMsg {
    pub context: NowBrowserContext,
    pub changed: NowBrowserTabChanged,
    pub state: NowBrowserTabFlags,
    /// The tab's position in the tab strip, from 0.
    pub index: u32,
    /// The tab that opened this one, or 0.
    pub opener_tab_id: u32,
    /// Load progress in thousandths, from 0 to 1000.
    pub load_progress: u32,
    /// The page zoom level in percent.
    pub zoom_percent: u32,
    pub security: NowBrowserSecurity,
    /// A NOW_BROWSER_IMAGE_REF for the tab's icon, 0 for none.
    pub favicon: u32,
    /// The page title. Page-controlled.
    pub title: String,
    /// The URL to show in the address bar, formatted for display.
    pub url: String,
    pub origin: NowBrowserOrigin,
    /// The server's description of the connection and certificate, empty if not applicable.
    pub security_summary: String,
}

impl NowBrowserTabStateMsg {
    const FIXED_PART_SIZE: usize = NowBrowserContext::SIZE + 4 * 6 + 1 + 4;

    /// The first state message of a tab, with every field marked changed.
    pub fn new(context: NowBrowserContext) -> Self {
        Self {
            context,
            changed: NowBrowserTabChanged::all(),
            state: NowBrowserTabFlags::empty(),
            index: 0,
            opener_tab_id: 0,
            load_progress: 0,
            zoom_percent: 100,
            security: NowBrowserSecurity::NONE,
            favicon: 0,
            title: String::new(),
            url: String::new(),
            origin: NowBrowserOrigin::default(),
            security_summary: String::new(),
        }
    }

    /// The fields of `self` that differ from `previous`, the last state sent for the same tab.
    pub fn changes_since(&self, previous: &Self) -> NowBrowserTabChanged {
        let mut changed = NowBrowserTabChanged::empty();
        changed.set(NowBrowserTabChanged::STATE, self.state != previous.state);
        changed.set(NowBrowserTabChanged::INDEX, self.index != previous.index);
        changed.set(
            NowBrowserTabChanged::LOAD_PROGRESS,
            self.load_progress != previous.load_progress,
        );
        changed.set(NowBrowserTabChanged::ZOOM, self.zoom_percent != previous.zoom_percent);
        changed.set(
            NowBrowserTabChanged::SECURITY,
            self.security != previous.security || self.security_summary != previous.security_summary,
        );
        changed.set(NowBrowserTabChanged::FAVICON, self.favicon != previous.favicon);
        changed.set(NowBrowserTabChanged::TITLE, self.title != previous.title);
        changed.set(
            NowBrowserTabChanged::URL,
            self.url != previous.url || self.origin != previous.origin,
        );
        changed.set(
            NowBrowserTabChanged::DOCUMENT,
            self.context.document_id != previous.context.document_id,
        );
        changed
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_TAB_STATE_MSG", in: src, size: Self::FIXED_PART_SIZE);
        let context = NowBrowserContext::decode(src)?;
        Ok(Self {
            context,
            changed: NowBrowserTabChanged::from_bits_retain(src.read_u32()),
            state: NowBrowserTabFlags::from_bits_retain(src.read_u32()),
            index: src.read_u32(),
            opener_tab_id: src.read_u32(),
            load_progress: src.read_u32(),
            zoom_percent: src.read_u32(),
            security: NowBrowserSecurity(src.read_u8()),
            favicon: src.read_u32(),
            title: read_str(src)?,
            url: read_str(src)?,
            origin: NowBrowserOrigin::decode(src)?,
            security_summary: read_str(src)?,
        })
    }
}

impl Body for NowBrowserTabStateMsg {
    const NAME: &'static str = "NOW_BROWSER_TAB_STATE_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::TAB;
    const KIND: u8 = NowBrowserTabMsgKind::STATE;

    fn body_size(&self) -> usize {
        Self::FIXED_PART_SIZE
            .saturating_add(str_size(&self.title))
            .saturating_add(str_size(&self.url))
            .saturating_add(self.origin.size())
            .saturating_add(str_size(&self.security_summary))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: self.body_size());
        self.context.encode(dst)?;
        dst.write_u32(self.changed.bits());
        dst.write_u32(self.state.bits());
        dst.write_u32(self.index);
        dst.write_u32(self.opener_tab_id);
        dst.write_u32(self.load_progress);
        dst.write_u32(self.zoom_percent);
        dst.write_u8(self.security.0);
        dst.write_u32(self.favicon);
        write_str(dst, &self.title)?;
        write_str(dst, &self.url)?;
        self.origin.encode(dst)?;
        write_str(dst, &self.security_summary)
    }
}

impl_encode_via_body!(NowBrowserTabStateMsg);

/// Reports that a tab closed. Every outstanding request of the tab is cancelled with it.
///
/// NOW-BROWSER: NOW_BROWSER_TAB_CLOSED_MSG
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserTabClosedMsg {
    pub tab_id: u32,
}

impl NowBrowserTabClosedMsg {
    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_TAB_CLOSED_MSG", in: src, size: 4);
        Ok(Self { tab_id: src.read_u32() })
    }
}

impl Body for NowBrowserTabClosedMsg {
    const NAME: &'static str = "NOW_BROWSER_TAB_CLOSED_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::TAB;
    const KIND: u8 = NowBrowserTabMsgKind::CLOSED;

    fn body_size(&self) -> usize {
        4
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: 4);
        dst.write_u32(self.tab_id);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserTabClosedMsg);

/// What a [`NowBrowserTabCommandMsg`] asks. A server ignores commands it does not know.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserTabCommand(pub u16);

impl NowBrowserTabCommand {
    /// `value` is the disposition ([`NowBrowserTabCommandMsg::DISPOSITION_CURRENT`] and so on); `text` is a URL,
    /// or text the server turns into a search.
    pub const NAVIGATE: Self = Self(0x0001);
    /// `value` is the number of steps, 0 meaning 1.
    pub const BACK: Self = Self(0x0002);
    /// `value` is the number of steps, 0 meaning 1.
    pub const FORWARD: Self = Self(0x0003);
    /// `value` is 1 to bypass the cache.
    pub const RELOAD: Self = Self(0x0004);
    pub const STOP: Self = Self(0x0005);
    pub const HOME: Self = Self(0x0006);
    /// `text` is an optional URL.
    pub const NEW_TAB: Self = Self(0x0007);
    pub const ACTIVATE: Self = Self(0x0008);
    pub const CLOSE: Self = Self(0x0009);
    /// `value` is the new index.
    pub const MOVE: Self = Self(0x000A);
    pub const DUPLICATE: Self = Self(0x000B);
    /// `value` is 1 for muted, 0 for unmuted.
    pub const SET_MUTED: Self = Self(0x000C);
    /// `value` is the zoom in percent, 0 to reset.
    pub const SET_ZOOM: Self = Self(0x000D);
    pub const PRINT: Self = Self(0x000E);
    pub const SAVE_PAGE: Self = Self(0x000F);
    /// `value` holds flags: 0x1 forward, 0x2 match case, 0x4 find next; `text` is the search text.
    pub const FIND: Self = Self(0x0010);
    /// `value` is 1 to activate the current match.
    pub const STOP_FINDING: Self = Self(0x0011);
    pub const EXIT_FULLSCREEN: Self = Self(0x0012);
    /// `value`: 1 undo, 2 redo, 3 cut, 4 copy, 5 paste, 6 paste as plain text, 7 select all, 8 delete.
    pub const EDIT: Self = Self(0x0013);
    /// `value` is the signed entry offset.
    pub const GO_TO_HISTORY_ENTRY: Self = Self(0x0014);
    /// `value` is 1 for pinned, 0 for unpinned.
    pub const SET_PINNED: Self = Self(0x0015);
    pub const RELOAD_CRASHED: Self = Self(0x0016);
}

/// Asks the server to act on a tab, as a toolbar button or menu entry would. Commands are
/// fire-and-forget: their effect shows in later state messages.
///
/// NOW-BROWSER: NOW_BROWSER_TAB_COMMAND_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserTabCommandMsg {
    /// The tab to act on, or 0 for commands that create a tab.
    pub tab_id: u32,
    pub command: NowBrowserTabCommand,
    pub value: u32,
    pub text: String,
}

impl NowBrowserTabCommandMsg {
    const FIXED_PART_SIZE: usize = 10;

    /// Navigate disposition: the tab named by the message.
    pub const DISPOSITION_CURRENT: u32 = 0;
    pub const DISPOSITION_FOREGROUND_TAB: u32 = 1;
    pub const DISPOSITION_BACKGROUND_TAB: u32 = 2;
    pub const DISPOSITION_WINDOW: u32 = 3;

    /// Find flag: search forward from the current match rather than backward.
    pub const FIND_FORWARD: u32 = 0x1;
    pub const FIND_MATCH_CASE: u32 = 0x2;
    /// Find flag: move to the next match of the same text rather than start a new search.
    pub const FIND_NEXT: u32 = 0x4;

    /// Edit command values for [`NowBrowserTabCommand::EDIT`].
    pub const EDIT_UNDO: u32 = 1;
    pub const EDIT_REDO: u32 = 2;
    pub const EDIT_CUT: u32 = 3;
    pub const EDIT_COPY: u32 = 4;
    pub const EDIT_PASTE: u32 = 5;
    pub const EDIT_PASTE_PLAIN_TEXT: u32 = 6;
    pub const EDIT_SELECT_ALL: u32 = 7;
    pub const EDIT_DELETE: u32 = 8;

    pub fn new(tab_id: u32, command: NowBrowserTabCommand) -> Self {
        Self {
            tab_id,
            command,
            value: 0,
            text: String::new(),
        }
    }

    #[must_use]
    pub fn with_value(mut self, value: u32) -> Self {
        self.value = value;
        self
    }

    #[must_use]
    pub fn with_text(mut self, text: impl Into<String>) -> Self {
        self.text = text.into();
        self
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_TAB_COMMAND_MSG", in: src, size: Self::FIXED_PART_SIZE);
        Ok(Self {
            tab_id: src.read_u32(),
            command: NowBrowserTabCommand(src.read_u16()),
            value: src.read_u32(),
            text: read_str(src)?,
        })
    }
}

impl Body for NowBrowserTabCommandMsg {
    const NAME: &'static str = "NOW_BROWSER_TAB_COMMAND_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::TAB;
    const KIND: u8 = NowBrowserTabMsgKind::COMMAND;

    fn body_size(&self) -> usize {
        Self::FIXED_PART_SIZE.saturating_add(str_size(&self.text))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: self.body_size());
        dst.write_u32(self.tab_id);
        dst.write_u16(self.command.0);
        dst.write_u32(self.value);
        write_str(dst, &self.text)
    }
}

impl_encode_via_body!(NowBrowserTabCommandMsg);

bitflags! {
    /// The resources a tab uses, which the client shows outside the page.
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default)]
    pub struct NowBrowserIndicators: u32 {
        const CAMERA = 0x0000_0001;
        const MICROPHONE = 0x0000_0002;
        /// Screen, window or tab capture.
        const SCREEN_CAPTURE = 0x0000_0004;
        const LOCATION = 0x0000_0008;
        /// A USB, HID, serial or Bluetooth device.
        const DEVICE = 0x0000_0010;
        const POINTER_LOCK = 0x0000_0020;
        const KEYBOARD_LOCK = 0x0000_0040;
        const MIDI = 0x0000_0080;
        /// The tab is being captured by another page.
        const CAPTURED = 0x0000_0100;
    }
}

/// Reports what a tab is using, so the client can show it outside the page where the page cannot
/// hide or imitate it. Empty `in_use` clears the tab's indicators.
///
/// NOW-BROWSER: NOW_BROWSER_TAB_INDICATORS_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserTabIndicatorsMsg {
    pub context: NowBrowserContext,
    pub in_use: NowBrowserIndicators,
    /// The origin using the resources.
    pub origin: NowBrowserOrigin,
}

impl NowBrowserTabIndicatorsMsg {
    const FIXED_PART_SIZE: usize = NowBrowserContext::SIZE + 4;

    pub fn new(context: NowBrowserContext, in_use: NowBrowserIndicators, origin: NowBrowserOrigin) -> Self {
        Self {
            context,
            in_use,
            origin,
        }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_TAB_INDICATORS_MSG", in: src, size: Self::FIXED_PART_SIZE);
        Ok(Self {
            context: NowBrowserContext::decode(src)?,
            in_use: NowBrowserIndicators::from_bits_retain(src.read_u32()),
            origin: NowBrowserOrigin::decode(src)?,
        })
    }
}

impl Body for NowBrowserTabIndicatorsMsg {
    const NAME: &'static str = "NOW_BROWSER_TAB_INDICATORS_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::TAB;
    const KIND: u8 = NowBrowserTabMsgKind::INDICATORS;

    fn body_size(&self) -> usize {
        Self::FIXED_PART_SIZE.saturating_add(self.origin.size())
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: self.body_size());
        self.context.encode(dst)?;
        dst.write_u32(self.in_use.bits());
        self.origin.encode(dst)
    }
}

impl_encode_via_body!(NowBrowserTabIndicatorsMsg);

bitflags! {
    /// The flags of a [`NowBrowserTabFullscreenMsg`].
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default)]
    pub struct NowBrowserFullscreenFlags: u16 {
        /// Set when the page enters fullscreen, clear when it leaves.
        const ENTERED = 0x0001;
        /// The page also locked the keyboard, so the client's hint asks the user to press and hold
        /// Escape.
        const KEYBOARD_LOCK = 0x0002;
    }
}

/// Reports that a page entered or left fullscreen. On entry the client makes its window fullscreen
/// if it can and shows its own hint naming the origin and how to leave; the user leaving
/// fullscreen on the client sends [`NowBrowserTabCommand::EXIT_FULLSCREEN`].
///
/// NOW-BROWSER: NOW_BROWSER_TAB_FULLSCREEN_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserTabFullscreenMsg {
    pub context: NowBrowserContext,
    pub flags: NowBrowserFullscreenFlags,
    /// The origin that requested fullscreen.
    pub origin: NowBrowserOrigin,
}

impl NowBrowserTabFullscreenMsg {
    pub fn new(context: NowBrowserContext, flags: NowBrowserFullscreenFlags, origin: NowBrowserOrigin) -> Self {
        Self { context, flags, origin }
    }

    pub(crate) fn decode_body(flags: u16, src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_TAB_FULLSCREEN_MSG", in: src, size: NowBrowserContext::SIZE);
        Ok(Self {
            context: NowBrowserContext::decode(src)?,
            flags: NowBrowserFullscreenFlags::from_bits_retain(flags),
            origin: NowBrowserOrigin::decode(src)?,
        })
    }
}

impl Body for NowBrowserTabFullscreenMsg {
    const NAME: &'static str = "NOW_BROWSER_TAB_FULLSCREEN_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::TAB;
    const KIND: u8 = NowBrowserTabMsgKind::FULLSCREEN;

    fn flags(&self) -> u16 {
        self.flags.bits()
    }

    fn body_size(&self) -> usize {
        NowBrowserContext::SIZE.saturating_add(self.origin.size())
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: self.body_size());
        self.context.encode(dst)?;
        self.origin.encode(dst)
    }
}

impl_encode_via_body!(NowBrowserTabFullscreenMsg);

/// Reports the status text, such as the target of a hovered link. Empty text hides it.
///
/// NOW-BROWSER: NOW_BROWSER_TAB_STATUS_TEXT_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserTabStatusTextMsg {
    pub tab_id: u32,
    pub text: String,
}

impl NowBrowserTabStatusTextMsg {
    const FIXED_PART_SIZE: usize = 4;

    pub fn new(tab_id: u32, text: impl Into<String>) -> Self {
        Self {
            tab_id,
            text: text.into(),
        }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_TAB_STATUS_TEXT_MSG", in: src, size: Self::FIXED_PART_SIZE);
        Ok(Self {
            tab_id: src.read_u32(),
            text: read_str(src)?,
        })
    }
}

impl Body for NowBrowserTabStatusTextMsg {
    const NAME: &'static str = "NOW_BROWSER_TAB_STATUS_TEXT_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::TAB;
    const KIND: u8 = NowBrowserTabMsgKind::STATUS_TEXT;

    fn body_size(&self) -> usize {
        Self::FIXED_PART_SIZE.saturating_add(str_size(&self.text))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: self.body_size());
        dst.write_u32(self.tab_id);
        write_str(dst, &self.text)
    }
}

impl_encode_via_body!(NowBrowserTabStatusTextMsg);

/// Reports find-in-page progress for the last Find command.
///
/// NOW-BROWSER: NOW_BROWSER_TAB_FIND_RESULT_MSG
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserTabFindResultMsg {
    /// The count of matches is final.
    pub is_final: bool,
    pub tab_id: u32,
    /// The number of matches so far.
    pub matches: u32,
    /// The 1-based position of the highlighted match, or 0.
    pub active_ordinal: u32,
    /// The rectangle around the highlighted match.
    pub active_rect: NowBrowserRect,
}

impl NowBrowserTabFindResultMsg {
    const FINAL: u16 = 0x0001;
    const SIZE: usize = 12 + NowBrowserRect::SIZE;

    /// A result that is not final: more results for the same search follow.
    pub fn new(tab_id: u32, matches: u32, active_ordinal: u32, active_rect: NowBrowserRect) -> Self {
        Self {
            is_final: false,
            tab_id,
            matches,
            active_ordinal,
            active_rect,
        }
    }

    #[must_use]
    pub fn with_final(mut self, is_final: bool) -> Self {
        self.is_final = is_final;
        self
    }

    pub(crate) fn decode_body(flags: u16, src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_TAB_FIND_RESULT_MSG", in: src, size: Self::SIZE);
        Ok(Self {
            is_final: flags & Self::FINAL != 0,
            tab_id: src.read_u32(),
            matches: src.read_u32(),
            active_ordinal: src.read_u32(),
            active_rect: NowBrowserRect::decode(src)?,
        })
    }
}

impl Body for NowBrowserTabFindResultMsg {
    const NAME: &'static str = "NOW_BROWSER_TAB_FIND_RESULT_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::TAB;
    const KIND: u8 = NowBrowserTabMsgKind::FIND_RESULT;

    fn flags(&self) -> u16 {
        if self.is_final {
            Self::FINAL
        } else {
            0
        }
    }

    fn body_size(&self) -> usize {
        Self::SIZE
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::SIZE);
        dst.write_u32(self.tab_id);
        dst.write_u32(self.matches);
        dst.write_u32(self.active_ordinal);
        self.active_rect.encode(dst)
    }
}

impl_encode_via_body!(NowBrowserTabFindResultMsg);

/// Asks for a tab's session history, for a back or forward menu.
///
/// NOW-BROWSER: NOW_BROWSER_TAB_HISTORY_REQ_MSG
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserTabHistoryReqMsg {
    pub request_id: u32,
    pub tab_id: u32,
}

impl NowBrowserTabHistoryReqMsg {
    const SIZE: usize = 8;

    pub fn new(request_id: u32, tab_id: u32) -> Self {
        Self { request_id, tab_id }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_TAB_HISTORY_REQ_MSG", in: src, size: Self::SIZE);
        Ok(Self {
            request_id: src.read_u32(),
            tab_id: src.read_u32(),
        })
    }
}

impl Body for NowBrowserTabHistoryReqMsg {
    const NAME: &'static str = "NOW_BROWSER_TAB_HISTORY_REQ_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::TAB;
    const KIND: u8 = NowBrowserTabMsgKind::HISTORY_REQ;

    fn body_size(&self) -> usize {
        Self::SIZE
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::SIZE);
        dst.write_u32(self.request_id);
        dst.write_u32(self.tab_id);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserTabHistoryReqMsg);

/// One entry of a tab's session history.
#[derive(Debug, Clone, PartialEq, Eq, Default)]
pub struct NowBrowserHistoryEntry {
    /// A NOW_BROWSER_IMAGE_REF for the entry's icon, 0 for none.
    pub icon: u32,
    /// The page title. Page-controlled.
    pub title: String,
    /// The entry's URL, formatted for display.
    pub url: String,
}

impl NowBrowserHistoryEntry {
    pub fn new(icon: u32, title: impl Into<String>, url: impl Into<String>) -> Self {
        Self {
            icon,
            title: title.into(),
            url: url.into(),
        }
    }

    fn size(&self) -> usize {
        4usize
            .saturating_add(str_size(&self.title))
            .saturating_add(str_size(&self.url))
    }

    fn encode(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: "NOW_BROWSER_TAB_HISTORY_RSP_MSG", in: dst, size: 4);
        dst.write_u32(self.icon);
        write_str(dst, &self.title)?;
        write_str(dst, &self.url)
    }

    fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_TAB_HISTORY_RSP_MSG", in: src, size: 4);
        Ok(Self {
            icon: src.read_u32(),
            title: read_str(src)?,
            url: read_str(src)?,
        })
    }
}

/// The server's answer to a [`NowBrowserTabHistoryReqMsg`]: the tab's session history, oldest first.
///
/// NOW-BROWSER: NOW_BROWSER_TAB_HISTORY_RSP_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserTabHistoryRspMsg {
    request_id: u32,
    status: NowStatus<'static>,
    current_index: u32,
    entries: Vec<NowBrowserHistoryEntry>,
}

impl NowBrowserTabHistoryRspMsg {
    /// A successful answer. Fails unless `entries` is empty or `current_index` names one of `entries`.
    pub fn new(request_id: u32, current_index: u32, entries: Vec<NowBrowserHistoryEntry>) -> EncodeResult<Self> {
        if !Self::index_in_range(current_index, &entries) {
            return Err(invalid_field_err!("currentIndex", "not the index of an entry"));
        }
        Ok(Self {
            request_id,
            status: NowStatus::new_success(),
            current_index,
            entries,
        })
    }

    /// An answer reporting that the server failed, which carries no history.
    pub fn from_error(request_id: u32, error: impl Into<NowStatusError>) -> Self {
        Self {
            request_id,
            status: NowStatus::new_error(error),
            current_index: 0,
            entries: Vec::new(),
        }
    }

    pub fn to_result(&self) -> Result<(), NowStatusError> {
        self.status.to_result()
    }

    pub fn request_id(&self) -> u32 {
        self.request_id
    }

    /// The index of the current entry in [`Self::entries`]. The Go to history entry command takes
    /// an offset from it.
    pub fn current_index(&self) -> u32 {
        self.current_index
    }

    /// The entries, oldest first; empty in an error answer.
    pub fn entries(&self) -> &[NowBrowserHistoryEntry] {
        &self.entries
    }

    /// The entry the tab shows, `None` in an error answer.
    pub fn current_entry(&self) -> Option<&NowBrowserHistoryEntry> {
        usize::try_from(self.current_index)
            .ok()
            .and_then(|index| self.entries.get(index))
    }

    fn index_in_range(current_index: u32, entries: &[NowBrowserHistoryEntry]) -> bool {
        entries.is_empty() || usize::try_from(current_index).is_ok_and(|index| index < entries.len())
    }

    /// Decodes the answer. A successful non-empty answer whose `currentIndex` names no entry is
    /// malformed; an error answer's history is ignored.
    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_TAB_HISTORY_RSP_MSG", in: src, size: 4);
        let request_id = src.read_u32();
        let status = NowStatus::decode(src)?.into_owned();
        ensure_size!(ctx: "NOW_BROWSER_TAB_HISTORY_RSP_MSG", in: src, size: 4);
        let current_index = src.read_u32();
        let count = read_count(src)?;
        let mut entries = Vec::new();
        for _ in 0..count {
            entries.push(read_record(src, NowBrowserHistoryEntry::decode)?);
        }
        if status.to_result().is_err() {
            return Ok(Self {
                request_id,
                status,
                current_index: 0,
                entries: Vec::new(),
            });
        }
        if !Self::index_in_range(current_index, &entries) {
            return Err(invalid_field_err!("currentIndex", "not the index of an entry"));
        }
        Ok(Self {
            request_id,
            status,
            current_index,
            entries,
        })
    }
}

impl Body for NowBrowserTabHistoryRspMsg {
    const NAME: &'static str = "NOW_BROWSER_TAB_HISTORY_RSP_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::TAB;
    const KIND: u8 = NowBrowserTabMsgKind::HISTORY_RSP;

    fn body_size(&self) -> usize {
        self.entries.iter().fold(
            8usize
                .saturating_add(self.status.size())
                .saturating_add(count_size(self.entries.len())),
            |size, entry| size.saturating_add(record_size(entry.size())),
        )
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: 4);
        dst.write_u32(self.request_id);
        self.status.encode(dst)?;
        ensure_size!(ctx: Self::NAME, in: dst, size: 4);
        dst.write_u32(self.current_index);
        write_count(dst, self.entries.len())?;
        for entry in &self.entries {
            write_record(dst, entry.size(), |dst| entry.encode(dst))?;
        }
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserTabHistoryRspMsg);

/// Sent as the user types in a client-drawn address bar. A new query replaces the previous one: the
/// server sends nothing more for the earlier request, and the client ignores results for it that
/// crossed the new query.
///
/// NOW-BROWSER: NOW_BROWSER_OMNIBOX_QUERY_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserOmniboxQueryMsg {
    pub request_id: u32,
    pub tab_id: u32,
    /// The caret position in `text`, in UTF-16 code units.
    pub cursor: u32,
    pub text: String,
}

impl NowBrowserOmniboxQueryMsg {
    const FIXED_PART_SIZE: usize = 12;

    pub fn new(request_id: u32, tab_id: u32, cursor: u32, text: impl Into<String>) -> Self {
        Self {
            request_id,
            tab_id,
            cursor,
            text: text.into(),
        }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_OMNIBOX_QUERY_MSG", in: src, size: Self::FIXED_PART_SIZE);
        Ok(Self {
            request_id: src.read_u32(),
            tab_id: src.read_u32(),
            cursor: src.read_u32(),
            text: read_str(src)?,
        })
    }
}

impl Body for NowBrowserOmniboxQueryMsg {
    const NAME: &'static str = "NOW_BROWSER_OMNIBOX_QUERY_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::TAB;
    const KIND: u8 = NowBrowserTabMsgKind::OMNIBOX_QUERY;

    fn body_size(&self) -> usize {
        Self::FIXED_PART_SIZE.saturating_add(str_size(&self.text))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: self.body_size());
        dst.write_u32(self.request_id);
        dst.write_u32(self.tab_id);
        dst.write_u32(self.cursor);
        write_str(dst, &self.text)
    }
}

impl_encode_via_body!(NowBrowserOmniboxQueryMsg);

/// What an address bar suggestion is. Decoding keeps values this crate does not know.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct NowBrowserOmniboxKind(pub u8);

impl NowBrowserOmniboxKind {
    pub const URL: Self = Self(0);
    pub const HISTORY: Self = Self(1);
    pub const BOOKMARK: Self = Self(2);
    pub const SEARCH: Self = Self(3);
    pub const OPEN_TAB: Self = Self(4);
    /// A browser command.
    pub const COMMAND: Self = Self(5);
}

/// One address bar suggestion of a [`NowBrowserOmniboxResultMsg`].
#[derive(Debug, Clone, PartialEq, Eq, Default)]
pub struct NowBrowserOmniboxSuggestion {
    pub kind: NowBrowserOmniboxKind,
    /// A NOW_BROWSER_IMAGE_REF for the suggestion's icon, 0 for none.
    pub icon: u32,
    /// The text to show.
    pub contents: String,
    /// The text to show next to `contents`.
    pub description: String,
    /// The text the client sends in a Navigate command when the user picks the suggestion.
    pub navigate_text: String,
}

impl NowBrowserOmniboxSuggestion {
    const FIXED_PART_SIZE: usize = 5;

    pub fn new(
        kind: NowBrowserOmniboxKind,
        icon: u32,
        contents: impl Into<String>,
        description: impl Into<String>,
        navigate_text: impl Into<String>,
    ) -> Self {
        Self {
            kind,
            icon,
            contents: contents.into(),
            description: description.into(),
            navigate_text: navigate_text.into(),
        }
    }

    fn size(&self) -> usize {
        Self::FIXED_PART_SIZE
            .saturating_add(str_size(&self.contents))
            .saturating_add(str_size(&self.description))
            .saturating_add(str_size(&self.navigate_text))
    }

    fn encode(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: "NOW_BROWSER_OMNIBOX_RESULT_MSG", in: dst, size: Self::FIXED_PART_SIZE);
        dst.write_u8(self.kind.0);
        dst.write_u32(self.icon);
        write_str(dst, &self.contents)?;
        write_str(dst, &self.description)?;
        write_str(dst, &self.navigate_text)
    }

    fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_OMNIBOX_RESULT_MSG", in: src, size: Self::FIXED_PART_SIZE);
        Ok(Self {
            kind: NowBrowserOmniboxKind(src.read_u8()),
            icon: src.read_u32(),
            contents: read_str(src)?,
            description: read_str(src)?,
            navigate_text: read_str(src)?,
        })
    }
}

/// Address bar suggestions for a [`NowBrowserOmniboxQueryMsg`]. Each result carries the complete
/// suggestion list and replaces the previous one; a query gets results until one is final, or until
/// a newer query replaces it.
///
/// NOW-BROWSER: NOW_BROWSER_OMNIBOX_RESULT_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserOmniboxResultMsg {
    /// No more results follow for this request.
    pub is_final: bool,
    pub request_id: u32,
    /// Text the client may append after the typed text, selected.
    pub inline_completion: String,
    pub suggestions: Vec<NowBrowserOmniboxSuggestion>,
}

impl NowBrowserOmniboxResultMsg {
    const FINAL: u16 = 0x0001;

    /// A result that is not final: more results for the same query follow.
    pub fn new(
        request_id: u32,
        inline_completion: impl Into<String>,
        suggestions: Vec<NowBrowserOmniboxSuggestion>,
    ) -> Self {
        Self {
            is_final: false,
            request_id,
            inline_completion: inline_completion.into(),
            suggestions,
        }
    }

    #[must_use]
    pub fn with_final(mut self, is_final: bool) -> Self {
        self.is_final = is_final;
        self
    }

    pub(crate) fn decode_body(flags: u16, src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_OMNIBOX_RESULT_MSG", in: src, size: 4);
        let request_id = src.read_u32();
        let inline_completion = read_str(src)?;
        let count = read_count(src)?;
        let mut suggestions = Vec::new();
        for _ in 0..count {
            suggestions.push(read_record(src, NowBrowserOmniboxSuggestion::decode)?);
        }
        Ok(Self {
            is_final: flags & Self::FINAL != 0,
            request_id,
            inline_completion,
            suggestions,
        })
    }
}

impl Body for NowBrowserOmniboxResultMsg {
    const NAME: &'static str = "NOW_BROWSER_OMNIBOX_RESULT_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::TAB;
    const KIND: u8 = NowBrowserTabMsgKind::OMNIBOX_RESULT;

    fn flags(&self) -> u16 {
        if self.is_final {
            Self::FINAL
        } else {
            0
        }
    }

    fn body_size(&self) -> usize {
        self.suggestions.iter().fold(
            4usize
                .saturating_add(str_size(&self.inline_completion))
                .saturating_add(count_size(self.suggestions.len())),
            |size, suggestion| size.saturating_add(record_size(suggestion.size())),
        )
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: 4);
        dst.write_u32(self.request_id);
        write_str(dst, &self.inline_completion)?;
        write_count(dst, self.suggestions.len())?;
        for suggestion in &self.suggestions {
            write_record(dst, suggestion.size(), |dst| suggestion.encode(dst))?;
        }
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserOmniboxResultMsg);
