//! Prompt class messages: questions the server asks the user through the client.

use alloc::string::String;
use alloc::vec::Vec;

use bitflags::bitflags;
use ironrdp_core::{
    ensure_size, invalid_field_err, Decode as _, DecodeResult, Encode as _, EncodeResult, IntoOwned as _, ReadCursor,
    WriteCursor,
};
use now_proto_pdu::{NowMessageClass, NowStatus, NowStatusError};

use crate::wire::{
    alloc_payload_buf, count_size, impl_encode_via_body, payload_size, read_count, read_payload, read_record, read_str,
    record_size, str_size, write_count, write_payload_len, write_record, write_str, Body,
};
use crate::{NowBrowserContext, NowBrowserDecision, NowBrowserMessageClass, NowBrowserOrigin};

/// Message types of the prompt class.
pub struct NowBrowserPromptMsgKind;

impl NowBrowserPromptMsgKind {
    pub const REQ: u8 = 0x01;
    pub const RSP: u8 = 0x02;
    pub const CANCEL: u8 = 0x03;
    pub const CHOOSER_ITEMS: u8 = 0x04;
    pub const CHOOSER_STATE: u8 = 0x05;
    pub const CHOOSER_ACTION: u8 = 0x06;
    pub const SITE_PERMISSIONS_REQ: u8 = 0x07;
    pub const SITE_PERMISSIONS_RSP: u8 = 0x08;
    pub const SITE_PERMISSION_SET: u8 = 0x09;
}

/// What a prompt asks, which defines its payloads.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserPromptKind(pub u16);

impl NowBrowserPromptKind {
    pub const PERMISSION: Self = Self(0x0001);
    pub const JS_ALERT: Self = Self(0x0002);
    pub const JS_CONFIRM: Self = Self(0x0003);
    pub const JS_PROMPT: Self = Self(0x0004);
    pub const LEAVE_PAGE: Self = Self(0x0005);
    pub const HTTP_AUTH: Self = Self(0x0006);
    pub const CONFIRMATION: Self = Self(0x0007);
    pub const CHOOSER: Self = Self(0x0008);
    pub const IDENTITY: Self = Self(0x0009);
    pub const APP_INSTALL: Self = Self(0x000A);

    fn is_js_dialog(self) -> bool {
        (Self::JS_ALERT.0..=Self::LEAVE_PAGE.0).contains(&self.0)
    }

    /// Whether NOW-BROWSER 1.0 defines this kind.
    fn is_known(self) -> bool {
        (Self::PERMISSION.0..=Self::APP_INSTALL.0).contains(&self.0)
    }
}

bitflags! {
    /// Presentation hints of a prompt request.
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
    pub struct NowBrowserPromptFlags: u16 {
        const USER_GESTURE = 0x0001;
        const QUIET = 0x0002;
        /// The page waits for the answer.
        const TAB_MODAL = 0x0004;
        const EMBEDDED = 0x0008;
        /// For Leave page (`0x0005`), the navigation reloads the page rather than leaving it.
        const RELOAD = 0x0010;
    }
}

bitflags! {
    /// Flags of an HTTP sign-in prompt payload.
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default)]
    pub struct NowBrowserHttpAuthFlags: u8 {
        const PROXY = 0x01;
        const FAILED = 0x02;
        const INSECURE = 0x04;
    }
}

/// Kind of confirmation prompt (`0x0007`).
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserConfirmationKind(pub u16);

impl NowBrowserConfirmationKind {
    pub const FOLDER_UPLOAD: Self = Self(0x0001);
    pub const DANGEROUS_SAVE: Self = Self(0x0002);
    pub const BLOCKED_LOCATION: Self = Self(0x0003);
    pub const FORM_RESUBMISSION: Self = Self(0x0004);
    pub const FILE_EDITING: Self = Self(0x0005);
}

bitflags! {
    /// How long a permission answer lasts. Decoding keeps unknown flags, so the server's check
    /// against the scopes it offered sees them.
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
    pub struct NowBrowserScope: u32 {
        const ONCE = 0x0000_0001;
        const SESSION = 0x0000_0002;
        const PERSISTENT = 0x0000_0004;
    }
}

/// A permission a page asks for.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserPermission(pub u16);

impl NowBrowserPermission {
    pub const LOCATION: Self = Self(0x0001);
    pub const NOTIFICATIONS: Self = Self(0x0002);
    pub const CAMERA: Self = Self(0x0003);
    pub const MICROPHONE: Self = Self(0x0004);
    pub const CAMERA_PAN_TILT_ZOOM: Self = Self(0x0005);
    pub const CLIPBOARD: Self = Self(0x0006);
    pub const MIDI: Self = Self(0x0007);
    pub const MIDI_SYSEX: Self = Self(0x0008);
    pub const PROTECTED_CONTENT: Self = Self(0x0009);
    pub const PERSISTENT_STORAGE: Self = Self(0x000A);
    pub const IDLE_DETECTION: Self = Self(0x000B);
    pub const WINDOW_MANAGEMENT: Self = Self(0x000C);
    pub const LOCAL_FONTS: Self = Self(0x000D);
    pub const STORAGE_ACCESS: Self = Self(0x000E);
    pub const TOP_LEVEL_STORAGE_ACCESS: Self = Self(0x000F);
    pub const FILE_EDITING: Self = Self(0x0010);
    pub const AUTOMATIC_DOWNLOADS: Self = Self(0x0011);
    pub const POPUPS: Self = Self(0x0012);
    pub const KEYBOARD_LOCK: Self = Self(0x0013);
    pub const POINTER_LOCK: Self = Self(0x0014);
    pub const MOTION_SENSORS: Self = Self(0x0015);
    pub const NFC: Self = Self(0x0016);
    pub const VIRTUAL_REALITY: Self = Self(0x0017);
    pub const AUGMENTED_REALITY: Self = Self(0x0018);
    pub const HAND_TRACKING: Self = Self(0x0019);
    pub const CAPTURED_SURFACE_CONTROL: Self = Self(0x001A);
    pub const LOCAL_NETWORK_ACCESS: Self = Self(0x001B);
    pub const PAYMENT_HANDLER: Self = Self(0x001C);
    pub const PROTOCOL_HANDLER: Self = Self(0x001D);
    pub const WEB_APP_INSTALLATION: Self = Self(0x001E);
    pub const WEB_PRINTING: Self = Self(0x001F);
    pub const SMART_CARD: Self = Self(0x0020);
    pub const FILE_VIEWING: Self = Self(0x0021);
}

