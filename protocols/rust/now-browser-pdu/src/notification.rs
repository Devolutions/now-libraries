//! Notification class messages: OS-native web notifications.

use alloc::string::String;
use alloc::vec::Vec;

use bitflags::bitflags;
use ironrdp_core::{
    ensure_size, invalid_field_err, Decode as _, DecodeResult, Encode as _, EncodeResult, ReadCursor, WriteCursor,
};
use now_proto_pdu::{NowGuid, NowMessageClass};

use crate::wire::{
    count_size, impl_encode_via_body, read_count, read_record, read_str, record_size, str_size, write_count,
    write_record, write_str, Body,
};
use crate::{NowBrowserMessageClass, NowBrowserOrigin};

bitflags! {
    /// Notification class capabilities.
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
    pub struct NowBrowserNotificationCaps: u32 {
        const SHOW = 0x0000_0001;
        const ACTIONS = 0x0000_0002;
        const REPLY = 0x0000_0004;
    }
}

bitflags! {
    /// Flags of [`NowBrowserNotificationShowMsg`].
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default)]
    pub struct NowBrowserNotificationFlags: u16 {
        const REQUIRE_INTERACTION = 0x0001;
        const SILENT = 0x0002;
        const RENOTIFY = 0x0004;
        const PERSISTENT = 0x0008;
        const RTL = 0x0010;
    }
}

/// Kind of action offered on a notification.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserNotificationActionKind(pub u8);

impl NowBrowserNotificationActionKind {
    pub const BUTTON: Self = Self(0);
    pub const TEXT_REPLY: Self = Self(1);
}

/// One action button or inline text reply on a [`NowBrowserNotificationShowMsg`].
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserNotificationAction {
    pub kind: NowBrowserNotificationActionKind,
    /// NOW_BROWSER_IMAGE_REF, 0 for none.
    pub icon: u32,
    pub title: String,
    pub placeholder: String,
}

impl NowBrowserNotificationAction {
    const FIXED_PART_SIZE: usize = 5;

    pub fn button(title: impl Into<String>, icon: u32) -> Self {
        Self {
            kind: NowBrowserNotificationActionKind::BUTTON,
            icon,
            title: title.into(),
            placeholder: String::new(),
        }
    }

    pub fn text_reply(title: impl Into<String>, placeholder: impl Into<String>, icon: u32) -> Self {
        Self {
            kind: NowBrowserNotificationActionKind::TEXT_REPLY,
            icon,
            title: title.into(),
            placeholder: placeholder.into(),
        }
    }

    fn size(&self) -> usize {
        Self::FIXED_PART_SIZE
            .saturating_add(str_size(&self.title))
            .saturating_add(str_size(&self.placeholder))
    }

    fn encode(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: "notification action", in: dst, size: Self::FIXED_PART_SIZE);
        dst.write_u8(self.kind.0);
        dst.write_u32(self.icon);
        write_str(dst, &self.title)?;
        write_str(dst, &self.placeholder)
    }

    fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "notification action", in: src, size: Self::FIXED_PART_SIZE);
        Ok(Self {
            kind: NowBrowserNotificationActionKind(src.read_u8()),
            icon: src.read_u32(),
            title: read_str(src)?,
            placeholder: read_str(src)?,
        })
    }
}

/// Shows or replaces a web notification on the client.
///
/// NOW-BROWSER: NOW_BROWSER_NOTIFICATION_SHOW_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserNotificationShowMsg {
    pub flags: NowBrowserNotificationFlags,
    pub notification_id: NowGuid,
    /// Tab that showed it, or 0 for persistent notifications.
    pub tab_id: u32,
    pub timestamp: u64,
    pub icon: u32,
    pub image: u32,
    pub badge: u32,
    pub origin: NowBrowserOrigin,
    pub title: String,
    pub body: String,
    pub lang: String,
    pub actions: Vec<NowBrowserNotificationAction>,
}

impl NowBrowserNotificationShowMsg {
    const FIXED_PART_SIZE: usize = 24;
    /// Maximum number of actions on a notification (limited by the 1-byte `actionIndex` in
    /// [`NowBrowserNotificationEventMsg`]).
    pub const MAX_ACTIONS: usize = 256;

    pub fn new(
        notification_id: NowGuid,
        tab_id: u32,
        origin: NowBrowserOrigin,
        title: impl Into<String>,
        body: impl Into<String>,
    ) -> Self {
        Self {
            flags: NowBrowserNotificationFlags::empty(),
            notification_id,
            tab_id,
            timestamp: 0,
            icon: 0,
            image: 0,
            badge: 0,
            origin,
            title: title.into(),
            body: body.into(),
            lang: String::new(),
            actions: Vec::new(),
        }
    }

    pub(crate) fn decode_body(flags: u16, src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        let notification_id = NowGuid::decode(src)?;
        ensure_size!(ctx: "NOW_BROWSER_NOTIFICATION_SHOW_MSG", in: src, size: Self::FIXED_PART_SIZE);
        let tab_id = src.read_u32();
        let timestamp = src.read_u64();
        let icon = src.read_u32();
        let image = src.read_u32();
        let badge = src.read_u32();
        let origin = NowBrowserOrigin::decode(src)?;
        let title = read_str(src)?;
        let body = read_str(src)?;
        let lang = read_str(src)?;
        let count = read_count(src)?;
        if count > Self::MAX_ACTIONS {
            return Err(invalid_field_err!("actions", "exceeds 256 notification actions"));
        }
        let mut actions = Vec::new();
        for _ in 0..count {
            actions.push(read_record(src, NowBrowserNotificationAction::decode)?);
        }
        Ok(Self {
            flags: NowBrowserNotificationFlags::from_bits_retain(flags),
            notification_id,
            tab_id,
            timestamp,
            icon,
            image,
            badge,
            origin,
            title,
            body,
            lang,
            actions,
        })
    }
}

