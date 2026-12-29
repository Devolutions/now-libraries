//! Channel class messages: capabilities, resynchronization and cancellation.

use alloc::string::String;
use alloc::vec::Vec;

use bitflags::bitflags;
use ironrdp_core::{ensure_size, invalid_field_err, DecodeResult, EncodeResult, ReadCursor, WriteCursor};
use now_proto_pdu::{NowMessageClass, NowProtoError};

use crate::wire::{
    count_size, impl_encode_via_body, read_count, read_record, read_str, record_size, str_size, write_count,
    write_record, write_str, Body,
};
use crate::{
    NowBrowserCancelReason, NowBrowserCredCaps, NowBrowserDownloadCaps, NowBrowserEnvCaps, NowBrowserHandoffCaps,
    NowBrowserMediaCaps, NowBrowserMessageClass, NowBrowserNotificationCaps, NowBrowserPickerCaps, NowBrowserPopupCaps,
    NowBrowserTabCaps, NowBrowserTextCaps, NowBrowserTransferCaps,
};

/// The protocol version this crate implements.
pub const NOW_BROWSER_VERSION_MAJOR: u16 = 1;
pub const NOW_BROWSER_VERSION_MINOR: u16 = 0;

/// The largest message a side accepts unless it says otherwise.
pub const DEFAULT_MAX_MESSAGE_SIZE: u32 = 1024 * 1024;
/// The smallest `maxMessageSize` a side may announce, so a 64 KiB transfer chunk always fits.
pub const MIN_MAX_MESSAGE_SIZE: u32 = 128 * 1024;

bitflags! {
    /// Prompt class capabilities.
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
    pub struct NowBrowserPromptCaps: u32 {
        const PERMISSION = 0x0000_0001;
        const JS_DIALOG = 0x0000_0002;
        const HTTP_AUTH = 0x0000_0004;
        const CONFIRM = 0x0000_0008;
        const CHOOSER_USB = 0x0000_0010;
        const CHOOSER_HID = 0x0000_0020;
        const CHOOSER_SERIAL = 0x0000_0040;
        const CHOOSER_BLUETOOTH = 0x0000_0080;
        const CHOOSER_CAPTURE = 0x0000_0100;
        const IDENTITY = 0x0000_0200;
        const APP_INSTALL = 0x0000_0400;
        const SITE_PERMISSIONS = 0x0000_0800;
    }
}

/// The capability flags of one message class.
///
/// NOW-BROWSER: NOW_BROWSER_CAPABILITY
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserCapability {
    pub class: NowMessageClass,
    pub flags: u32,
}

impl NowBrowserCapability {
    const SIZE: usize = 5;
}

/// Capabilities of a side, sent by the client first and echoed by the server with what both
/// support.
///
/// NOW-BROWSER: NOW_BROWSER_CAPSET_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserCapsetMsg {
    pub version_major: u16,
    pub version_minor: u16,
    /// The heartbeat interval hint in seconds, as NOW-PROTO's capset carries it.
    pub heartbeat_interval: Option<u32>,
    pub max_message_size: u32,
    pub max_image_cache_size: u32,
    /// At most one entry per class.
    pub capabilities: Vec<NowBrowserCapability>,
    /// The client user's interface languages as comma-separated BCP 47 tags; empty from the server.
    pub languages: String,
    /// The sending implementation and version, for diagnostics.
    pub client_name: String,
}

impl NowBrowserCapsetMsg {
    const SET_HEARTBEAT: u16 = 0x0001;
    const FIXED_PART_SIZE: usize = 16;

    pub fn new(client_name: impl Into<String>) -> Self {
        Self {
            version_major: NOW_BROWSER_VERSION_MAJOR,
            version_minor: NOW_BROWSER_VERSION_MINOR,
            heartbeat_interval: None,
            max_message_size: DEFAULT_MAX_MESSAGE_SIZE,
            max_image_cache_size: 0,
            capabilities: Vec::new(),
            languages: String::new(),
            client_name: client_name.into(),
        }
    }

    /// Sets the flags of `class`, replacing any it had; empty flags remove the class.
    #[must_use]
    pub fn with_capability(mut self, class: NowMessageClass, flags: u32) -> Self {
        self.capabilities.retain(|capability| capability.class != class);
        if flags != 0 {
            self.capabilities.push(NowBrowserCapability { class, flags });
        }
        self
    }

