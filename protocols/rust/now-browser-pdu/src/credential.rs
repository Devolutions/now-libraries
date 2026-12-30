//! Credential class messages: client-side autofill, credential save, and TLS client certificate signing.

use alloc::string::String;
use alloc::vec::Vec;
use core::fmt;

use bitflags::bitflags;
use ironrdp_core::{
    ensure_size, Decode as _, DecodeResult, Encode as _, EncodeResult, IntoOwned as _, ReadCursor, WriteCursor,
};
use now_proto_pdu::{NowMessageClass, NowStatus, NowStatusError};

use crate::wire::{
    count_size, impl_encode_via_body, payload_size, read_count, read_payload, read_record, read_str, record_size,
    str_size, write_count, write_payload_len, write_record, write_str, Body,
};
use crate::{NowBrowserContext, NowBrowserDecision, NowBrowserMessageClass, NowBrowserOrigin};

bitflags! {
    /// Credential class capabilities.
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
    pub struct NowBrowserCredCaps: u32 {
        const PASSWORDS = 0x0000_0001;
        const ADDRESSES = 0x0000_0002;
        const PAYMENT = 0x0000_0004;
        const OTP = 0x0000_0008;
        const SAVE = 0x0000_0010;
        const CLIENT_CERT = 0x0000_0020;
    }
}

bitflags! {
    /// Flags of [`NowBrowserCredFormMsg`].
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default)]
    pub struct NowBrowserCredFormFlags: u16 {
        const EMBEDDED = 0x0001;
        const NOT_SECURE = 0x0002;
    }
}

/// Kind of fillable form reported in [`NowBrowserCredFormMsg`].
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserCredFormKind(pub u8);

impl NowBrowserCredFormKind {
    pub const SIGN_IN: Self = Self(0x01);
    pub const SIGN_UP: Self = Self(0x02);
    pub const PASSWORD_CHANGE: Self = Self(0x03);
    pub const OTP: Self = Self(0x04);
    pub const ADDRESS: Self = Self(0x05);
    pub const PAYMENT_CARD: Self = Self(0x06);
}

/// Semantic type of a field in [`NowBrowserCredFormMsg`].
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserCredFieldType(pub u16);

impl NowBrowserCredFieldType {
    pub const USERNAME: Self = Self(0x0001);
    pub const EMAIL: Self = Self(0x0002);
    pub const CURRENT_PASSWORD: Self = Self(0x0003);
    pub const NEW_PASSWORD: Self = Self(0x0004);
    pub const OTP: Self = Self(0x0005);
    pub const FULL_NAME: Self = Self(0x0010);
    pub const GIVEN_NAME: Self = Self(0x0011);
    pub const FAMILY_NAME: Self = Self(0x0012);
    pub const ORGANIZATION: Self = Self(0x0013);
    pub const STREET_ADDRESS: Self = Self(0x0014);
    pub const CITY: Self = Self(0x0015);
    pub const REGION: Self = Self(0x0016);
    pub const POSTAL_CODE: Self = Self(0x0017);
    pub const COUNTRY: Self = Self(0x0018);
    pub const TELEPHONE: Self = Self(0x0019);
    pub const CARD_HOLDER: Self = Self(0x0020);
    pub const CARD_NUMBER: Self = Self(0x0021);
    pub const CARD_EXPIRY_MONTH: Self = Self(0x0022);
    pub const CARD_EXPIRY_YEAR: Self = Self(0x0023);
    pub const CARD_SECURITY_CODE: Self = Self(0x0024);
    pub const UNKNOWN: Self = Self(0xFFFF);
}

/// One fillable field in [`NowBrowserCredFormMsg`].
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserCredField {
    pub field_id: u32,
    pub field_type: NowBrowserCredFieldType,
    pub label: String,
}

impl NowBrowserCredField {
    const FIXED_PART_SIZE: usize = 6;

    pub fn new(field_id: u32, field_type: NowBrowserCredFieldType, label: impl Into<String>) -> Self {
        Self {
            field_id,
            field_type,
            label: label.into(),
        }
    }

    fn size(&self) -> usize {
        Self::FIXED_PART_SIZE.saturating_add(str_size(&self.label))
    }

    fn encode(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: "credential field", in: dst, size: Self::FIXED_PART_SIZE);
        dst.write_u32(self.field_id);
        dst.write_u16(self.field_type.0);
        write_str(dst, &self.label)
    }

    fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "credential field", in: src, size: Self::FIXED_PART_SIZE);
        Ok(Self {
            field_id: src.read_u32(),
            field_type: NowBrowserCredFieldType(src.read_u16()),
            label: read_str(src)?,
        })
    }
}