/// One permission of a permission prompt.
///
/// NOW-BROWSER: NOW_BROWSER_PERMISSION_REQUEST
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserPermissionRequest {
    pub permission: NowBrowserPermission,
    /// The user may grant the others of the prompt without this one.
    pub optional: bool,
    /// The permission's name in the negotiated language, for clients that do not know it.
    pub label: String,
    pub detail: String,
}

impl NowBrowserPermissionRequest {
    fn size(&self) -> usize {
        4usize
            .saturating_add(str_size(&self.label))
            .saturating_add(str_size(&self.detail))
    }

    fn encode(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: "NOW_BROWSER_PERMISSION_REQUEST", in: dst, size: 4);
        dst.write_u16(self.permission.0);
        dst.write_u16(u16::from(self.optional));
        write_str(dst, &self.label)?;
        write_str(dst, &self.detail)
    }

    fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_PERMISSION_REQUEST", in: src, size: 4);
        let permission = NowBrowserPermission(src.read_u16());
        let optional = src.read_u16() & 0x0001 != 0;
        Ok(Self {
            permission,
            optional,
            label: read_str(src)?,
            detail: read_str(src)?,
        })
    }
}

/// Which JavaScript dialog a page opened.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum NowBrowserJsDialog {
    Alert,
    Confirm,
    Prompt,
    /// The page asks to confirm leaving it.
    LeavePage,
}

impl NowBrowserJsDialog {
    fn kind(self) -> NowBrowserPromptKind {
        match self {
            Self::Alert => NowBrowserPromptKind::JS_ALERT,
            Self::Confirm => NowBrowserPromptKind::JS_CONFIRM,
            Self::Prompt => NowBrowserPromptKind::JS_PROMPT,
            Self::LeavePage => NowBrowserPromptKind::LEAVE_PAGE,
        }
    }
}

/// Kind of device or capture chooser in [`NowBrowserPromptPayload::Chooser`].
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserChooserKind(pub u8);

impl NowBrowserChooserKind {
    pub const USB: Self = Self(0x01);
    pub const HID: Self = Self(0x02);
    pub const SERIAL: Self = Self(0x03);
    pub const BLUETOOTH: Self = Self(0x04);
    pub const CAPTURE: Self = Self(0x05);
}

bitflags! {
    /// Flags of [`NowBrowserPromptPayload::Chooser`].
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default)]
    pub struct NowBrowserChooserFlags: u8 {
        const MULTIPLE = 0x01;
        const RESCAN = 0x02;
        const AUDIO = 0x04;
    }
}

bitflags! {
    /// Flags of [`NowBrowserIdentityAccount`].
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default)]
    pub struct NowBrowserIdentityAccountFlags: u8 {
        const RETURNING = 0x01;
    }
}

/// One federated sign-in account in [`NowBrowserPromptPayload::Identity`].
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserIdentityAccount {
    pub account_id: String,
    pub name: String,
    pub email: String,
    /// NOW_BROWSER_IMAGE_REF, 0 for none.
    pub picture: u32,
    pub flags: NowBrowserIdentityAccountFlags,
}

impl NowBrowserIdentityAccount {
    pub fn new(
        account_id: impl Into<String>,
        name: impl Into<String>,
        email: impl Into<String>,
        picture: u32,
        flags: NowBrowserIdentityAccountFlags,
    ) -> Self {
        Self {
            account_id: account_id.into(),
            name: name.into(),
            email: email.into(),
            picture,
            flags,
        }
    }

    fn size(&self) -> usize {
        str_size(&self.account_id)
            .saturating_add(str_size(&self.name))
            .saturating_add(str_size(&self.email))
            .saturating_add(5)
    }

    fn encode(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        write_str(dst, &self.account_id)?;
        write_str(dst, &self.name)?;
        write_str(dst, &self.email)?;
        ensure_size!(ctx: "identity account", in: dst, size: 5);
        dst.write_u32(self.picture);
        dst.write_u8(self.flags.bits());
        Ok(())
    }

    fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        let account_id = read_str(src)?;
        let name = read_str(src)?;
        let email = read_str(src)?;
        ensure_size!(ctx: "identity account", in: src, size: 5);
        let picture = src.read_u32();
        let flags = NowBrowserIdentityAccountFlags::from_bits_retain(src.read_u8());
        Ok(Self {
            account_id,
            name,
            email,
            picture,
            flags,
        })
    }
}

/// The question a prompt request asks.
#[derive(Debug, Clone, PartialEq, Eq)]
pub enum NowBrowserPromptPayload {
    Permission {
        /// The answer scopes the server accepts.
        scopes: NowBrowserScope,
        permissions: Vec<NowBrowserPermissionRequest>,
    },
    JsDialog {
        dialog: NowBrowserJsDialog,
        /// Page-controlled, except for leave-page dialogs.
        message: String,
        /// The default text of a JavaScript prompt.
        default_value: String,
    },
    HttpAuth {
        /// 0x01 proxy, 0x02 the previous attempt failed, 0x04 the connection is not secure.
        flags: u8,
        realm: String,
        scheme: String,
    },
    Confirmation {
        confirmation: u16,
        count: u32,
        subject: String,
        message: String,
    },
    Chooser {
        chooser: NowBrowserChooserKind,
        flags: NowBrowserChooserFlags,
        message: String,
    },
    Identity {
        provider: NowBrowserOrigin,
        accounts: Vec<NowBrowserIdentityAccount>,
    },
    AppInstall {
        name: String,
        start_url: String,
        /// NOW_BROWSER_IMAGE_REF, 0 for none.
        icon: u32,
    },
    /// A kind this crate does not model, as its payload encodes it.
    Other {
        kind: NowBrowserPromptKind,
        payload: Vec<u8>,
    },
}

impl NowBrowserPromptPayload {
    pub fn kind(&self) -> NowBrowserPromptKind {
        match self {
            Self::Permission { .. } => NowBrowserPromptKind::PERMISSION,
            Self::JsDialog { dialog, .. } => dialog.kind(),
            Self::HttpAuth { .. } => NowBrowserPromptKind::HTTP_AUTH,
            Self::Confirmation { .. } => NowBrowserPromptKind::CONFIRMATION,
            Self::Chooser { .. } => NowBrowserPromptKind::CHOOSER,
            Self::Identity { .. } => NowBrowserPromptKind::IDENTITY,
            Self::AppInstall { .. } => NowBrowserPromptKind::APP_INSTALL,
            Self::Other { kind, .. } => *kind,
        }
    }