    #[must_use]
    pub fn with_prompt_caps(self, caps: NowBrowserPromptCaps) -> Self {
        self.with_capability(NowBrowserMessageClass::PROMPT, caps.bits())
    }

    #[must_use]
    pub fn with_tab_caps(self, caps: NowBrowserTabCaps) -> Self {
        self.with_capability(NowBrowserMessageClass::TAB, caps.bits())
    }

    #[must_use]
    pub fn with_download_caps(self, caps: NowBrowserDownloadCaps) -> Self {
        self.with_capability(NowBrowserMessageClass::DOWNLOAD, caps.bits())
    }

    #[must_use]
    pub fn with_popup_caps(self, caps: NowBrowserPopupCaps) -> Self {
        self.with_capability(NowBrowserMessageClass::POPUP, caps.bits())
    }

    #[must_use]
    pub fn with_transfer_caps(self, caps: NowBrowserTransferCaps) -> Self {
        self.with_capability(NowBrowserMessageClass::TRANSFER, caps.bits())
    }

    #[must_use]
    pub fn with_handoff_caps(self, caps: NowBrowserHandoffCaps) -> Self {
        self.with_capability(NowBrowserMessageClass::HANDOFF, caps.bits())
    }

    #[must_use]
    pub fn with_env_caps(self, caps: NowBrowserEnvCaps) -> Self {
        self.with_capability(NowBrowserMessageClass::ENV, caps.bits())
    }

    #[must_use]
    pub fn with_picker_caps(self, caps: NowBrowserPickerCaps) -> Self {
        self.with_capability(NowBrowserMessageClass::PICKER, caps.bits())
    }

    #[must_use]
    pub fn with_notification_caps(self, caps: NowBrowserNotificationCaps) -> Self {
        self.with_capability(NowBrowserMessageClass::NOTIFICATION, caps.bits())
    }

    #[must_use]
    pub fn with_media_caps(self, caps: NowBrowserMediaCaps) -> Self {
        self.with_capability(NowBrowserMessageClass::MEDIA, caps.bits())
    }

    #[must_use]
    pub fn with_text_caps(self, caps: NowBrowserTextCaps) -> Self {
        self.with_capability(NowBrowserMessageClass::TEXT, caps.bits())
    }

    #[must_use]
    pub fn with_cred_caps(self, caps: NowBrowserCredCaps) -> Self {
        self.with_capability(NowBrowserMessageClass::CRED, caps.bits())
    }

    #[must_use]
    pub fn with_max_image_cache_size(mut self, max_image_cache_size: u32) -> Self {
        self.max_image_cache_size = max_image_cache_size;
        self
    }

    #[must_use]
    pub fn with_languages(mut self, languages: impl Into<String>) -> Self {
        self.languages = languages.into();
        self
    }

    /// The flags announced for `class`, 0 if none.
    pub fn flags(&self, class: NowMessageClass) -> u32 {
        self.capabilities
            .iter()
            .find(|capability| capability.class == class)
            .map_or(0, |capability| capability.flags)
    }

    /// The prompt class flags, with unknown ones dropped.
    pub fn prompt_caps(&self) -> NowBrowserPromptCaps {
        NowBrowserPromptCaps::from_bits_truncate(self.flags(NowBrowserMessageClass::PROMPT))
    }

    /// The tab class flags, with unknown ones dropped.
    pub fn tab_caps(&self) -> NowBrowserTabCaps {
        NowBrowserTabCaps::from_bits_truncate(self.flags(NowBrowserMessageClass::TAB))
    }

    /// The download class flags, with unknown ones dropped.
    pub fn download_caps(&self) -> NowBrowserDownloadCaps {
        NowBrowserDownloadCaps::from_bits_truncate(self.flags(NowBrowserMessageClass::DOWNLOAD))
    }

    /// The popup class flags, with unknown ones dropped.
    pub fn popup_caps(&self) -> NowBrowserPopupCaps {
        NowBrowserPopupCaps::from_bits_truncate(self.flags(NowBrowserMessageClass::POPUP))
    }