/// Reports a fillable form when one of its fields receives focus.
///
/// NOW-BROWSER: NOW_BROWSER_CRED_FORM_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserCredFormMsg {
    pub flags: NowBrowserCredFormFlags,
    pub form_id: u32,
    pub context: NowBrowserContext,
    pub form_kind: NowBrowserCredFormKind,
    pub focused_field_id: u32,
    pub origin: NowBrowserOrigin,
    pub embedder_origin: NowBrowserOrigin,
    pub fields: Vec<NowBrowserCredField>,
}

impl NowBrowserCredFormMsg {
    const FIXED_PART_SIZE: usize = 4 + NowBrowserContext::SIZE + 1 + 4;

    pub fn new(
        form_id: u32,
        context: NowBrowserContext,
        form_kind: NowBrowserCredFormKind,
        focused_field_id: u32,
        origin: NowBrowserOrigin,
        fields: Vec<NowBrowserCredField>,
    ) -> Self {
        Self {
            flags: NowBrowserCredFormFlags::empty(),
            form_id,
            context,
            form_kind,
            focused_field_id,
            origin,
            embedder_origin: NowBrowserOrigin::default(),
            fields,
        }
    }

    pub(crate) fn decode_body(flags: u16, src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_CRED_FORM_MSG", in: src, size: Self::FIXED_PART_SIZE);
        let form_id = src.read_u32();
        let context = NowBrowserContext::decode(src)?;
        let form_kind = NowBrowserCredFormKind(src.read_u8());
        let focused_field_id = src.read_u32();
        let origin = NowBrowserOrigin::decode(src)?;
        let embedder_origin = NowBrowserOrigin::decode(src)?;
        let count = read_count(src)?;
        let mut fields = Vec::new();
        for _ in 0..count {
            fields.push(read_record(src, NowBrowserCredField::decode)?);
        }
        Ok(Self {
            flags: NowBrowserCredFormFlags::from_bits_retain(flags),
            form_id,
            context,
            form_kind,
            focused_field_id,
            origin,
            embedder_origin,
            fields,
        })
    }
}

impl Body for NowBrowserCredFormMsg {
    const NAME: &'static str = "NOW_BROWSER_CRED_FORM_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::CRED;
    const KIND: u8 = NowBrowserCredMsgKind::FORM;

    fn flags(&self) -> u16 {
        self.flags.bits()
    }

    fn body_size(&self) -> usize {
        Self::FIXED_PART_SIZE
            .saturating_add(self.origin.size())
            .saturating_add(self.embedder_origin.size())
            .saturating_add(count_size(self.fields.len()))
            .saturating_add(
                self.fields
                    .iter()
                    .fold(0usize, |acc, f| acc.saturating_add(record_size(f.size()))),
            )
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::FIXED_PART_SIZE);
        dst.write_u32(self.form_id);
        self.context.encode(dst)?;
        dst.write_u8(self.form_kind.0);
        dst.write_u32(self.focused_field_id);
        self.origin.encode(dst)?;
        self.embedder_origin.encode(dst)?;
        write_count(dst, self.fields.len())?;
        for field in &self.fields {
            write_record(dst, field.size(), |dst| field.encode(dst))?;
        }
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserCredFormMsg);

/// One autofill suggestion offered by the client (labels only, no secrets).
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserCredSuggestion {
    pub credential_id: String,
    pub label: String,
    pub sublabel: String,
    pub icon: u32,
}

impl NowBrowserCredSuggestion {
    pub fn new(credential_id: impl Into<String>, label: impl Into<String>, sublabel: impl Into<String>) -> Self {
        Self {
            credential_id: credential_id.into(),
            label: label.into(),
            sublabel: sublabel.into(),
            icon: 0,
        }
    }

    fn size(&self) -> usize {
        str_size(&self.credential_id)
            .saturating_add(str_size(&self.label))
            .saturating_add(str_size(&self.sublabel))
            .saturating_add(4)
    }

    fn encode(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        write_str(dst, &self.credential_id)?;
        write_str(dst, &self.label)?;
        write_str(dst, &self.sublabel)?;
        ensure_size!(ctx: "credential suggestion", in: dst, size: 4);
        dst.write_u32(self.icon);
        Ok(())
    }

    fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        let credential_id = read_str(src)?;
        let label = read_str(src)?;
        let sublabel = read_str(src)?;
        ensure_size!(ctx: "credential suggestion", in: src, size: 4);
        let icon = src.read_u32();
        Ok(Self {
            credential_id,
            label,
            sublabel,
            icon,
        })
    }
}