    fn size(&self) -> usize {
        match self {
            Self::Permission { permissions, .. } => permissions.iter().fold(
                4usize.saturating_add(count_size(permissions.len())),
                |size, permission| size.saturating_add(record_size(permission.size())),
            ),
            Self::JsDialog {
                message, default_value, ..
            } => str_size(message).saturating_add(str_size(default_value)),
            Self::HttpAuth { realm, scheme, .. } => {
                1usize.saturating_add(str_size(realm)).saturating_add(str_size(scheme))
            }
            Self::Confirmation { subject, message, .. } => 6usize
                .saturating_add(str_size(subject))
                .saturating_add(str_size(message)),
            Self::Chooser { message, .. } => 2usize.saturating_add(str_size(message)),
            Self::Identity { provider, accounts } => provider
                .size()
                .saturating_add(count_size(accounts.len()))
                .saturating_add(
                    accounts
                        .iter()
                        .fold(0usize, |acc, a| acc.saturating_add(record_size(a.size()))),
                ),
            Self::AppInstall { name, start_url, .. } => {
                str_size(name).saturating_add(str_size(start_url)).saturating_add(4)
            }
            Self::Other { payload, .. } => payload.len(),
        }
    }

    fn encode(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        match self {
            Self::Permission { scopes, permissions } => {
                ensure_size!(ctx: "permission prompt", in: dst, size: 4);
                dst.write_u32(scopes.bits());
                write_count(dst, permissions.len())?;
                for permission in permissions {
                    write_record(dst, permission.size(), |dst| permission.encode(dst))?;
                }
                Ok(())
            }
            Self::JsDialog {
                message, default_value, ..
            } => {
                write_str(dst, message)?;
                write_str(dst, default_value)
            }
            Self::HttpAuth { flags, realm, scheme } => {
                ensure_size!(ctx: "HTTP sign-in prompt", in: dst, size: 1);
                dst.write_u8(*flags);
                write_str(dst, realm)?;
                write_str(dst, scheme)
            }
            Self::Confirmation {
                confirmation,
                count,
                subject,
                message,
            } => {
                ensure_size!(ctx: "confirmation prompt", in: dst, size: 6);
                dst.write_u16(*confirmation);
                dst.write_u32(*count);
                write_str(dst, subject)?;
                write_str(dst, message)
            }
            Self::Chooser {
                chooser,
                flags,
                message,
            } => {
                ensure_size!(ctx: "chooser prompt", in: dst, size: 2);
                dst.write_u8(chooser.0);
                dst.write_u8(flags.bits());
                write_str(dst, message)
            }
            Self::Identity { provider, accounts } => {
                provider.encode(dst)?;
                write_count(dst, accounts.len())?;
                for account in accounts {
                    write_record(dst, account.size(), |dst| account.encode(dst))?;
                }
                Ok(())
            }
            Self::AppInstall { name, start_url, icon } => {
                write_str(dst, name)?;
                write_str(dst, start_url)?;
                ensure_size!(ctx: "app install prompt", in: dst, size: 4);
                dst.write_u32(*icon);
                Ok(())
            }
            Self::Other { payload, .. } => {
                ensure_size!(ctx: "prompt payload", in: dst, size: payload.len());
                dst.write_slice(payload);
                Ok(())
            }
        }
    }

    fn decode(kind: NowBrowserPromptKind, src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        if kind == NowBrowserPromptKind::PERMISSION {
            ensure_size!(ctx: "permission prompt", in: src, size: 4);
            let scopes = NowBrowserScope::from_bits_retain(src.read_u32());
            let count = read_count(src)?;
            let mut permissions = Vec::new();
            for _ in 0..count {
                permissions.push(read_record(src, NowBrowserPermissionRequest::decode)?);
            }
            Ok(Self::Permission { scopes, permissions })
        } else if kind.is_js_dialog() {
            let dialog = match kind {
                NowBrowserPromptKind::JS_ALERT => NowBrowserJsDialog::Alert,
                NowBrowserPromptKind::JS_CONFIRM => NowBrowserJsDialog::Confirm,
                NowBrowserPromptKind::JS_PROMPT => NowBrowserJsDialog::Prompt,
                _ => NowBrowserJsDialog::LeavePage,
            };
            Ok(Self::JsDialog {
                dialog,
                message: read_str(src)?,
                default_value: read_str(src)?,
            })
        } else if kind == NowBrowserPromptKind::HTTP_AUTH {
            ensure_size!(ctx: "HTTP sign-in prompt", in: src, size: 1);
            let flags = src.read_u8();
            Ok(Self::HttpAuth {
                flags,
                realm: read_str(src)?,
                scheme: read_str(src)?,
            })
        } else if kind == NowBrowserPromptKind::CONFIRMATION {
            ensure_size!(ctx: "confirmation prompt", in: src, size: 6);
            let confirmation = src.read_u16();
            let count = src.read_u32();
            Ok(Self::Confirmation {
                confirmation,
                count,
                subject: read_str(src)?,
                message: read_str(src)?,
            })
        } else if kind == NowBrowserPromptKind::CHOOSER {
            ensure_size!(ctx: "chooser prompt", in: src, size: 2);
            let chooser = NowBrowserChooserKind(src.read_u8());
            let flags = NowBrowserChooserFlags::from_bits_retain(src.read_u8());
            Ok(Self::Chooser {
                chooser,
                flags,
                message: read_str(src)?,
            })
        } else if kind == NowBrowserPromptKind::IDENTITY {
            let provider = NowBrowserOrigin::decode(src)?;
            let count = read_count(src)?;
            let mut accounts = Vec::new();
            for _ in 0..count {
                accounts.push(read_record(src, NowBrowserIdentityAccount::decode)?);
            }
            Ok(Self::Identity { provider, accounts })
        } else if kind == NowBrowserPromptKind::APP_INSTALL {
            let name = read_str(src)?;
            let start_url = read_str(src)?;
            ensure_size!(ctx: "app install prompt", in: src, size: 4);
            let icon = src.read_u32();
            Ok(Self::AppInstall { name, start_url, icon })
        } else {
            Ok(Self::Other {
                kind,
                payload: src.read_remaining().to_vec(),
            })
        }
    }
}

