//! Popup class messages: context menus, `<select>`, autofill, datalist popups and tooltips.

use alloc::string::String;
use alloc::vec::Vec;

use bitflags::bitflags;
use ironrdp_core::{ensure_size, DecodeResult, EncodeResult, ReadCursor, WriteCursor};
use now_proto_pdu::NowMessageClass;

use crate::wire::{
    count_size, impl_encode_via_body, read_count, read_record, read_str, record_size, str_size, write_count,
    write_record, write_str, Body,
};
use crate::{NowBrowserContext, NowBrowserMessageClass, NowBrowserRect};

/// Message types of the popup class.
pub struct NowBrowserPopupMsgKind;

impl NowBrowserPopupMsgKind {
    pub const SHOW: u8 = 0x01;
    pub const UPDATE: u8 = 0x02;
    pub const HIDE: u8 = 0x03;
    pub const RSP: u8 = 0x04;
    pub const EVENT: u8 = 0x05;
    pub const TOOLTIP: u8 = 0x06;
}

bitflags! {
    /// Popup class capabilities.
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
    pub struct NowBrowserPopupCaps: u32 {
        const CONTEXT_MENU = 0x0000_0001;
        const SELECT = 0x0000_0002;
        const AUTOFILL = 0x0000_0004;
        const DATALIST = 0x0000_0008;
        const TOOLTIP = 0x0000_0010;
    }
}

bitflags! {
    /// Presentation flags of a [`NowBrowserPopupShowMsg`].
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default)]
    pub struct NowBrowserPopupFlags: u16 {
        const RTL = 0x0001;
        const ALIGN_END = 0x0002;
        const MULTI_SELECT = 0x0004;
        const FROM_TOUCH = 0x0008;
    }
}

/// What kind of popup a [`NowBrowserPopupShowMsg`] opens.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserPopupKind(pub u8);

impl NowBrowserPopupKind {
    pub const CONTEXT_MENU: Self = Self(0x01);
    pub const SELECT: Self = Self(0x02);
    pub const AUTOFILL: Self = Self(0x03);
    pub const DATALIST: Self = Self(0x04);
}

/// Who receives keyboard input while a popup is open.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserPopupKeyboard(pub u8);

impl NowBrowserPopupKeyboard {
    /// The popup takes every key until it closes.
    pub const CAPTURE: Self = Self(0x00);
    /// The focused field keeps the keyboard; the popup takes navigation keys only.
    pub const NAVIGATION: Self = Self(0x01);
}

/// What kind of entry a [`NowBrowserPopupItem`] is.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct NowBrowserPopupItemType(pub u8);

impl NowBrowserPopupItemType {
    pub const COMMAND: Self = Self(0);
    pub const CHECKBOX: Self = Self(1);
    pub const RADIO: Self = Self(2);
    pub const SEPARATOR: Self = Self(3);
    pub const SUBMENU: Self = Self(4);
    pub const GROUP_HEADING: Self = Self(5);
    pub const FOOTER_ACTION: Self = Self(6);
}

bitflags! {
    /// Flags of a [`NowBrowserPopupItem`].
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default)]
    pub struct NowBrowserPopupItemFlags: u8 {
        const ENABLED = 0x01;
        const CHECKED = 0x02;
        const DELETABLE = 0x04;
        const PAGE_CONTROLLED = 0x08;
    }
}

/// One entry in a popup menu.
///
/// NOW-BROWSER: NOW_BROWSER_POPUP_ITEM
#[derive(Debug, Clone, PartialEq, Eq, Default)]
pub struct NowBrowserPopupItem {
    pub item_id: u32,
    /// The submenu item this entry belongs to, or 0 for the top level.
    pub parent_id: u32,
    pub item_type: NowBrowserPopupItemType,
    pub flags: NowBrowserPopupItemFlags,
    /// A NOW_BROWSER_IMAGE_REF, 0 for none.
    pub icon: u32,
    pub label: String,
    pub sublabel: String,
    pub accelerator: String,
}

impl NowBrowserPopupItem {
    const FIXED_PART_SIZE: usize = 14;

    pub fn command(item_id: u32, label: impl Into<String>, enabled: bool) -> Self {
        let mut flags = NowBrowserPopupItemFlags::empty();
        flags.set(NowBrowserPopupItemFlags::ENABLED, enabled);
        Self {
            item_id,
            parent_id: 0,
            item_type: NowBrowserPopupItemType::COMMAND,
            flags,
            icon: 0,
            label: label.into(),
            sublabel: String::new(),
            accelerator: String::new(),
        }
    }