/// Lists the client's autofill suggestions for a reported form.
///
/// NOW-BROWSER: NOW_BROWSER_CRED_SUGGESTIONS_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserCredSuggestionsMsg {
    pub form_id: u32,
    pub context: NowBrowserContext,
    pub suggestions: Vec<NowBrowserCredSuggestion>,
}

impl NowBrowserCredSuggestionsMsg {
    const FIXED_PART_SIZE: usize = 4 + NowBrowserContext::SIZE;

    pub fn new(form_id: u32, context: NowBrowserContext, suggestions: Vec<NowBrowserCredSuggestion>) -> Self {
        Self {
            form_id,
            context,
            suggestions,
        }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_CRED_SUGGESTIONS_MSG", in: src, size: Self::FIXED_PART_SIZE);
        let form_id = src.read_u32();
        let context = NowBrowserContext::decode(src)?;
        let count = read_count(src)?;
        let mut suggestions = Vec::new();
        for _ in 0..count {
            suggestions.push(read_record(src, NowBrowserCredSuggestion::decode)?);
        }
        Ok(Self {
            form_id,
            context,
            suggestions,
        })
    }
}

impl Body for NowBrowserCredSuggestionsMsg {
    const NAME: &'static str = "NOW_BROWSER_CRED_SUGGESTIONS_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::CRED;
    const KIND: u8 = NowBrowserCredMsgKind::SUGGESTIONS;

    fn body_size(&self) -> usize {
        Self::FIXED_PART_SIZE
            .saturating_add(count_size(self.suggestions.len()))
            .saturating_add(
                self.suggestions
                    .iter()
                    .fold(0usize, |acc, s| acc.saturating_add(record_size(s.size()))),
            )
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::FIXED_PART_SIZE);
        dst.write_u32(self.form_id);
        self.context.encode(dst)?;
        write_count(dst, self.suggestions.len())?;
        for suggestion in &self.suggestions {
            write_record(dst, suggestion.size(), |dst| suggestion.encode(dst))?;
        }
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserCredSuggestionsMsg);

/// Asks the client for the field values of the suggestion the user selected.
///
/// NOW-BROWSER: NOW_BROWSER_CRED_FILL_REQ_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserCredFillReqMsg {
    pub request_id: u32,
    pub form_id: u32,
    pub context: NowBrowserContext,
    pub credential_id: String,
    pub field_ids: Vec<u32>,
}

impl NowBrowserCredFillReqMsg {
    const FIXED_PART_SIZE: usize = 8 + NowBrowserContext::SIZE;

    pub fn new(
        request_id: u32,
        form_id: u32,
        context: NowBrowserContext,
        credential_id: impl Into<String>,
        field_ids: Vec<u32>,
    ) -> Self {
        Self {
            request_id,
            form_id,
            context,
            credential_id: credential_id.into(),
            field_ids,
        }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_CRED_FILL_REQ_MSG", in: src, size: Self::FIXED_PART_SIZE);
        let request_id = src.read_u32();
        let form_id = src.read_u32();
        let context = NowBrowserContext::decode(src)?;
        let credential_id = read_str(src)?;
        let count = read_count(src)?;
        ensure_size!(
            ctx: "NOW_BROWSER_CRED_FILL_REQ_MSG",
            in: src,
            size: count.saturating_mul(4)
        );
        let mut field_ids = Vec::with_capacity(count);
        for _ in 0..count {
            field_ids.push(src.read_u32());
        }
        Ok(Self {
            request_id,
            form_id,
            context,
            credential_id,
            field_ids,
        })
    }
}

impl Body for NowBrowserCredFillReqMsg {
    const NAME: &'static str = "NOW_BROWSER_CRED_FILL_REQ_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::CRED;
    const KIND: u8 = NowBrowserCredMsgKind::FILL_REQ;

    fn body_size(&self) -> usize {
        Self::FIXED_PART_SIZE
            .saturating_add(str_size(&self.credential_id))
            .saturating_add(count_size(self.field_ids.len()))
            .saturating_add(self.field_ids.len().saturating_mul(4))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::FIXED_PART_SIZE);
        dst.write_u32(self.request_id);
        dst.write_u32(self.form_id);
        self.context.encode(dst)?;
        write_str(dst, &self.credential_id)?;
        write_count(dst, self.field_ids.len())?;
        ensure_size!(ctx: Self::NAME, in: dst, size: self.field_ids.len().saturating_mul(4));
        for &field_id in &self.field_ids {
            dst.write_u32(field_id);
        }
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserCredFillReqMsg);