/// A question for the user.
///
/// NOW-BROWSER: NOW_BROWSER_PROMPT_REQ_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserPromptReqMsg {
    pub flags: NowBrowserPromptFlags,
    pub request_id: u32,
    pub context: NowBrowserContext,
    /// Seconds after which the server cancels the prompt, or 0.
    pub timeout: u32,
    pub origin: NowBrowserOrigin,
    /// The top-level page's origin when [`NowBrowserPromptFlags::EMBEDDED`] is set.
    pub embedder_origin: NowBrowserOrigin,
    /// The server's title in the negotiated language.
    pub title: String,
    pub payload: NowBrowserPromptPayload,
}

impl NowBrowserPromptReqMsg {
    const FIXED_PART_SIZE: usize = 18;

    pub fn new(
        request_id: u32,
        context: NowBrowserContext,
        origin: NowBrowserOrigin,
        title: impl Into<String>,
        payload: NowBrowserPromptPayload,
    ) -> Self {
        Self {
            flags: NowBrowserPromptFlags::empty(),
            request_id,
            context,
            timeout: 0,
            origin,
            embedder_origin: NowBrowserOrigin::default(),
            title: title.into(),
            payload,
        }
    }

    #[must_use]
    pub fn with_flags(mut self, flags: NowBrowserPromptFlags) -> Self {
        self.flags = flags;
        self
    }

    pub fn kind(&self) -> NowBrowserPromptKind {
        self.payload.kind()
    }

    pub(crate) fn decode_body(flags: u16, src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_PROMPT_REQ_MSG", in: src, size: Self::FIXED_PART_SIZE);
        let request_id = src.read_u32();
        let context = NowBrowserContext::decode(src)?;
        let kind = NowBrowserPromptKind(src.read_u16());
        let timeout = src.read_u32();
        let origin = NowBrowserOrigin::decode(src)?;
        let embedder_origin = NowBrowserOrigin::decode(src)?;
        let title = read_str(src)?;
        let payload = NowBrowserPromptPayload::decode(kind, &mut ReadCursor::new(read_payload(src)?))?;
        Ok(Self {
            flags: NowBrowserPromptFlags::from_bits_retain(flags),
            request_id,
            context,
            timeout,
            origin,
            embedder_origin,
            title,
            payload,
        })
    }
}

impl Body for NowBrowserPromptReqMsg {
    const NAME: &'static str = "NOW_BROWSER_PROMPT_REQ_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::PROMPT;
    const KIND: u8 = NowBrowserPromptMsgKind::REQ;

    fn flags(&self) -> u16 {
        self.flags.bits()
    }

    fn body_size(&self) -> usize {
        Self::FIXED_PART_SIZE
            .saturating_add(self.origin.size())
            .saturating_add(self.embedder_origin.size())
            .saturating_add(str_size(&self.title))
            .saturating_add(payload_size(self.payload.size()))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::FIXED_PART_SIZE);
        dst.write_u32(self.request_id);
        self.context.encode(dst)?;
        dst.write_u16(self.payload.kind().0);
        dst.write_u32(self.timeout);
        self.origin.encode(dst)?;
        self.embedder_origin.encode(dst)?;
        write_str(dst, &self.title)?;
        write_payload_len(dst, self.payload.size())?;
        self.payload.encode(dst)
    }
}

impl_encode_via_body!(NowBrowserPromptReqMsg);

/// What the user answered beyond the decision.
#[derive(Clone, PartialEq, Eq)]
pub enum NowBrowserPromptAnswer {
    None,
    /// A permission prompt's answer: the scope chosen and one decision per requested permission.
    Permission {
        scope: NowBrowserScope,
        answers: Vec<NowBrowserDecision>,
    },
    /// The text entered in a JavaScript prompt.
    Text(String),
    /// HTTP sign-in credentials. Sensitive: passwords are redacted in `Debug` output.
    Credentials {
        username: String,
        password: String,
    },
    /// The items chosen in a chooser.
    Chooser {
        items: Vec<u32>,
        /// 0x01: share audio, for capture sources.
        flags: u8,
    },
    /// The identifier of the account chosen in an identity account chooser.
    Account(String),
    /// The answer to a prompt of a kind this crate does not know, as its payload encodes it.
    Other(Vec<u8>),
}

impl core::fmt::Debug for NowBrowserPromptAnswer {
    fn fmt(&self, f: &mut core::fmt::Formatter<'_>) -> core::fmt::Result {
        match self {
            Self::None => f.write_str("None"),
            Self::Permission { scope, answers } => f
                .debug_struct("Permission")
                .field("scope", scope)
                .field("answers", answers)
                .finish(),
            Self::Text(text) => f.debug_tuple("Text").field(text).finish(),
            Self::Credentials { username, .. } => f
                .debug_struct("Credentials")
                .field("username", username)
                .field("password", &"<redacted>")
                .finish(),
            Self::Chooser { items, flags } => f
                .debug_struct("Chooser")
                .field("items", items)
                .field("flags", flags)
                .finish(),
            Self::Account(account) => f.debug_tuple("Account").field(account).finish(),
            Self::Other(payload) => f.debug_struct("Other").field("payload_len", &payload.len()).finish(),
        }
    }
}

impl NowBrowserPromptAnswer {
    fn size(&self) -> usize {
        match self {
            Self::None => 0,
            Self::Permission { answers, .. } => 4usize
                .saturating_add(count_size(answers.len()))
                .saturating_add(answers.len()),
            Self::Text(text) => str_size(text),
            Self::Credentials { username, password } => str_size(username).saturating_add(str_size(password)),
            Self::Chooser { items, .. } => count_size(items.len())
                .saturating_add(items.len().saturating_mul(4))
                .saturating_add(1),
            Self::Account(account) => str_size(account),
            Self::Other(payload) => payload.len(),
        }
    }