    pub fn separator(item_id: u32) -> Self {
        Self {
            item_id,
            parent_id: 0,
            item_type: NowBrowserPopupItemType::SEPARATOR,
            flags: NowBrowserPopupItemFlags::empty(),
            icon: 0,
            label: String::new(),
            sublabel: String::new(),
            accelerator: String::new(),
        }
    }

    fn size(&self) -> usize {
        Self::FIXED_PART_SIZE
            .saturating_add(str_size(&self.label))
            .saturating_add(str_size(&self.sublabel))
            .saturating_add(str_size(&self.accelerator))
    }

    fn encode(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: "NOW_BROWSER_POPUP_ITEM", in: dst, size: Self::FIXED_PART_SIZE);
        dst.write_u32(self.item_id);
        dst.write_u32(self.parent_id);
        dst.write_u8(self.item_type.0);
        dst.write_u8(self.flags.bits());
        dst.write_u32(self.icon);
        write_str(dst, &self.label)?;
        write_str(dst, &self.sublabel)?;
        write_str(dst, &self.accelerator)
    }

    fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_POPUP_ITEM", in: src, size: Self::FIXED_PART_SIZE);
        Ok(Self {
            item_id: src.read_u32(),
            parent_id: src.read_u32(),
            item_type: NowBrowserPopupItemType(src.read_u8()),
            flags: NowBrowserPopupItemFlags::from_bits_retain(src.read_u8()),
            icon: src.read_u32(),
            label: read_str(src)?,
            sublabel: read_str(src)?,
            accelerator: read_str(src)?,
        })
    }
}

/// Opens a popup anchored to a rectangle in the remote desktop.
///
/// NOW-BROWSER: NOW_BROWSER_POPUP_SHOW_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserPopupShowMsg {
    pub flags: NowBrowserPopupFlags,
    pub popup_id: u32,
    pub context: NowBrowserContext,
    pub kind: NowBrowserPopupKind,
    pub keyboard: NowBrowserPopupKeyboard,
    pub anchor: NowBrowserRect,
    pub selected_item_id: u32,
    pub font_size: u32,
    pub items: Vec<NowBrowserPopupItem>,
}

impl NowBrowserPopupShowMsg {
    const FIXED_PART_SIZE: usize = 4 + NowBrowserContext::SIZE + 2 + NowBrowserRect::SIZE + 8;

    pub fn new(
        popup_id: u32,
        context: NowBrowserContext,
        kind: NowBrowserPopupKind,
        keyboard: NowBrowserPopupKeyboard,
        anchor: NowBrowserRect,
        items: Vec<NowBrowserPopupItem>,
    ) -> Self {
        Self {
            flags: NowBrowserPopupFlags::empty(),
            popup_id,
            context,
            kind,
            keyboard,
            anchor,
            selected_item_id: 0,
            font_size: 0,
            items,
        }
    }

    #[must_use]
    pub fn with_flags(mut self, flags: NowBrowserPopupFlags) -> Self {
        self.flags = flags;
        self
    }

    pub(crate) fn decode_body(flags: u16, src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_POPUP_SHOW_MSG", in: src, size: Self::FIXED_PART_SIZE);
        let popup_id = src.read_u32();
        let context = NowBrowserContext::decode(src)?;
        let kind = NowBrowserPopupKind(src.read_u8());
        let keyboard = NowBrowserPopupKeyboard(src.read_u8());
        let anchor = NowBrowserRect::decode(src)?;
        let selected_item_id = src.read_u32();
        let font_size = src.read_u32();
        let count = read_count(src)?;
        let mut items = Vec::new();
        for _ in 0..count {
            items.push(read_record(src, NowBrowserPopupItem::decode)?);
        }
        Ok(Self {
            flags: NowBrowserPopupFlags::from_bits_retain(flags),
            popup_id,
            context,
            kind,
            keyboard,
            anchor,
            selected_item_id,
            font_size,
            items,
        })
    }
}

impl Body for NowBrowserPopupShowMsg {
    const NAME: &'static str = "NOW_BROWSER_POPUP_SHOW_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::POPUP;
    const KIND: u8 = NowBrowserPopupMsgKind::SHOW;