/// One sensitive field value returned by [`NowBrowserCredFillRspMsg`].
#[derive(Clone, PartialEq, Eq)]
pub struct NowBrowserCredFieldValue {
    pub field_id: u32,
    pub value: String,
}

impl fmt::Debug for NowBrowserCredFieldValue {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        f.debug_struct("NowBrowserCredFieldValue")
            .field("field_id", &self.field_id)
            .field("value", &"<redacted>")
            .finish()
    }
}

impl NowBrowserCredFieldValue {
    pub fn new(field_id: u32, value: impl Into<String>) -> Self {
        Self {
            field_id,
            value: value.into(),
        }
    }

    fn size(&self) -> usize {
        4usize.saturating_add(str_size(&self.value))
    }

    fn encode(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: "credential field value", in: dst, size: 4);
        dst.write_u32(self.field_id);
        write_str(dst, &self.value)
    }

    fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "credential field value", in: src, size: 4);
        Ok(Self {
            field_id: src.read_u32(),
            value: read_str(src)?,
        })
    }
}

/// Returns sensitive field values to fill a form.
///
/// NOW-BROWSER: NOW_BROWSER_CRED_FILL_RSP_MSG
#[derive(Clone, PartialEq, Eq)]
pub struct NowBrowserCredFillRspMsg {
    request_id: u32,
    status: NowStatus<'static>,
    values: Vec<NowBrowserCredFieldValue>,
}

impl fmt::Debug for NowBrowserCredFillRspMsg {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        f.debug_struct("NowBrowserCredFillRspMsg")
            .field("request_id", &self.request_id)
            .field("status", &self.status)
            .field("value_count", &self.values.len())
            .finish()
    }
}

impl NowBrowserCredFillRspMsg {
    pub fn new(request_id: u32, values: Vec<NowBrowserCredFieldValue>) -> Self {
        Self {
            request_id,
            status: NowStatus::new_success(),
            values,
        }
    }

    pub fn from_error(request_id: u32, error: impl Into<NowStatusError>) -> Self {
        Self {
            request_id,
            status: NowStatus::new_error(error),
            values: Vec::new(),
        }
    }

    pub fn request_id(&self) -> u32 {
        self.request_id
    }

    pub fn to_result(&self) -> Result<(), NowStatusError> {
        self.status.to_result()
    }

    pub fn values(&self) -> &[NowBrowserCredFieldValue] {
        &self.values
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_CRED_FILL_RSP_MSG", in: src, size: 4);
        let request_id = src.read_u32();
        let status = NowStatus::decode(src)?.into_owned();
        let count = read_count(src)?;
        let mut values = Vec::new();
        for _ in 0..count {
            values.push(read_record(src, NowBrowserCredFieldValue::decode)?);
        }
        Ok(Self {
            request_id,
            status,
            values,
        })
    }
}

impl Body for NowBrowserCredFillRspMsg {
    const NAME: &'static str = "NOW_BROWSER_CRED_FILL_RSP_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::CRED;
    const KIND: u8 = NowBrowserCredMsgKind::FILL_RSP;

    fn body_size(&self) -> usize {
        4usize
            .saturating_add(self.status.size())
            .saturating_add(count_size(self.values.len()))
            .saturating_add(
                self.values
                    .iter()
                    .fold(0usize, |acc, v| acc.saturating_add(record_size(v.size()))),
            )
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: 4);
        dst.write_u32(self.request_id);
        self.status.encode(dst)?;
        write_count(dst, self.values.len())?;
        for value in &self.values {
            write_record(dst, value.size(), |dst| value.encode(dst))?;
        }
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserCredFillRspMsg);

/// Offers to save or update submitted credentials on the client.
///
/// NOW-BROWSER: NOW_BROWSER_CRED_SAVE_REQ_MSG
#[derive(Clone, PartialEq, Eq)]
pub struct NowBrowserCredSaveReqMsg {
    pub update: bool,
    pub request_id: u32,
    pub context: NowBrowserContext,
    pub origin: NowBrowserOrigin,
    pub username: String,
    pub password: String,
    pub previous_username: String,
}

impl fmt::Debug for NowBrowserCredSaveReqMsg {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        f.debug_struct("NowBrowserCredSaveReqMsg")
            .field("update", &self.update)
            .field("request_id", &self.request_id)
            .field("context", &self.context)
            .field("origin", &self.origin)
            .field("username", &self.username)
            .field("password", &"<redacted>")
            .field("previous_username", &self.previous_username)
            .finish()
    }
}