impl Body for NowBrowserNotificationShowMsg {
    const NAME: &'static str = "NOW_BROWSER_NOTIFICATION_SHOW_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::NOTIFICATION;
    const KIND: u8 = NowBrowserNotificationMsgKind::SHOW;

    fn flags(&self) -> u16 {
        self.flags.bits()
    }

    fn body_size(&self) -> usize {
        self.notification_id
            .size()
            .saturating_add(Self::FIXED_PART_SIZE)
            .saturating_add(self.origin.size())
            .saturating_add(str_size(&self.title))
            .saturating_add(str_size(&self.body))
            .saturating_add(str_size(&self.lang))
            .saturating_add(count_size(self.actions.len()))
            .saturating_add(
                self.actions
                    .iter()
                    .fold(0usize, |acc, a| acc.saturating_add(record_size(a.size()))),
            )
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        if self.actions.len() > Self::MAX_ACTIONS {
            return Err(invalid_field_err!("actions", "exceeds 256 notification actions"));
        }
        self.notification_id.encode(dst)?;
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::FIXED_PART_SIZE);
        dst.write_u32(self.tab_id);
        dst.write_u64(self.timestamp);
        dst.write_u32(self.icon);
        dst.write_u32(self.image);
        dst.write_u32(self.badge);
        self.origin.encode(dst)?;
        write_str(dst, &self.title)?;
        write_str(dst, &self.body)?;
        write_str(dst, &self.lang)?;
        write_count(dst, self.actions.len())?;
        for action in &self.actions {
            write_record(dst, action.size(), |dst| action.encode(dst))?;
        }
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserNotificationShowMsg);

/// Closes a shown notification.
///
/// NOW-BROWSER: NOW_BROWSER_NOTIFICATION_CLOSE_MSG
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserNotificationCloseMsg {
    pub notification_id: NowGuid,
}

impl NowBrowserNotificationCloseMsg {
    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        Ok(Self {
            notification_id: NowGuid::decode(src)?,
        })
    }
}

impl Body for NowBrowserNotificationCloseMsg {
    const NAME: &'static str = "NOW_BROWSER_NOTIFICATION_CLOSE_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::NOTIFICATION;
    const KIND: u8 = NowBrowserNotificationMsgKind::CLOSE;

    fn body_size(&self) -> usize {
        self.notification_id.size()
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        self.notification_id.encode(dst)
    }
}

impl_encode_via_body!(NowBrowserNotificationCloseMsg);

/// User interaction reported for a notification.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserNotificationEventKind(pub u8);

impl NowBrowserNotificationEventKind {
    pub const CLICKED: Self = Self(0);
    pub const CLOSED: Self = Self(1);
    pub const ACTION_CLICKED: Self = Self(2);
    pub const REPLY_SENT: Self = Self(3);
    pub const BLOCKED: Self = Self(4);
}

/// Reports how the user interacted with a notification.
///
/// NOW-BROWSER: NOW_BROWSER_NOTIFICATION_EVENT_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserNotificationEventMsg {
    pub notification_id: NowGuid,
    pub event: NowBrowserNotificationEventKind,
    pub action_index: u8,
    pub reply: String,
}

impl NowBrowserNotificationEventMsg {
    pub fn new(notification_id: NowGuid, event: NowBrowserNotificationEventKind) -> Self {
        Self {
            notification_id,
            event,
            action_index: 0,
            reply: String::new(),
        }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        let notification_id = NowGuid::decode(src)?;
        ensure_size!(ctx: "NOW_BROWSER_NOTIFICATION_EVENT_MSG", in: src, size: 2);
        let event = NowBrowserNotificationEventKind(src.read_u8());
        let action_index = src.read_u8();
        let reply = read_str(src)?;
        Ok(Self {
            notification_id,
            event,
            action_index,
            reply,
        })
    }
}

impl Body for NowBrowserNotificationEventMsg {
    const NAME: &'static str = "NOW_BROWSER_NOTIFICATION_EVENT_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::NOTIFICATION;
    const KIND: u8 = NowBrowserNotificationMsgKind::EVENT;

    fn body_size(&self) -> usize {
        self.notification_id
            .size()
            .saturating_add(2)
            .saturating_add(str_size(&self.reply))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        self.notification_id.encode(dst)?;
        ensure_size!(ctx: Self::NAME, in: dst, size: 2);
        dst.write_u8(self.event.0);
        dst.write_u8(self.action_index);
        write_str(dst, &self.reply)
    }
}

impl_encode_via_body!(NowBrowserNotificationEventMsg);

/// Message types of the notification class.
pub struct NowBrowserNotificationMsgKind;

impl NowBrowserNotificationMsgKind {
    pub const SHOW: u8 = 0x01;
    pub const CLOSE: u8 = 0x02;
    pub const EVENT: u8 = 0x03;
}