    fn flags(&self) -> u16 {
        self.flags.bits()
    }

    fn body_size(&self) -> usize {
        self.items.iter().fold(
            Self::FIXED_PART_SIZE.saturating_add(count_size(self.items.len())),
            |size, item| size.saturating_add(record_size(item.size())),
        )
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::FIXED_PART_SIZE);
        dst.write_u32(self.popup_id);
        self.context.encode(dst)?;
        dst.write_u8(self.kind.0);
        dst.write_u8(self.keyboard.0);
        self.anchor.encode(dst)?;
        dst.write_u32(self.selected_item_id);
        dst.write_u32(self.font_size);
        write_count(dst, self.items.len())?;
        for item in &self.items {
            write_record(dst, item.size(), |dst| item.encode(dst))?;
        }
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserPopupShowMsg);

/// Replaces the anchor, selection and items of an open popup.
///
/// NOW-BROWSER: NOW_BROWSER_POPUP_UPDATE_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserPopupUpdateMsg {
    pub popup_id: u32,
    pub anchor: NowBrowserRect,
    pub selected_item_id: u32,
    pub items: Vec<NowBrowserPopupItem>,
}

impl NowBrowserPopupUpdateMsg {
    const FIXED_PART_SIZE: usize = 4 + NowBrowserRect::SIZE + 4;

    pub fn new(popup_id: u32, anchor: NowBrowserRect, selected_item_id: u32, items: Vec<NowBrowserPopupItem>) -> Self {
        Self {
            popup_id,
            anchor,
            selected_item_id,
            items,
        }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_POPUP_UPDATE_MSG", in: src, size: Self::FIXED_PART_SIZE);
        let popup_id = src.read_u32();
        let anchor = NowBrowserRect::decode(src)?;
        let selected_item_id = src.read_u32();
        let count = read_count(src)?;
        let mut items = Vec::new();
        for _ in 0..count {
            items.push(read_record(src, NowBrowserPopupItem::decode)?);
        }
        Ok(Self {
            popup_id,
            anchor,
            selected_item_id,
            items,
        })
    }
}

impl Body for NowBrowserPopupUpdateMsg {
    const NAME: &'static str = "NOW_BROWSER_POPUP_UPDATE_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::POPUP;
    const KIND: u8 = NowBrowserPopupMsgKind::UPDATE;

    fn body_size(&self) -> usize {
        self.items.iter().fold(
            Self::FIXED_PART_SIZE.saturating_add(count_size(self.items.len())),
            |size, item| size.saturating_add(record_size(item.size())),
        )
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::FIXED_PART_SIZE);
        dst.write_u32(self.popup_id);
        self.anchor.encode(dst)?;
        dst.write_u32(self.selected_item_id);
        write_count(dst, self.items.len())?;
        for item in &self.items {
            write_record(dst, item.size(), |dst| item.encode(dst))?;
        }
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserPopupUpdateMsg);

/// Closes an open popup from the server side.
///
/// NOW-BROWSER: NOW_BROWSER_POPUP_HIDE_MSG
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserPopupHideMsg {
    pub popup_id: u32,
}

impl NowBrowserPopupHideMsg {
    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_POPUP_HIDE_MSG", in: src, size: 4);
        Ok(Self {
            popup_id: src.read_u32(),
        })
    }
}

impl Body for NowBrowserPopupHideMsg {
    const NAME: &'static str = "NOW_BROWSER_POPUP_HIDE_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::POPUP;
    const KIND: u8 = NowBrowserPopupMsgKind::HIDE;

    fn body_size(&self) -> usize {
        4
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: 4);
        dst.write_u32(self.popup_id);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserPopupHideMsg);

/// The client's one answer to an open popup.
///
/// NOW-BROWSER: NOW_BROWSER_POPUP_RSP_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserPopupRspMsg {
    pub cancelled: bool,
    pub popup_id: u32,
    pub selected: Vec<u32>,
}

impl NowBrowserPopupRspMsg {
    const CANCELLED: u16 = 0x0001;

    pub fn selected(popup_id: u32, selected: Vec<u32>) -> Self {
        Self {
            cancelled: false,
            popup_id,
            selected,
        }
    }

    pub fn cancelled(popup_id: u32) -> Self {
        Self {
            cancelled: true,
            popup_id,
            selected: Vec::new(),
        }
    }

