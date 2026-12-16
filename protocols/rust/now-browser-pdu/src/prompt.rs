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
    count_size, impl_encode_via_body, payload_size, read_count, read_payload, read_str, str_size, write_count,
    write_payload_len, write_str, Body,
};
use crate::{NowBrowserContext, NowBrowserDecision, NowBrowserMessageClass, NowBrowserOrigin};

/// Message types of the prompt class.
pub struct NowBrowserPromptMsgKind;

impl NowBrowserPromptMsgKind {
    pub const REQ: u8 = 0x01;
    pub const RSP: u8 = 0x02;
    pub const CANCEL: u8 = 0x03;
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
    }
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
            Self::Other { kind, .. } => *kind,
        }
    }

    fn size(&self) -> usize {
        match self {
            Self::Permission { permissions, .. } => permissions.iter().fold(
                4usize.saturating_add(count_size(permissions.len())),
                |size, permission| {
                    size.saturating_add(4)
                        .saturating_add(str_size(&permission.label))
                        .saturating_add(str_size(&permission.detail))
                },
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
                    ensure_size!(ctx: "NOW_BROWSER_PERMISSION_REQUEST", in: dst, size: 4);
                    dst.write_u16(permission.permission.0);
                    dst.write_u16(u16::from(permission.optional));
                    write_str(dst, &permission.label)?;
                    write_str(dst, &permission.detail)?;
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
                ensure_size!(ctx: "NOW_BROWSER_PERMISSION_REQUEST", in: src, size: 4);
                let permission = NowBrowserPermission(src.read_u16());
                let optional = src.read_u16() & 0x0001 != 0;
                permissions.push(NowBrowserPermissionRequest {
                    permission,
                    optional,
                    label: read_str(src)?,
                    detail: read_str(src)?,
                });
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
#[derive(Debug, Clone, PartialEq, Eq)]
pub enum NowBrowserPromptAnswer {
    None,
    /// A permission prompt's answer: the scope chosen and one decision per requested permission.
    Permission {
        scope: NowBrowserScope,
        answers: Vec<NowBrowserDecision>,
    },
    /// The text entered in a JavaScript prompt.
    Text(String),
    /// HTTP sign-in credentials. Sensitive.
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
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserPromptRspMsg {
    suppress: bool,
    request_id: u32,
    status: NowStatus<'static>,
    decision: NowBrowserDecision,
    payload: Vec<u8>,
}

impl NowBrowserPromptRspMsg {
    const SUPPRESS: u16 = 0x0001;

    /// A successful answer.
    pub fn new(request_id: u32, decision: NowBrowserDecision, answer: &NowBrowserPromptAnswer) -> EncodeResult<Self> {
        let mut payload = alloc::vec![0; answer.size()];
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
