//! Tab class messages: tab states and the commands of a client that draws the browser interface.

use alloc::string::String;

use bitflags::bitflags;
use ironrdp_core::{ensure_size, DecodeResult, EncodeResult, ReadCursor, WriteCursor};
use now_proto_pdu::NowMessageClass;

use crate::wire::{impl_encode_via_body, read_str, str_size, write_str, Body};
use crate::{NowBrowserContext, NowBrowserMessageClass, NowBrowserOrigin};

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