impl NowBrowserCredSaveReqMsg {
    const UPDATE: u16 = 0x0001;
    const FIXED_PART_SIZE: usize = 4 + NowBrowserContext::SIZE;

    pub fn new(
        request_id: u32,
        context: NowBrowserContext,
        origin: NowBrowserOrigin,
        username: impl Into<String>,
        password: impl Into<String>,
    ) -> Self {
        Self {
            update: false,
            request_id,
            context,
            origin,
            username: username.into(),
            password: password.into(),
            previous_username: String::new(),
        }
    }

    pub(crate) fn decode_body(flags: u16, src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_CRED_SAVE_REQ_MSG", in: src, size: Self::FIXED_PART_SIZE);
        Ok(Self {
            update: flags & Self::UPDATE != 0,
            request_id: src.read_u32(),
            context: NowBrowserContext::decode(src)?,
            origin: NowBrowserOrigin::decode(src)?,
            username: read_str(src)?,
            password: read_str(src)?,
            previous_username: read_str(src)?,
        })
    }
}

impl Body for NowBrowserCredSaveReqMsg {
    const NAME: &'static str = "NOW_BROWSER_CRED_SAVE_REQ_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::CRED;
    const KIND: u8 = NowBrowserCredMsgKind::SAVE_REQ;

    fn flags(&self) -> u16 {
        if self.update {
            Self::UPDATE
        } else {
            0
        }
    }

    fn body_size(&self) -> usize {
        Self::FIXED_PART_SIZE
            .saturating_add(self.origin.size())
            .saturating_add(str_size(&self.username))
            .saturating_add(str_size(&self.password))
            .saturating_add(str_size(&self.previous_username))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::FIXED_PART_SIZE);
        dst.write_u32(self.request_id);
        self.context.encode(dst)?;
        self.origin.encode(dst)?;
        write_str(dst, &self.username)?;
        write_str(dst, &self.password)?;
        write_str(dst, &self.previous_username)
    }
}

impl_encode_via_body!(NowBrowserCredSaveReqMsg);

/// Answer to [`NowBrowserCredSaveReqMsg`].
///
/// NOW-BROWSER: NOW_BROWSER_CRED_SAVE_RSP_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserCredSaveRspMsg {
    never: bool,
    request_id: u32,
    status: NowStatus<'static>,
    decision: NowBrowserDecision,
}

impl NowBrowserCredSaveRspMsg {
    const NEVER: u16 = 0x0001;

    pub fn new(request_id: u32, decision: NowBrowserDecision, never: bool) -> Self {
        Self {
            never,
            request_id,
            status: NowStatus::new_success(),
            decision,
        }
    }

    pub fn from_error(request_id: u32, error: impl Into<NowStatusError>) -> Self {
        Self {
            never: false,
            request_id,
            status: NowStatus::new_error(error),
            decision: NowBrowserDecision::Dismiss,
        }
    }

    pub fn never(&self) -> bool {
        self.never
    }

    pub fn request_id(&self) -> u32 {
        self.request_id
    }

    pub fn to_result(&self) -> Result<(), NowStatusError> {
        self.status.to_result()
    }

    pub fn decision(&self) -> NowBrowserDecision {
        self.decision
    }

    pub(crate) fn decode_body(flags: u16, src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_CRED_SAVE_RSP_MSG", in: src, size: 4);
        let request_id = src.read_u32();
        let status = NowStatus::decode(src)?.into_owned();
        let decision = NowBrowserDecision::decode(src)?;
        Ok(Self {
            never: flags & Self::NEVER != 0,
            request_id,
            status,
            decision,
        })
    }
}

impl Body for NowBrowserCredSaveRspMsg {
    const NAME: &'static str = "NOW_BROWSER_CRED_SAVE_RSP_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::CRED;
    const KIND: u8 = NowBrowserCredMsgKind::SAVE_RSP;

    fn flags(&self) -> u16 {
        if self.never {
            Self::NEVER
        } else {
            0
        }
    }

    fn body_size(&self) -> usize {
        4usize.saturating_add(self.status.size()).saturating_add(1)
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: 4);
        dst.write_u32(self.request_id);
        self.status.encode(dst)?;
        ensure_size!(ctx: Self::NAME, in: dst, size: 1);
        dst.write_u8(self.decision.to_u8());
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserCredSaveRspMsg);

/// Asks the client to select a TLS client certificate.
///
/// NOW-BROWSER: NOW_BROWSER_CERT_SELECT_REQ_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserCertSelectReqMsg {
    pub proxy: bool,
    pub request_id: u32,
    pub context: NowBrowserContext,
    pub page_origin: NowBrowserOrigin,
    pub host_port: String,
    /// DER-encoded distinguished names of acceptable issuers.
    pub authorities: Vec<Vec<u8>>,
    /// Acceptable TLS SignatureScheme values.
    pub algorithms: Vec<u16>,
}