    /// The transfer class flags, with unknown ones dropped.
    pub fn transfer_caps(&self) -> NowBrowserTransferCaps {
        NowBrowserTransferCaps::from_bits_truncate(self.flags(NowBrowserMessageClass::TRANSFER))
    }

    /// The handoff class flags, with unknown ones dropped.
    pub fn handoff_caps(&self) -> NowBrowserHandoffCaps {
        NowBrowserHandoffCaps::from_bits_truncate(self.flags(NowBrowserMessageClass::HANDOFF))
    }

    /// The environment class flags, with unknown ones dropped.
    pub fn env_caps(&self) -> NowBrowserEnvCaps {
        NowBrowserEnvCaps::from_bits_truncate(self.flags(NowBrowserMessageClass::ENV))
    }

    /// The picker class flags, with unknown ones dropped.
    pub fn picker_caps(&self) -> NowBrowserPickerCaps {
        NowBrowserPickerCaps::from_bits_truncate(self.flags(NowBrowserMessageClass::PICKER))
    }

    /// The notification class flags, with unknown ones dropped.
    pub fn notification_caps(&self) -> NowBrowserNotificationCaps {
        NowBrowserNotificationCaps::from_bits_truncate(self.flags(NowBrowserMessageClass::NOTIFICATION))
    }

    /// The media class flags, with unknown ones dropped.
    pub fn media_caps(&self) -> NowBrowserMediaCaps {
        NowBrowserMediaCaps::from_bits_truncate(self.flags(NowBrowserMessageClass::MEDIA))
    }

    /// The text input class flags, with unknown ones dropped.
    pub fn text_caps(&self) -> NowBrowserTextCaps {
        NowBrowserTextCaps::from_bits_truncate(self.flags(NowBrowserMessageClass::TEXT))
    }

    /// The credential class flags, with unknown ones dropped.
    pub fn cred_caps(&self) -> NowBrowserCredCaps {
        NowBrowserCredCaps::from_bits_truncate(self.flags(NowBrowserMessageClass::CRED))
    }

    /// The server's reply to this capset from a client: the client's major version and the smaller
    /// minor version, the smaller heartbeat hint, message size and image cache, the capabilities
    /// both sides support whose prerequisites are also negotiated, and no languages.
    ///
    /// Fails with [`NowProtoError::ProtocolVersion`] when the major versions differ; the server then
    /// closes the channel with that error instead of replying.
    pub fn negotiate(&self, server: &Self) -> Result<Self, NowProtoError> {
        if self.version_major != server.version_major {
            return Err(NowProtoError::ProtocolVersion);
        }
        let mut reply = Self::new(server.client_name.clone());
        reply.version_major = self.version_major;
        reply.version_minor = self.version_minor.min(server.version_minor);
        reply.heartbeat_interval = match (self.heartbeat_interval, server.heartbeat_interval) {
            (Some(client), Some(server)) => Some(client.min(server)),
            (client, server) => client.or(server),
        };
        reply.max_message_size = self.max_message_size.min(server.max_message_size);
        reply.max_image_cache_size = self.max_image_cache_size.min(server.max_image_cache_size);
        for capability in &self.capabilities {
            reply = reply.with_capability(capability.class, capability.flags & server.flags(capability.class));
        }
        Ok(reply.without_missing_prerequisites())
    }

    /// Checks the server's reply to this capset, sent by this client: the same major version, a
    /// minor version, message size, image cache and heartbeat hint no larger than this capset's, no
    /// flag this capset does not set, no flag whose prerequisites are missing, and no languages.
    ///
    /// Fails with [`NowProtoError::InvalidRequest`], the code the client then closes the channel with.
    pub fn check_reply(&self, reply: &Self) -> Result<(), NowProtoError> {
        let heartbeat_ok = match (self.heartbeat_interval, reply.heartbeat_interval) {
            (Some(own), Some(replied)) => replied <= own,
            (Some(_), None) => false,
            (None, _) => true,
        };
        let flags_ok = reply.capabilities.iter().all(|capability| {
            capability.flags & !self.flags(capability.class) == 0
                && reply
                    .capabilities
                    .iter()
                    .filter(|other| other.class == capability.class)
                    .count()
                    == 1
        });
        let valid = reply.version_major == self.version_major
            && reply.version_minor <= self.version_minor
            && reply.max_message_size <= self.max_message_size
            && reply.max_message_size >= MIN_MAX_MESSAGE_SIZE
            && reply.max_image_cache_size <= self.max_image_cache_size
            && heartbeat_ok
            && flags_ok
            && reply.missing_prerequisite().is_none()
            && reply.languages.is_empty();
        if valid {
            Ok(())
        } else {
            Err(NowProtoError::InvalidRequest)
        }
    }