    fn encode(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        match self {
            Self::None => Ok(()),
            Self::Permission { scope, answers } => {
                ensure_size!(ctx: "permission answer", in: dst, size: 4);
                dst.write_u32(scope.bits());
                write_count(dst, answers.len())?;
                ensure_size!(ctx: "permission answer", in: dst, size: answers.len());
                for answer in answers {
                    dst.write_u8(answer.to_u8());
                }
                Ok(())
            }
            Self::Text(text) => write_str(dst, text),
            Self::Credentials { username, password } => {
                write_str(dst, username)?;
                write_str(dst, password)
            }
            Self::Chooser { items, flags } => {
                write_count(dst, items.len())?;
                ensure_size!(ctx: "chooser answer", in: dst, size: items.len().saturating_mul(4).saturating_add(1));
                for item in items {
                    dst.write_u32(*item);
                }
                dst.write_u8(*flags);
                Ok(())
            }
            Self::Account(account) => write_str(dst, account),
            Self::Other(payload) => {
                ensure_size!(ctx: "answer payload", in: dst, size: payload.len());
                dst.write_slice(payload);
                Ok(())
            }
        }
    }

    /// Decodes the answer to a prompt of `kind` from a successful response's payload.
    ///
    /// A payload the kind requires for `decision` must be present: every permission answer has one,
    /// and so does an allowed JavaScript prompt, HTTP sign-in, chooser or identity account prompt.
    /// Bytes after the fields the kind defines are ignored, as is a payload where the kind defines
    /// none. A kind this crate does not know gives its payload as [`Self::Other`].
    pub fn decode(kind: NowBrowserPromptKind, decision: NowBrowserDecision, payload: &[u8]) -> DecodeResult<Self> {
        let allowed = decision == NowBrowserDecision::Allow;
        let required = kind == NowBrowserPromptKind::PERMISSION
            || (allowed
                && [
                    NowBrowserPromptKind::JS_PROMPT,
                    NowBrowserPromptKind::HTTP_AUTH,
                    NowBrowserPromptKind::CHOOSER,
                    NowBrowserPromptKind::IDENTITY,
                ]
                .contains(&kind));
        if payload.is_empty() {
            if required {
                return Err(invalid_field_err!("payload", "missing answer payload"));
            }
            return Ok(Self::None);
        }
        let src = &mut ReadCursor::new(payload);
        if kind == NowBrowserPromptKind::PERMISSION {
            ensure_size!(ctx: "permission answer", in: src, size: 4);
            let scope = NowBrowserScope::from_bits_retain(src.read_u32());
            let count = read_count(src)?;
            let mut answers = Vec::new();
            for _ in 0..count {
                answers.push(NowBrowserDecision::decode(src)?);
            }
            Ok(Self::Permission { scope, answers })
        } else if !required {
            if kind.is_known() {
                Ok(Self::None)
            } else {
                Ok(Self::Other(payload.to_vec()))
            }
        } else if kind == NowBrowserPromptKind::JS_PROMPT {
            Ok(Self::Text(read_str(src)?))
        } else if kind == NowBrowserPromptKind::HTTP_AUTH {
            Ok(Self::Credentials {
                username: read_str(src)?,
                password: read_str(src)?,
            })
        } else if kind == NowBrowserPromptKind::CHOOSER {
            let count = read_count(src)?;
            ensure_size!(ctx: "chooser answer", in: src, size: count.saturating_mul(4).saturating_add(1));
            let items = (0..count).map(|_| src.read_u32()).collect();
            Ok(Self::Chooser {
                items,
                flags: src.read_u8(),
            })
        } else {
            Ok(Self::Account(read_str(src)?))
        }
    }
}

/// The client's one answer to a prompt.
///
/// NOW-BROWSER: NOW_BROWSER_PROMPT_RSP_MSG
#[derive(Clone, PartialEq, Eq)]
pub struct NowBrowserPromptRspMsg {
    suppress: bool,
    request_id: u32,
    status: NowStatus<'static>,
    decision: NowBrowserDecision,
    payload: Vec<u8>,
}

impl core::fmt::Debug for NowBrowserPromptRspMsg {
    fn fmt(&self, f: &mut core::fmt::Formatter<'_>) -> core::fmt::Result {
        f.debug_struct("NowBrowserPromptRspMsg")
            .field("suppress", &self.suppress)
            .field("request_id", &self.request_id)
            .field("status", &self.status)
            .field("decision", &self.decision)
            .field("payload_len", &self.payload.len())
            .finish()
    }
}

impl NowBrowserPromptRspMsg {
    const SUPPRESS: u16 = 0x0001;

    /// A successful answer.
    pub fn new(request_id: u32, decision: NowBrowserDecision, answer: &NowBrowserPromptAnswer) -> EncodeResult<Self> {
        let mut payload = alloc_payload_buf(answer.size())?;
        answer.encode(&mut WriteCursor::new(&mut payload))?;
        Ok(Self {
            suppress: false,
            request_id,
            status: NowStatus::new_success(),
            decision,
            payload,
        })
    }

    /// An answer reporting that the client failed; the server treats the prompt as dismissed.
    pub fn from_error(request_id: u32, error: impl Into<NowStatusError>) -> Self {
        Self {
            suppress: false,
            request_id,
            status: NowStatus::new_error(error),
            decision: NowBrowserDecision::Dismiss,
            payload: Vec::new(),
        }
    }

    #[must_use]
    pub fn with_suppress(mut self, suppress: bool) -> Self {
        self.suppress = suppress;
        self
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

    /// The user asked not to be asked again by this page.
    pub fn suppress(&self) -> bool {
        self.suppress
    }

    /// The answer, read as the answer to a prompt of `kind`.
    ///
    /// A response with an error status has no answer.
    pub fn answer(&self, kind: NowBrowserPromptKind) -> DecodeResult<NowBrowserPromptAnswer> {
        if self.status.to_result().is_err() {
            return Ok(NowBrowserPromptAnswer::None);
        }
        NowBrowserPromptAnswer::decode(kind, self.decision, &self.payload)
    }

    pub(crate) fn decode_body(flags: u16, src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_PROMPT_RSP_MSG", in: src, size: 4);
        let request_id = src.read_u32();
        let status = NowStatus::decode(src)?.into_owned();
        let decision = NowBrowserDecision::decode(src)?;
        let payload = read_payload(src)?.to_vec();
        Ok(Self {
            suppress: flags & Self::SUPPRESS != 0,
            request_id,
            status,
            decision,
            payload,
        })
    }
}

impl Body for NowBrowserPromptRspMsg {
    const NAME: &'static str = "NOW_BROWSER_PROMPT_RSP_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::PROMPT;
    const KIND: u8 = NowBrowserPromptMsgKind::RSP;