impl NowBrowserCertSelectReqMsg {
    const PROXY: u16 = 0x0001;
    const FIXED_PART_SIZE: usize = 4 + NowBrowserContext::SIZE;

    pub fn new(
        request_id: u32,
        context: NowBrowserContext,
        page_origin: NowBrowserOrigin,
        host_port: impl Into<String>,
        authorities: Vec<Vec<u8>>,
        algorithms: Vec<u16>,
    ) -> Self {
        Self {
            proxy: false,
            request_id,
            context,
            page_origin,
            host_port: host_port.into(),
            authorities,
            algorithms,
        }
    }

    pub(crate) fn decode_body(flags: u16, src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_CERT_SELECT_REQ_MSG", in: src, size: Self::FIXED_PART_SIZE);
        let request_id = src.read_u32();
        let context = NowBrowserContext::decode(src)?;
        let page_origin = NowBrowserOrigin::decode(src)?;
        let host_port = read_str(src)?;
        let auth_count = read_count(src)?;
        let mut authorities = Vec::new();
        for _ in 0..auth_count {
            authorities.push(read_payload(src)?.to_vec());
        }
        let alg_count = read_count(src)?;
        ensure_size!(
            ctx: "NOW_BROWSER_CERT_SELECT_REQ_MSG",
            in: src,
            size: alg_count.saturating_mul(2)
        );
        let mut algorithms = Vec::with_capacity(alg_count);
        for _ in 0..alg_count {
            algorithms.push(src.read_u16());
        }
        Ok(Self {
            proxy: flags & Self::PROXY != 0,
            request_id,
            context,
            page_origin,
            host_port,
            authorities,
            algorithms,
        })
    }
}

impl Body for NowBrowserCertSelectReqMsg {
    const NAME: &'static str = "NOW_BROWSER_CERT_SELECT_REQ_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::CRED;
    const KIND: u8 = NowBrowserCredMsgKind::CERT_SELECT_REQ;

    fn flags(&self) -> u16 {
        if self.proxy {
            Self::PROXY
        } else {
            0
        }
    }

    fn body_size(&self) -> usize {
        Self::FIXED_PART_SIZE
            .saturating_add(self.page_origin.size())
            .saturating_add(str_size(&self.host_port))
            .saturating_add(count_size(self.authorities.len()))
            .saturating_add(
                self.authorities
                    .iter()
                    .fold(0usize, |acc, a| acc.saturating_add(payload_size(a.len()))),
            )
            .saturating_add(count_size(self.algorithms.len()))
            .saturating_add(self.algorithms.len().saturating_mul(2))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::FIXED_PART_SIZE);
        dst.write_u32(self.request_id);
        self.context.encode(dst)?;
        self.page_origin.encode(dst)?;
        write_str(dst, &self.host_port)?;
        write_count(dst, self.authorities.len())?;
        for authority in &self.authorities {
            write_payload_len(dst, authority.len())?;
            ensure_size!(ctx: Self::NAME, in: dst, size: authority.len());
            dst.write_slice(authority);
        }
        write_count(dst, self.algorithms.len())?;
        ensure_size!(ctx: Self::NAME, in: dst, size: self.algorithms.len().saturating_mul(2));
        for &algorithm in &self.algorithms {
            dst.write_u16(algorithm);
        }
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserCertSelectReqMsg);

/// Answer to [`NowBrowserCertSelectReqMsg`].
///
/// NOW-BROWSER: NOW_BROWSER_CERT_SELECT_RSP_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserCertSelectRspMsg {
    request_id: u32,
    status: NowStatus<'static>,
    decision: NowBrowserDecision,
    key_id: u32,
    chain: Vec<Vec<u8>>,
    algorithms: Vec<u16>,
}

impl NowBrowserCertSelectRspMsg {
    pub fn new(
        request_id: u32,
        decision: NowBrowserDecision,
        key_id: u32,
        chain: Vec<Vec<u8>>,
        algorithms: Vec<u16>,
    ) -> Self {
        Self {
            request_id,
            status: NowStatus::new_success(),
            decision,
            key_id,
            chain,
            algorithms,
        }
    }

    pub fn from_error(request_id: u32, error: impl Into<NowStatusError>) -> Self {
        Self {
            request_id,
            status: NowStatus::new_error(error),
            decision: NowBrowserDecision::Dismiss,
            key_id: 0,
            chain: Vec::new(),
            algorithms: Vec::new(),
        }
    }