    /// Clears the flags whose prerequisites are not set, until none is left.
    fn without_missing_prerequisites(mut self) -> Self {
        while let Some(dependency) = self.missing_prerequisite() {
            let flags = self.flags(dependency.class) & !dependency.flag;
            self = self.with_capability(dependency.class, flags);
        }
        self
    }

    /// A set flag whose prerequisites are not set.
    fn missing_prerequisite(&self) -> Option<&'static CapabilityDependency> {
        CAPABILITY_DEPENDENCIES.iter().find(|dependency| {
            self.flags(dependency.class) & dependency.flag != 0
                && !dependency
                    .requires
                    .iter()
                    .any(|all_of| all_of.iter().all(|&(class, flag)| self.flags(class) & flag == flag))
        })
    }
}

/// A capability flag that only works with others.
struct CapabilityDependency {
    class: NowMessageClass,
    flag: u32,
    /// Alternatives, any of which is enough; each lists flags that must all be set.
    requires: &'static [&'static [(NowMessageClass, u32)]],
}

const TRANSFER_READ: (NowMessageClass, u32) = (NowBrowserMessageClass::TRANSFER, NowBrowserTransferCaps::READ.bits());
const TRANSFER_WRITE: (NowMessageClass, u32) = (NowBrowserMessageClass::TRANSFER, NowBrowserTransferCaps::WRITE.bits());
const TRANSFER_PUSH: (NowMessageClass, u32) = (NowBrowserMessageClass::TRANSFER, NowBrowserTransferCaps::PUSH.bits());
const PICKER_DELIVER_STREAM: (NowMessageClass, u32) = (
    NowBrowserMessageClass::PICKER,
    NowBrowserPickerCaps::DELIVER_STREAM.bits(),
);
const PICKER_DELIVER_DRIVE: (NowMessageClass, u32) = (
    NowBrowserMessageClass::PICKER,
    NowBrowserPickerCaps::DELIVER_DRIVE.bits(),
);
const HANDOFF_SHARE: (NowMessageClass, u32) = (NowBrowserMessageClass::HANDOFF, NowBrowserHandoffCaps::SHARE.bits());
const NOTIFICATION_SHOW: (NowMessageClass, u32) = (
    NowBrowserMessageClass::NOTIFICATION,
    NowBrowserNotificationCaps::SHOW.bits(),
);