    fn flags(&self) -> u16 {
        if self.suppress {
            Self::SUPPRESS
        } else {
            0
        }
    }

    fn body_size(&self) -> usize {
        4usize
            .saturating_add(self.status.size())
            .saturating_add(1)
            .saturating_add(payload_size(self.payload.len()))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: 4);
        dst.write_u32(self.request_id);
        self.status.encode(dst)?;
        ensure_size!(ctx: Self::NAME, in: dst, size: 1);
        dst.write_u8(self.decision.to_u8());
        write_payload_len(dst, self.payload.len())?;
        ensure_size!(ctx: Self::NAME, in: dst, size: self.payload.len());
        dst.write_slice(&self.payload);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserPromptRspMsg);

/// Why a request was withdrawn.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserCancelReason(pub u8);

impl NowBrowserCancelReason {
    /// Withdrawn by the requester: the page, or for a request the client made, the client or its user.
    pub const WITHDRAWN: Self = Self(0);
    pub const NAVIGATION: Self = Self(1);
    pub const TAB_CLOSED: Self = Self(2);
    pub const TIMEOUT: Self = Self(3);
    pub const ANSWERED_ELSEWHERE: Self = Self(4);
}

/// Withdraws a prompt; the client sends no answer for it.
///
/// NOW-BROWSER: NOW_BROWSER_PROMPT_CANCEL_MSG
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserPromptCancelMsg {
    pub request_id: u32,
    pub reason: NowBrowserCancelReason,
}

impl NowBrowserPromptCancelMsg {
    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_PROMPT_CANCEL_MSG", in: src, size: 5);
        Ok(Self {
            request_id: src.read_u32(),
            reason: NowBrowserCancelReason(src.read_u8()),
        })
    }
}

impl Body for NowBrowserPromptCancelMsg {
    const NAME: &'static str = "NOW_BROWSER_PROMPT_CANCEL_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::PROMPT;
    const KIND: u8 = NowBrowserPromptMsgKind::CANCEL;

    fn body_size(&self) -> usize {
        5
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: 5);
        dst.write_u32(self.request_id);
        dst.write_u8(self.reason.0);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserPromptCancelMsg);

/// Stored setting for a site permission. Unknown values are preserved for forward compatibility.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserSitePermissionSetting(pub u8);

impl NowBrowserSitePermissionSetting {
    pub const ASK: Self = Self(0);
    pub const ALLOW: Self = Self(1);
    pub const BLOCK: Self = Self(2);

    fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "site permission setting", in: src, size: 1);
        Ok(Self(src.read_u8()))
    }
}

bitflags! {
    /// Flags of a [`NowBrowserSitePermissionEntry`].
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default)]
    pub struct NowBrowserSitePermissionFlags: u8 {
        /// The setting is fixed by policy and shown read-only on the client.
        const POLICY = 0x01;
    }
}

/// One stored permission entry returned by [`NowBrowserSitePermissionsRspMsg`].
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserSitePermissionEntry {
    pub origin: NowBrowserOrigin,
    pub permission: NowBrowserPermission,
    pub setting: NowBrowserSitePermissionSetting,
    pub flags: NowBrowserSitePermissionFlags,
    pub label: String,
}

impl NowBrowserSitePermissionEntry {
    const FIXED_PART_SIZE: usize = 4;

    pub fn new(
        origin: NowBrowserOrigin,
        permission: NowBrowserPermission,
        setting: NowBrowserSitePermissionSetting,
        flags: NowBrowserSitePermissionFlags,
        label: impl Into<String>,
    ) -> Self {
        Self {
            origin,
            permission,
            setting,
            flags,
            label: label.into(),
        }
    }

    fn size(&self) -> usize {
        Self::FIXED_PART_SIZE
            .saturating_add(self.origin.size())
            .saturating_add(str_size(&self.label))
    }

    fn encode(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        self.origin.encode(dst)?;
        ensure_size!(ctx: "NOW_BROWSER_SITE_PERMISSION_ENTRY", in: dst, size: Self::FIXED_PART_SIZE);
        dst.write_u16(self.permission.0);
        dst.write_u8(self.setting.0);
        dst.write_u8(self.flags.bits());
        write_str(dst, &self.label)
    }

    fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        let origin = NowBrowserOrigin::decode(src)?;
        ensure_size!(ctx: "NOW_BROWSER_SITE_PERMISSION_ENTRY", in: src, size: Self::FIXED_PART_SIZE);
        let permission = NowBrowserPermission(src.read_u16());
        let setting = NowBrowserSitePermissionSetting::decode(src)?;
        let flags = NowBrowserSitePermissionFlags::from_bits_retain(src.read_u8());
        let label = read_str(src)?;
        Ok(Self {
            origin,
            permission,
            setting,
            flags,
            label,
        })
    }
}

/// Asks for stored permissions of one origin, or all origins when `origin` is empty.
///
/// NOW-BROWSER: NOW_BROWSER_SITE_PERMISSIONS_REQ_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserSitePermissionsReqMsg {
    pub request_id: u32,
    /// Serialized origin, or empty for all stored origins.
    pub origin: String,
}

impl NowBrowserSitePermissionsReqMsg {
    pub fn new(request_id: u32, origin: impl Into<String>) -> Self {
        Self {
            request_id,
            origin: origin.into(),
        }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_SITE_PERMISSIONS_REQ_MSG", in: src, size: 4);
        Ok(Self {
            request_id: src.read_u32(),
            origin: read_str(src)?,
        })
    }
}

impl Body for NowBrowserSitePermissionsReqMsg {
    const NAME: &'static str = "NOW_BROWSER_SITE_PERMISSIONS_REQ_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::PROMPT;
    const KIND: u8 = NowBrowserPromptMsgKind::SITE_PERMISSIONS_REQ;

    fn body_size(&self) -> usize {
        4usize.saturating_add(str_size(&self.origin))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: 4);
        dst.write_u32(self.request_id);
        write_str(dst, &self.origin)
    }
}

impl_encode_via_body!(NowBrowserSitePermissionsReqMsg);