    pub fn request_id(&self) -> u32 {
        self.request_id
    }

    pub fn to_result(&self) -> Result<(), NowStatusError> {
        self.status.to_result()
    }

    pub fn decision(&self) -> NowBrowserDecision {
        self.decision
    }

    pub fn key_id(&self) -> u32 {
        self.key_id
    }

    pub fn chain(&self) -> &[Vec<u8>] {
        &self.chain
    }

    pub fn algorithms(&self) -> &[u16] {
        &self.algorithms
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_CERT_SELECT_RSP_MSG", in: src, size: 4);
        let request_id = src.read_u32();
        let status = NowStatus::decode(src)?.into_owned();
        let decision = NowBrowserDecision::decode(src)?;
        ensure_size!(ctx: "NOW_BROWSER_CERT_SELECT_RSP_MSG", in: src, size: 4);
        let key_id = src.read_u32();
        let chain_count = read_count(src)?;
        let mut chain = Vec::new();
        for _ in 0..chain_count {
            chain.push(read_payload(src)?.to_vec());
        }
        let alg_count = read_count(src)?;
        ensure_size!(
            ctx: "NOW_BROWSER_CERT_SELECT_RSP_MSG",
            in: src,
            size: alg_count.saturating_mul(2)
        );
        let mut algorithms = Vec::with_capacity(alg_count);
        for _ in 0..alg_count {
            algorithms.push(src.read_u16());
        }
        Ok(Self {
            request_id,
            status,
            decision,
            key_id,
            chain,
            algorithms,
        })
    }
}

impl Body for NowBrowserCertSelectRspMsg {
    const NAME: &'static str = "NOW_BROWSER_CERT_SELECT_RSP_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::CRED;
    const KIND: u8 = NowBrowserCredMsgKind::CERT_SELECT_RSP;

    fn body_size(&self) -> usize {
        4usize
            .saturating_add(self.status.size())
            .saturating_add(5)
            .saturating_add(count_size(self.chain.len()))
            .saturating_add(
                self.chain
                    .iter()
                    .fold(0usize, |acc, c| acc.saturating_add(payload_size(c.len()))),
            )
            .saturating_add(count_size(self.algorithms.len()))
            .saturating_add(self.algorithms.len().saturating_mul(2))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: 4);
        dst.write_u32(self.request_id);
        self.status.encode(dst)?;
        ensure_size!(ctx: Self::NAME, in: dst, size: 5);
        dst.write_u8(self.decision.to_u8());
        dst.write_u32(self.key_id);
        write_count(dst, self.chain.len())?;
        for cert in &self.chain {
            write_payload_len(dst, cert.len())?;
            ensure_size!(ctx: Self::NAME, in: dst, size: cert.len());
            dst.write_slice(cert);
        }
        write_count(dst, self.algorithms.len())?;
        ensure_size!(ctx: Self::NAME, in: dst, size: self.algorithms.len().saturating_mul(2));
        for &algorithm in &self.algorithms {
            dst.write_u16(algorithm);
        }
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserCertSelectRspMsg);

/// Asks the client to sign TLS handshake data with a previously selected private key.
///
/// NOW-BROWSER: NOW_BROWSER_CERT_SIGN_REQ_MSG
#[derive(Clone, PartialEq, Eq)]
pub struct NowBrowserCertSignReqMsg {
    pub request_id: u32,
    pub key_id: u32,
    pub algorithm: u16,
    pub input: Vec<u8>,
}

impl fmt::Debug for NowBrowserCertSignReqMsg {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        f.debug_struct("NowBrowserCertSignReqMsg")
            .field("request_id", &self.request_id)
            .field("key_id", &self.key_id)
            .field("algorithm", &self.algorithm)
            .field("input_len", &self.input.len())
            .finish()
    }
}

impl NowBrowserCertSignReqMsg {
    const FIXED_PART_SIZE: usize = 10;

    pub fn new(request_id: u32, key_id: u32, algorithm: u16, input: Vec<u8>) -> Self {
        Self {
            request_id,
            key_id,
            algorithm,
            input,
        }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_CERT_SIGN_REQ_MSG", in: src, size: Self::FIXED_PART_SIZE);
        let request_id = src.read_u32();
        let key_id = src.read_u32();
        let algorithm = src.read_u16();
        let input = read_payload(src)?.to_vec();
        Ok(Self {
            request_id,
            key_id,
            algorithm,
            input,
        })
    }
}