/// NOW-BROWSER: Capability Dependencies
const CAPABILITY_DEPENDENCIES: &[CapabilityDependency] = &[
    // NOW_BROWSER_CAP_DOWNLOAD_DELIVER needs NOW_BROWSER_CAP_TRANSFER_PUSH.
    CapabilityDependency {
        class: NowBrowserMessageClass::DOWNLOAD,
        flag: NowBrowserDownloadCaps::DELIVER.bits(),
        requires: &[&[TRANSFER_PUSH]],
    },
    // NOW_BROWSER_CAP_PICKER_DELIVER_STREAM needs NOW_BROWSER_CAP_TRANSFER_READ.
    CapabilityDependency {
        class: NowBrowserMessageClass::PICKER,
        flag: NowBrowserPickerCaps::DELIVER_STREAM.bits(),
        requires: &[&[TRANSFER_READ]],
    },
    // NOW_BROWSER_CAP_PICKER_FILE_OPEN and NOW_BROWSER_CAP_PICKER_FOLDER need a delivery:
    // NOW_BROWSER_CAP_PICKER_DELIVER_STREAM or NOW_BROWSER_CAP_PICKER_DELIVER_DRIVE.
    CapabilityDependency {
        class: NowBrowserMessageClass::PICKER,
        flag: NowBrowserPickerCaps::FILE_OPEN.bits(),
        requires: &[&[PICKER_DELIVER_STREAM], &[PICKER_DELIVER_DRIVE]],
    },
    CapabilityDependency {
        class: NowBrowserMessageClass::PICKER,
        flag: NowBrowserPickerCaps::FOLDER.bits(),
        requires: &[&[PICKER_DELIVER_STREAM], &[PICKER_DELIVER_DRIVE]],
    },
    // NOW_BROWSER_CAP_PICKER_FILE_SAVE and NOW_BROWSER_CAP_PICKER_WRITE need a writable delivery:
    // NOW_BROWSER_CAP_PICKER_DELIVER_STREAM with NOW_BROWSER_CAP_TRANSFER_WRITE, or
    // NOW_BROWSER_CAP_PICKER_DELIVER_DRIVE.
    CapabilityDependency {
        class: NowBrowserMessageClass::PICKER,
        flag: NowBrowserPickerCaps::FILE_SAVE.bits(),
        requires: &[&[PICKER_DELIVER_STREAM, TRANSFER_WRITE], &[PICKER_DELIVER_DRIVE]],
    },
    CapabilityDependency {
        class: NowBrowserMessageClass::PICKER,
        flag: NowBrowserPickerCaps::WRITE.bits(),
        requires: &[&[PICKER_DELIVER_STREAM, TRANSFER_WRITE], &[PICKER_DELIVER_DRIVE]],
    },
    // NOW_BROWSER_CAP_HANDOFF_SHARE_FILES needs NOW_BROWSER_CAP_HANDOFF_SHARE and
    // NOW_BROWSER_CAP_TRANSFER_READ.
    CapabilityDependency {
        class: NowBrowserMessageClass::HANDOFF,
        flag: NowBrowserHandoffCaps::SHARE_FILES.bits(),
        requires: &[&[HANDOFF_SHARE, TRANSFER_READ]],
    },
    // NOW_BROWSER_CAP_NOTIFICATION_ACTIONS and NOW_BROWSER_CAP_NOTIFICATION_REPLY need
    // NOW_BROWSER_CAP_NOTIFICATION_SHOW.
    CapabilityDependency {
        class: NowBrowserMessageClass::NOTIFICATION,
        flag: NowBrowserNotificationCaps::ACTIONS.bits(),
        requires: &[&[NOTIFICATION_SHOW]],
    },
    CapabilityDependency {
        class: NowBrowserMessageClass::NOTIFICATION,
        flag: NowBrowserNotificationCaps::REPLY.bits(),
        requires: &[&[NOTIFICATION_SHOW]],
    },
];

impl Body for NowBrowserCapsetMsg {
    const NAME: &'static str = "NOW_BROWSER_CAPSET_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::CHANNEL;
    const KIND: u8 = NowBrowserChannelMsgKind::CAPSET;

    fn flags(&self) -> u16 {
        if self.heartbeat_interval.is_some() {
            Self::SET_HEARTBEAT
        } else {
            0
        }
    }

    fn body_size(&self) -> usize {
        Self::FIXED_PART_SIZE
            .saturating_add(count_size(self.capabilities.len()))
            .saturating_add(
                self.capabilities
                    .len()
                    .saturating_mul(record_size(NowBrowserCapability::SIZE)),
            )
            .saturating_add(str_size(&self.languages))
            .saturating_add(str_size(&self.client_name))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        // The receiver closes the channel on either, so refuse to send them.
        if self.max_message_size < MIN_MAX_MESSAGE_SIZE {
            return Err(invalid_field_err!("maxMessageSize", "below the minimum"));
        }
        if self.capabilities.iter().enumerate().any(|(index, capability)| {
            self.capabilities
                .iter()
                .take(index)
                .any(|earlier| earlier.class == capability.class)
        }) {
            return Err(invalid_field_err!("capabilities", "class listed twice"));
        }
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::FIXED_PART_SIZE);
        dst.write_u16(self.version_major);
        dst.write_u16(self.version_minor);
        dst.write_u32(self.heartbeat_interval.unwrap_or(0));
        dst.write_u32(self.max_message_size);
        dst.write_u32(self.max_image_cache_size);
        write_count(dst, self.capabilities.len())?;
        for capability in &self.capabilities {
            write_record(dst, NowBrowserCapability::SIZE, |dst| {
                ensure_size!(ctx: "NOW_BROWSER_CAPABILITY", in: dst, size: NowBrowserCapability::SIZE);
                dst.write_u8(capability.class.0);
                dst.write_u32(capability.flags);
                Ok(())
            })?;
        }
        write_str(dst, &self.languages)?;
        write_str(dst, &self.client_name)
    }
}