/// Answer to [`NowBrowserSitePermissionsReqMsg`], or unsolicited update when `request_id` is 0.
///
/// NOW-BROWSER: NOW_BROWSER_SITE_PERMISSIONS_RSP_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserSitePermissionsRspMsg {
    request_id: u32,
    status: NowStatus<'static>,
    entries: Vec<NowBrowserSitePermissionEntry>,
}

impl NowBrowserSitePermissionsRspMsg {
    pub fn new(request_id: u32, entries: Vec<NowBrowserSitePermissionEntry>) -> Self {
        Self {
            request_id,
            status: NowStatus::new_success(),
            entries,
        }
    }

    pub fn from_error(request_id: u32, error: impl Into<NowStatusError>) -> Self {
        Self {
            request_id,
            status: NowStatus::new_error(error),
            entries: Vec::new(),
        }
    }

    pub fn to_result(&self) -> Result<(), NowStatusError> {
        self.status.to_result()
    }

    pub fn request_id(&self) -> u32 {
        self.request_id
    }

    pub fn entries(&self) -> &[NowBrowserSitePermissionEntry] {
        &self.entries
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_SITE_PERMISSIONS_RSP_MSG", in: src, size: 4);
        let request_id = src.read_u32();
        let status = NowStatus::decode(src)?.into_owned();
        let count = read_count(src)?;
        let mut entries = Vec::new();
        for _ in 0..count {
            entries.push(read_record(src, NowBrowserSitePermissionEntry::decode)?);
        }
        if status.to_result().is_err() {
            return Ok(Self {
                request_id,
                status,
                entries: Vec::new(),
            });
        }
        Ok(Self {
            request_id,
            status,
            entries,
        })
    }
}

impl Body for NowBrowserSitePermissionsRspMsg {
    const NAME: &'static str = "NOW_BROWSER_SITE_PERMISSIONS_RSP_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::PROMPT;
    const KIND: u8 = NowBrowserPromptMsgKind::SITE_PERMISSIONS_RSP;

    fn body_size(&self) -> usize {
        self.entries.iter().fold(
            4usize
                .saturating_add(self.status.size())
                .saturating_add(count_size(self.entries.len())),
            |size, entry| size.saturating_add(record_size(entry.size())),
        )
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: 4);
        dst.write_u32(self.request_id);
        self.status.encode(dst)?;
        write_count(dst, self.entries.len())?;
        for entry in &self.entries {
            write_record(dst, entry.size(), |dst| entry.encode(dst))?;
        }
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserSitePermissionsRspMsg);

/// Changes a stored permission for a non-empty, non-opaque origin.
///
/// NOW-BROWSER: NOW_BROWSER_SITE_PERMISSION_SET_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserSitePermissionSetMsg {
    pub origin: String,
    pub permission: NowBrowserPermission,
    pub setting: NowBrowserSitePermissionSetting,
}

impl NowBrowserSitePermissionSetMsg {
    pub fn new(
        origin: impl Into<String>,
        permission: NowBrowserPermission,
        setting: NowBrowserSitePermissionSetting,
    ) -> EncodeResult<Self> {
        let origin = origin.into();
        if origin.is_empty() || origin == NowBrowserOrigin::OPAQUE {
            return Err(invalid_field_err!(
                "origin",
                "site permission origin must identify a site"
            ));
        }
        Ok(Self {
            origin,
            permission,
            setting,
        })
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        let origin = read_str(src)?;
        if origin.is_empty() || origin == NowBrowserOrigin::OPAQUE {
            return Err(invalid_field_err!(
                "origin",
                "site permission origin must identify a site"
            ));
        }
        ensure_size!(ctx: "NOW_BROWSER_SITE_PERMISSION_SET_MSG", in: src, size: 3);
        let permission = NowBrowserPermission(src.read_u16());
        let setting = NowBrowserSitePermissionSetting::decode(src)?;
        Ok(Self {
            origin,
            permission,
            setting,
        })
    }
}

impl Body for NowBrowserSitePermissionSetMsg {
    const NAME: &'static str = "NOW_BROWSER_SITE_PERMISSION_SET_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::PROMPT;
    const KIND: u8 = NowBrowserPromptMsgKind::SITE_PERMISSION_SET;

    fn body_size(&self) -> usize {
        str_size(&self.origin).saturating_add(3)
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        if self.origin.is_empty() || self.origin == NowBrowserOrigin::OPAQUE {
            return Err(invalid_field_err!(
                "origin",
                "site permission origin must identify a site"
            ));
        }
        write_str(dst, &self.origin)?;
        ensure_size!(ctx: Self::NAME, in: dst, size: 3);
        dst.write_u16(self.permission.0);
        dst.write_u8(self.setting.0);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserSitePermissionSetMsg);

/// Operation on an item in [`NowBrowserChooserItemsMsg`].
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserChooserItemOp(pub u8);

impl NowBrowserChooserItemOp {
    pub const UPSERT: Self = Self(0);
    pub const REMOVE: Self = Self(1);
}

bitflags! {
    /// Flags of a [`NowBrowserChooserItem`].
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default)]
    pub struct NowBrowserChooserItemFlags: u8 {
        const PAIRED = 0x01;
        const CONNECTED = 0x02;
        const WINDOW = 0x04;
        const SCREEN = 0x08;
        const TAB = 0x10;
    }
}

/// One item in [`NowBrowserChooserItemsMsg`].
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserChooserItem {
    pub item_id: u32,
    pub operation: NowBrowserChooserItemOp,
    pub flags: NowBrowserChooserItemFlags,
    /// Signal strength 0..=4 for wireless devices, or `0xFF` when not applicable.
    pub signal: u8,
    /// NOW_BROWSER_IMAGE_REF, 0 for none.
    pub image: u32,
    pub label: String,
    pub detail: String,
}

impl NowBrowserChooserItem {
    const FIXED_PART_SIZE: usize = 11;
    pub const NO_SIGNAL: u8 = 0xFF;

    pub fn upsert(item_id: u32, label: impl Into<String>, detail: impl Into<String>) -> Self {
        Self {
            item_id,
            operation: NowBrowserChooserItemOp::UPSERT,
            flags: NowBrowserChooserItemFlags::empty(),
            signal: Self::NO_SIGNAL,
            image: 0,
            label: label.into(),
            detail: detail.into(),
        }
    }