impl Body for NowBrowserCertSignReqMsg {
    const NAME: &'static str = "NOW_BROWSER_CERT_SIGN_REQ_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::CRED;
    const KIND: u8 = NowBrowserCredMsgKind::CERT_SIGN_REQ;

    fn body_size(&self) -> usize {
        Self::FIXED_PART_SIZE.saturating_add(payload_size(self.input.len()))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::FIXED_PART_SIZE);
        dst.write_u32(self.request_id);
        dst.write_u32(self.key_id);
        dst.write_u16(self.algorithm);
        write_payload_len(dst, self.input.len())?;
        ensure_size!(ctx: Self::NAME, in: dst, size: self.input.len());
        dst.write_slice(&self.input);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserCertSignReqMsg);

/// Answer to [`NowBrowserCertSignReqMsg`].
///
/// NOW-BROWSER: NOW_BROWSER_CERT_SIGN_RSP_MSG
#[derive(Clone, PartialEq, Eq)]
pub struct NowBrowserCertSignRspMsg {
    request_id: u32,
    status: NowStatus<'static>,
    signature: Vec<u8>,
}

impl fmt::Debug for NowBrowserCertSignRspMsg {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        f.debug_struct("NowBrowserCertSignRspMsg")
            .field("request_id", &self.request_id)
            .field("status", &self.status)
            .field("signature_len", &self.signature.len())
            .finish()
    }
}

impl NowBrowserCertSignRspMsg {
    pub fn new(request_id: u32, signature: Vec<u8>) -> Self {
        Self {
            request_id,
            status: NowStatus::new_success(),
            signature,
        }
    }

    pub fn from_error(request_id: u32, error: impl Into<NowStatusError>) -> Self {
        Self {
            request_id,
            status: NowStatus::new_error(error),
            signature: Vec::new(),
        }
    }

    pub fn request_id(&self) -> u32 {
        self.request_id
    }

    pub fn to_result(&self) -> Result<(), NowStatusError> {
        self.status.to_result()
    }

    pub fn signature(&self) -> &[u8] {
        &self.signature
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_CERT_SIGN_RSP_MSG", in: src, size: 4);
        let request_id = src.read_u32();
        let status = NowStatus::decode(src)?.into_owned();
        let signature = read_payload(src)?.to_vec();
        Ok(Self {
            request_id,
            status,
            signature,
        })
    }
}

impl Body for NowBrowserCertSignRspMsg {
    const NAME: &'static str = "NOW_BROWSER_CERT_SIGN_RSP_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::CRED;
    const KIND: u8 = NowBrowserCredMsgKind::CERT_SIGN_RSP;

    fn body_size(&self) -> usize {
        4usize
            .saturating_add(self.status.size())
            .saturating_add(payload_size(self.signature.len()))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: 4);
        dst.write_u32(self.request_id);
        self.status.encode(dst)?;
        write_payload_len(dst, self.signature.len())?;
        ensure_size!(ctx: Self::NAME, in: dst, size: self.signature.len());
        dst.write_slice(&self.signature);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserCertSignRspMsg);

/// Releases a previously selected client certificate key handle.
///
/// NOW-BROWSER: NOW_BROWSER_CERT_RELEASE_MSG
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserCertReleaseMsg {
    pub key_id: u32,
}

impl NowBrowserCertReleaseMsg {
    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_CERT_RELEASE_MSG", in: src, size: 4);
        Ok(Self { key_id: src.read_u32() })
    }
}

impl Body for NowBrowserCertReleaseMsg {
    const NAME: &'static str = "NOW_BROWSER_CERT_RELEASE_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::CRED;
    const KIND: u8 = NowBrowserCredMsgKind::CERT_RELEASE;

    fn body_size(&self) -> usize {
        4
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: 4);
        dst.write_u32(self.key_id);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserCertReleaseMsg);

/// Message types of the credential class.
pub struct NowBrowserCredMsgKind;

impl NowBrowserCredMsgKind {
    pub const FORM: u8 = 0x01;
    pub const SUGGESTIONS: u8 = 0x02;
    pub const FILL_REQ: u8 = 0x03;
    pub const FILL_RSP: u8 = 0x04;
    pub const SAVE_REQ: u8 = 0x05;
    pub const SAVE_RSP: u8 = 0x06;
    pub const CERT_SELECT_REQ: u8 = 0x07;
    pub const CERT_SELECT_RSP: u8 = 0x08;
    pub const CERT_SIGN_REQ: u8 = 0x09;
    pub const CERT_SIGN_RSP: u8 = 0x0A;
    pub const CERT_RELEASE: u8 = 0x0B;
}