    pub(crate) fn decode_body(flags: u16, src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_POPUP_RSP_MSG", in: src, size: 4);
        let popup_id = src.read_u32();
        let count = read_count(src)?;
        ensure_size!(ctx: "NOW_BROWSER_POPUP_RSP_MSG", in: src, size: count.saturating_mul(4));
        let selected = (0..count).map(|_| src.read_u32()).collect();
        Ok(Self {
            cancelled: flags & Self::CANCELLED != 0,
            popup_id,
            selected,
        })
    }
}

impl Body for NowBrowserPopupRspMsg {
    const NAME: &'static str = "NOW_BROWSER_POPUP_RSP_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::POPUP;
    const KIND: u8 = NowBrowserPopupMsgKind::RSP;

    fn flags(&self) -> u16 {
        if self.cancelled {
            Self::CANCELLED
        } else {
            0
        }
    }

    fn body_size(&self) -> usize {
        4usize
            .saturating_add(count_size(self.selected.len()))
            .saturating_add(self.selected.len().saturating_mul(4))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: 4);
        dst.write_u32(self.popup_id);
        write_count(dst, self.selected.len())?;
        ensure_size!(ctx: Self::NAME, in: dst, size: self.selected.len().saturating_mul(4));
        for item_id in &self.selected {
            dst.write_u32(*item_id);
        }
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserPopupRspMsg);

/// What happened in an open popup before answering.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserPopupEventKind(pub u8);

impl NowBrowserPopupEventKind {
    pub const HIGHLIGHTED: Self = Self(0);
    pub const HIGHLIGHT_CLEARED: Self = Self(1);
    pub const DELETE_REQUESTED: Self = Self(2);
}

/// Reports user interaction with an open popup before answering.
///
/// NOW-BROWSER: NOW_BROWSER_POPUP_EVENT_MSG
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserPopupEventMsg {
    pub popup_id: u32,
    pub event: NowBrowserPopupEventKind,
    pub item_id: u32,
}

impl NowBrowserPopupEventMsg {
    const SIZE: usize = 9;

    pub fn new(popup_id: u32, event: NowBrowserPopupEventKind, item_id: u32) -> Self {
        Self {
            popup_id,
            event,
            item_id,
        }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_POPUP_EVENT_MSG", in: src, size: Self::SIZE);
        Ok(Self {
            popup_id: src.read_u32(),
            event: NowBrowserPopupEventKind(src.read_u8()),
            item_id: src.read_u32(),
        })
    }
}

impl Body for NowBrowserPopupEventMsg {
    const NAME: &'static str = "NOW_BROWSER_POPUP_EVENT_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::POPUP;
    const KIND: u8 = NowBrowserPopupMsgKind::EVENT;

    fn body_size(&self) -> usize {
        Self::SIZE
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::SIZE);
        dst.write_u32(self.popup_id);
        dst.write_u8(self.event.0);
        dst.write_u32(self.item_id);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserPopupEventMsg);

/// Shows a tooltip near an anchor rectangle, or hides it when `text` is empty.
///
/// NOW-BROWSER: NOW_BROWSER_TOOLTIP_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserTooltipMsg {
    pub tab_id: u32,
    pub anchor: NowBrowserRect,
    pub text: String,
}

impl NowBrowserTooltipMsg {
    const FIXED_PART_SIZE: usize = 4 + NowBrowserRect::SIZE;

    pub fn new(tab_id: u32, anchor: NowBrowserRect, text: impl Into<String>) -> Self {
        Self {
            tab_id,
            anchor,
            text: text.into(),
        }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_TOOLTIP_MSG", in: src, size: Self::FIXED_PART_SIZE);
        Ok(Self {
            tab_id: src.read_u32(),
            anchor: NowBrowserRect::decode(src)?,
            text: read_str(src)?,
        })
    }
}

impl Body for NowBrowserTooltipMsg {
    const NAME: &'static str = "NOW_BROWSER_TOOLTIP_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::POPUP;
    const KIND: u8 = NowBrowserPopupMsgKind::TOOLTIP;

    fn body_size(&self) -> usize {
        Self::FIXED_PART_SIZE.saturating_add(str_size(&self.text))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: self.body_size());
        dst.write_u32(self.tab_id);
        self.anchor.encode(dst)?;
        write_str(dst, &self.text)
    }
}

impl_encode_via_body!(NowBrowserTooltipMsg);