    pub fn remove(item_id: u32) -> Self {
        Self {
            item_id,
            operation: NowBrowserChooserItemOp::REMOVE,
            flags: NowBrowserChooserItemFlags::empty(),
            signal: Self::NO_SIGNAL,
            image: 0,
            label: String::new(),
            detail: String::new(),
        }
    }

    fn size(&self) -> usize {
        Self::FIXED_PART_SIZE
            .saturating_add(str_size(&self.label))
            .saturating_add(str_size(&self.detail))
    }

    fn encode(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: "chooser item", in: dst, size: Self::FIXED_PART_SIZE);
        dst.write_u32(self.item_id);
        dst.write_u8(self.operation.0);
        dst.write_u8(self.flags.bits());
        dst.write_u8(self.signal);
        dst.write_u32(self.image);
        write_str(dst, &self.label)?;
        write_str(dst, &self.detail)
    }

    fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "chooser item", in: src, size: Self::FIXED_PART_SIZE);
        Ok(Self {
            item_id: src.read_u32(),
            operation: NowBrowserChooserItemOp(src.read_u8()),
            flags: NowBrowserChooserItemFlags::from_bits_retain(src.read_u8()),
            signal: src.read_u8(),
            image: src.read_u32(),
            label: read_str(src)?,
            detail: read_str(src)?,
        })
    }
}

/// Adds, updates, or removes items in an open chooser prompt.
///
/// NOW-BROWSER: NOW_BROWSER_CHOOSER_ITEMS_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserChooserItemsMsg {
    pub replace: bool,
    pub request_id: u32,
    pub items: Vec<NowBrowserChooserItem>,
}

impl NowBrowserChooserItemsMsg {
    const REPLACE: u16 = 0x0001;

    pub fn new(request_id: u32, replace: bool, items: Vec<NowBrowserChooserItem>) -> Self {
        Self {
            replace,
            request_id,
            items,
        }
    }

    pub(crate) fn decode_body(flags: u16, src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_CHOOSER_ITEMS_MSG", in: src, size: 4);
        let request_id = src.read_u32();
        let count = read_count(src)?;
        let mut items = Vec::new();
        for _ in 0..count {
            items.push(read_record(src, NowBrowserChooserItem::decode)?);
        }
        Ok(Self {
            replace: flags & Self::REPLACE != 0,
            request_id,
            items,
        })
    }
}

impl Body for NowBrowserChooserItemsMsg {
    const NAME: &'static str = "NOW_BROWSER_CHOOSER_ITEMS_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::PROMPT;
    const KIND: u8 = NowBrowserPromptMsgKind::CHOOSER_ITEMS;

    fn flags(&self) -> u16 {
        if self.replace {
            Self::REPLACE
        } else {
            0
        }
    }

    fn body_size(&self) -> usize {
        4usize.saturating_add(count_size(self.items.len())).saturating_add(
            self.items
                .iter()
                .fold(0usize, |acc, item| acc.saturating_add(record_size(item.size()))),
        )
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: 4);
        dst.write_u32(self.request_id);
        write_count(dst, self.items.len())?;
        for item in &self.items {
            write_record(dst, item.size(), |dst| item.encode(dst))?;
        }
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserChooserItemsMsg);

/// Discovery state reported in [`NowBrowserChooserStateMsg`].
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserChooserState(pub u8);

impl NowBrowserChooserState {
    pub const IDLE: Self = Self(0);
    pub const SCANNING: Self = Self(1);
    pub const ADAPTER_OFF: Self = Self(2);
    pub const NO_PERMISSION: Self = Self(3);
    pub const ADAPTER_MISSING: Self = Self(4);
}

/// Reports scanning or adapter state for an open chooser prompt.
///
/// NOW-BROWSER: NOW_BROWSER_CHOOSER_STATE_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserChooserStateMsg {
    pub request_id: u32,
    pub state: NowBrowserChooserState,
    pub message: String,
}

impl NowBrowserChooserStateMsg {
    pub fn new(request_id: u32, state: NowBrowserChooserState, message: impl Into<String>) -> Self {
        Self {
            request_id,
            state,
            message: message.into(),
        }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_CHOOSER_STATE_MSG", in: src, size: 5);
        Ok(Self {
            request_id: src.read_u32(),
            state: NowBrowserChooserState(src.read_u8()),
            message: read_str(src)?,
        })
    }
}

impl Body for NowBrowserChooserStateMsg {
    const NAME: &'static str = "NOW_BROWSER_CHOOSER_STATE_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::PROMPT;
    const KIND: u8 = NowBrowserPromptMsgKind::CHOOSER_STATE;

    fn body_size(&self) -> usize {
        5usize.saturating_add(str_size(&self.message))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: 5);
        dst.write_u32(self.request_id);
        dst.write_u8(self.state.0);
        write_str(dst, &self.message)
    }
}

impl_encode_via_body!(NowBrowserChooserStateMsg);

/// Client action on an open chooser prompt.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserChooserAction(pub u8);

impl NowBrowserChooserAction {
    pub const RESCAN: Self = Self(0);
    pub const HIGHLIGHT: Self = Self(1);
}

/// Asks the server to rescan or highlight an item in an open chooser prompt.
///
/// NOW-BROWSER: NOW_BROWSER_CHOOSER_ACTION_MSG
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserChooserActionMsg {
    pub request_id: u32,
    pub action: NowBrowserChooserAction,
    pub item_id: u32,
}

impl NowBrowserChooserActionMsg {
    const SIZE: usize = 9;

    pub fn new(request_id: u32, action: NowBrowserChooserAction, item_id: u32) -> Self {
        Self {
            request_id,
            action,
            item_id,
        }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_CHOOSER_ACTION_MSG", in: src, size: Self::SIZE);
        Ok(Self {
            request_id: src.read_u32(),
            action: NowBrowserChooserAction(src.read_u8()),
            item_id: src.read_u32(),
        })
    }
}

impl Body for NowBrowserChooserActionMsg {
    const NAME: &'static str = "NOW_BROWSER_CHOOSER_ACTION_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::PROMPT;
    const KIND: u8 = NowBrowserPromptMsgKind::CHOOSER_ACTION;

    fn body_size(&self) -> usize {
        Self::SIZE
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::SIZE);
        dst.write_u32(self.request_id);
        dst.write_u8(self.action.0);
        dst.write_u32(self.item_id);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserChooserActionMsg);