impl_encode_via_body!(NowBrowserCapsetMsg);

impl NowBrowserCapsetMsg {
    pub(crate) fn decode_body(flags: u16, src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_CAPSET_MSG", in: src, size: Self::FIXED_PART_SIZE);
        let version_major = src.read_u16();
        let version_minor = src.read_u16();
        let heartbeat = src.read_u32();
        let max_message_size = src.read_u32();
        if max_message_size < MIN_MAX_MESSAGE_SIZE {
            return Err(invalid_field_err!("maxMessageSize", "below the minimum"));
        }
        let max_image_cache_size = src.read_u32();
        let count = read_count(src)?;
        let mut capabilities = Vec::new();
        for _ in 0..count {
            let capability = read_record(src, |src| {
                ensure_size!(ctx: "NOW_BROWSER_CAPABILITY", in: src, size: NowBrowserCapability::SIZE);
                let class = NowMessageClass(src.read_u8());
                let flags = src.read_u32();
                Ok(NowBrowserCapability { class, flags })
            })?;
            if capabilities
                .iter()
                .any(|existing: &NowBrowserCapability| existing.class == capability.class)
            {
                return Err(invalid_field_err!("capabilities", "class listed twice"));
            }
            capabilities.push(capability);
        }
        Ok(Self {
            version_major,
            version_minor,
            heartbeat_interval: (flags & Self::SET_HEARTBEAT != 0).then_some(heartbeat),
            max_message_size,
            max_image_cache_size,
            capabilities,
            languages: read_str(src)?,
            client_name: read_str(src)?,
        })
    }
}

/// From the client, asks the server to resend the state the client renders; from the server, marks
/// where that state starts, so the client clears its image cache there rather than when it asked.
///
/// NOW-BROWSER: NOW_BROWSER_RESYNC_MSG
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct NowBrowserResyncMsg;

impl Body for NowBrowserResyncMsg {
    const NAME: &'static str = "NOW_BROWSER_RESYNC_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::CHANNEL;
    const KIND: u8 = NowBrowserChannelMsgKind::RESYNC;

    fn body_size(&self) -> usize {
        0
    }

    fn encode_body(&self, _dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserResyncMsg);

/// Cancels an outstanding request that has no dedicated cancel/hide message of its own
/// (`PromptReq` `(0x22, 0x01)`, `PopupShow` `(0x23, 0x01)`, and `PickerReq` `(0x24, 0x01)` use
/// their own cancel/hide messages; other requests such as `SitePermissionsReq` `(0x22, 0x07)` use
/// this message).
///
/// NOW-BROWSER: NOW_BROWSER_CANCEL_MSG
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserCancelMsg {
    pub request_class: NowMessageClass,
    pub request_kind: u8,
    pub request_id: u32,
    pub reason: NowBrowserCancelReason,
}

impl NowBrowserCancelMsg {
    const SIZE: usize = 7;

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_CANCEL_MSG", in: src, size: Self::SIZE);
        Ok(Self {
            request_class: NowMessageClass(src.read_u8()),
            request_kind: src.read_u8(),
            request_id: src.read_u32(),
            reason: NowBrowserCancelReason(src.read_u8()),
        })
    }
}

impl Body for NowBrowserCancelMsg {
    const NAME: &'static str = "NOW_BROWSER_CANCEL_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::CHANNEL;
    const KIND: u8 = NowBrowserChannelMsgKind::CANCEL;

    fn body_size(&self) -> usize {
        Self::SIZE
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::SIZE);
        dst.write_u8(self.request_class.0);
        dst.write_u8(self.request_kind);
        dst.write_u32(self.request_id);
        dst.write_u8(self.reason.0);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserCancelMsg);

/// Message types of the channel class.
pub struct NowBrowserChannelMsgKind;

impl NowBrowserChannelMsgKind {
    pub const CAPSET: u8 = 0x01;
    pub const RESYNC: u8 = 0x02;
    pub const CANCEL: u8 = 0x03;
}
