//! Text input class messages: IME state, composition, and text commit.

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

bitflags! {
    /// Text input class capabilities.
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
    pub struct NowBrowserTextCaps: u32 {
        const COMPOSITION = 0x0000_0001;
        const SURROUNDING = 0x0000_0002;
        const VIRTUAL_KEYBOARD = 0x0000_0004;
    }
}

bitflags! {
    /// Flags of [`NowBrowserTextStateMsg`].
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default)]
    pub struct NowBrowserTextFlags: u16 {
        const FOCUSED = 0x0001;
        const MULTILINE = 0x0002;
        const SECRET = 0x0004;
        const NO_SPELLCHECK = 0x0008;
        const NO_AUTOCORRECT = 0x0010;
        const SHOW_KEYBOARD = 0x0020;
        const HIDE_KEYBOARD = 0x0040;
    }
}

/// Focused editable field type.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct NowBrowserInputType(pub u8);

impl NowBrowserInputType {
    pub const TEXT: Self = Self(0);
    pub const PASSWORD: Self = Self(1);
    pub const EMAIL: Self = Self(2);
    pub const NUMBER: Self = Self(3);
    pub const TEL: Self = Self(4);
    pub const URL: Self = Self(5);
    pub const SEARCH: Self = Self(6);
    pub const TEXTAREA: Self = Self(7);
    pub const CONTENT_EDITABLE: Self = Self(8);
}

/// HTML `inputmode` attribute value.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct NowBrowserInputMode(pub u8);

impl NowBrowserInputMode {
    pub const DEFAULT: Self = Self(0);
    pub const NONE: Self = Self(1);
    pub const TEXT: Self = Self(2);
    pub const DECIMAL: Self = Self(3);
    pub const NUMERIC: Self = Self(4);
    pub const TEL: Self = Self(5);
    pub const SEARCH: Self = Self(6);
    pub const EMAIL: Self = Self(7);
    pub const URL: Self = Self(8);
}

/// HTML `enterkeyhint` attribute value.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct NowBrowserEnterKeyHint(pub u8);

impl NowBrowserEnterKeyHint {
    pub const DEFAULT: Self = Self(0);
    pub const ENTER: Self = Self(1);
    pub const DONE: Self = Self(2);
    pub const GO: Self = Self(3);
    pub const NEXT: Self = Self(4);
    pub const PREVIOUS: Self = Self(5);
    pub const SEARCH: Self = Self(6);
    pub const SEND: Self = Self(7);
}

/// HTML `autocapitalize` attribute value.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct NowBrowserAutocapitalize(pub u8);

impl NowBrowserAutocapitalize {
    pub const DEFAULT: Self = Self(0);
    pub const NONE: Self = Self(1);
    pub const SENTENCES: Self = Self(2);
    pub const WORDS: Self = Self(3);
    pub const CHARACTERS: Self = Self(4);
}

/// Reports the focused editable element, or that none has focus.
///
/// NOW-BROWSER: NOW_BROWSER_TEXT_STATE_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserTextStateMsg {
    pub flags: NowBrowserTextFlags,
    pub context: NowBrowserContext,
    pub focus_id: u32,
    pub input_type: NowBrowserInputType,
    pub input_mode: NowBrowserInputMode,
    pub enter_key_hint: NowBrowserEnterKeyHint,
    pub autocapitalize: NowBrowserAutocapitalize,
    pub caret_rect: NowBrowserRect,
    pub field_rect: NowBrowserRect,
    pub selection_start: u32,
    pub selection_end: u32,
    pub surrounding_text: String,
}

impl NowBrowserTextStateMsg {
    const FIXED_PART_SIZE: usize = NowBrowserContext::SIZE + 8 + NowBrowserRect::SIZE * 2 + 8;

    pub fn unfocused(context: NowBrowserContext) -> Self {
        Self {
            flags: NowBrowserTextFlags::empty(),
            context,
            focus_id: 0,
            input_type: NowBrowserInputType::TEXT,
            input_mode: NowBrowserInputMode::DEFAULT,
            enter_key_hint: NowBrowserEnterKeyHint::DEFAULT,
            autocapitalize: NowBrowserAutocapitalize::DEFAULT,
            caret_rect: NowBrowserRect::default(),
            field_rect: NowBrowserRect::default(),
            selection_start: 0,
            selection_end: 0,
            surrounding_text: String::new(),
        }
    }

    pub(crate) fn decode_body(flags: u16, src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_TEXT_STATE_MSG", in: src, size: Self::FIXED_PART_SIZE);
        Ok(Self {
            flags: NowBrowserTextFlags::from_bits_retain(flags),
            context: NowBrowserContext::decode(src)?,
            focus_id: src.read_u32(),
            input_type: NowBrowserInputType(src.read_u8()),
            input_mode: NowBrowserInputMode(src.read_u8()),
            enter_key_hint: NowBrowserEnterKeyHint(src.read_u8()),
            autocapitalize: NowBrowserAutocapitalize(src.read_u8()),
            caret_rect: NowBrowserRect::decode(src)?,
            field_rect: NowBrowserRect::decode(src)?,
            selection_start: src.read_u32(),
            selection_end: src.read_u32(),
            surrounding_text: read_str(src)?,
        })
    }
}

impl Body for NowBrowserTextStateMsg {
    const NAME: &'static str = "NOW_BROWSER_TEXT_STATE_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::TEXT;
    const KIND: u8 = NowBrowserTextMsgKind::STATE;

    fn flags(&self) -> u16 {
        self.flags.bits()
    }

    fn body_size(&self) -> usize {
        Self::FIXED_PART_SIZE.saturating_add(str_size(&self.surrounding_text))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::FIXED_PART_SIZE);
        self.context.encode(dst)?;
        dst.write_u32(self.focus_id);
        dst.write_u8(self.input_type.0);
        dst.write_u8(self.input_mode.0);
        dst.write_u8(self.enter_key_hint.0);
        dst.write_u8(self.autocapitalize.0);
        self.caret_rect.encode(dst)?;
        self.field_rect.encode(dst)?;
        dst.write_u32(self.selection_start);
        dst.write_u32(self.selection_end);
        write_str(dst, &self.surrounding_text)
    }
}

impl_encode_via_body!(NowBrowserTextStateMsg);

/// Underline style of an IME composition clause.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserUnderlineStyle(pub u8);

impl NowBrowserUnderlineStyle {
    pub const THIN: Self = Self(0);
    pub const THICK: Self = Self(1);
    pub const SELECTED: Self = Self(2);
}

/// One underline span in [`NowBrowserTextCompositionMsg`], in UTF-16 code units.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserCompositionSpan {
    pub start: u32,
    pub end: u32,
    pub style: NowBrowserUnderlineStyle,
}

impl NowBrowserCompositionSpan {
    const SIZE: usize = 9;

    pub fn new(start: u32, end: u32, style: NowBrowserUnderlineStyle) -> Self {
        Self { start, end, style }
    }

    fn encode(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: "composition span", in: dst, size: Self::SIZE);
        dst.write_u32(self.start);
        dst.write_u32(self.end);
        dst.write_u8(self.style.0);
        Ok(())
    }

    fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "composition span", in: src, size: Self::SIZE);
        Ok(Self {
            start: src.read_u32(),
            end: src.read_u32(),
            style: NowBrowserUnderlineStyle(src.read_u8()),
        })
    }
}

/// Updates or cancels an active IME composition on the server.
///
/// NOW-BROWSER: NOW_BROWSER_TEXT_COMPOSITION_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserTextCompositionMsg {
    pub cancel: bool,
    pub context: NowBrowserContext,
    pub focus_id: u32,
    pub cursor: u32,
    pub text: String,
    pub spans: Vec<NowBrowserCompositionSpan>,
}

impl NowBrowserTextCompositionMsg {
    const CANCEL: u16 = 0x0001;
    const FIXED_PART_SIZE: usize = NowBrowserContext::SIZE + 8;

    pub fn update(
        context: NowBrowserContext,
        focus_id: u32,
        cursor: u32,
        text: impl Into<String>,
        spans: Vec<NowBrowserCompositionSpan>,
    ) -> Self {
        Self {
            cancel: false,
            context,
            focus_id,
            cursor,
            text: text.into(),
            spans,
        }
    }

    pub fn cancel(context: NowBrowserContext, focus_id: u32) -> Self {
        Self {
            cancel: true,
            context,
            focus_id,
            cursor: 0,
            text: String::new(),
            spans: Vec::new(),
        }
    }

    pub(crate) fn decode_body(flags: u16, src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_TEXT_COMPOSITION_MSG", in: src, size: Self::FIXED_PART_SIZE);
        let context = NowBrowserContext::decode(src)?;
        let focus_id = src.read_u32();
        let cursor = src.read_u32();
        let text = read_str(src)?;
        let count = read_count(src)?;
        let mut spans = Vec::new();
        for _ in 0..count {
            spans.push(read_record(src, NowBrowserCompositionSpan::decode)?);
        }
        Ok(Self {
            cancel: flags & Self::CANCEL != 0,
            context,
            focus_id,
            cursor,
            text,
            spans,
        })
    }
}

impl Body for NowBrowserTextCompositionMsg {
    const NAME: &'static str = "NOW_BROWSER_TEXT_COMPOSITION_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::TEXT;
    const KIND: u8 = NowBrowserTextMsgKind::COMPOSITION;

    fn flags(&self) -> u16 {
        if self.cancel {
            Self::CANCEL
        } else {
            0
        }
    }

    fn body_size(&self) -> usize {
        Self::FIXED_PART_SIZE
            .saturating_add(str_size(&self.text))
            .saturating_add(count_size(self.spans.len()))
            .saturating_add(
                self.spans
                    .len()
                    .saturating_mul(record_size(NowBrowserCompositionSpan::SIZE)),
            )
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::FIXED_PART_SIZE);
        self.context.encode(dst)?;
        dst.write_u32(self.focus_id);
        dst.write_u32(self.cursor);
        write_str(dst, &self.text)?;
        write_count(dst, self.spans.len())?;
        for span in &self.spans {
            write_record(dst, NowBrowserCompositionSpan::SIZE, |dst| span.encode(dst))?;
        }
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserTextCompositionMsg);

/// Commits composed IME or virtual-keyboard text at the caret.
///
/// NOW-BROWSER: NOW_BROWSER_TEXT_COMMIT_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserTextCommitMsg {
    pub context: NowBrowserContext,
    pub focus_id: u32,
    pub text: String,
}

impl NowBrowserTextCommitMsg {
    const FIXED_PART_SIZE: usize = NowBrowserContext::SIZE + 4;

    pub fn new(context: NowBrowserContext, focus_id: u32, text: impl Into<String>) -> Self {
        Self {
            context,
            focus_id,
            text: text.into(),
        }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_TEXT_COMMIT_MSG", in: src, size: Self::FIXED_PART_SIZE);
        Ok(Self {
            context: NowBrowserContext::decode(src)?,
            focus_id: src.read_u32(),
            text: read_str(src)?,
        })
    }
}

impl Body for NowBrowserTextCommitMsg {
    const NAME: &'static str = "NOW_BROWSER_TEXT_COMMIT_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::TEXT;
    const KIND: u8 = NowBrowserTextMsgKind::COMMIT;

    fn body_size(&self) -> usize {
        Self::FIXED_PART_SIZE.saturating_add(str_size(&self.text))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::FIXED_PART_SIZE);
        self.context.encode(dst)?;
        dst.write_u32(self.focus_id);
        write_str(dst, &self.text)
    }
}

impl_encode_via_body!(NowBrowserTextCommitMsg);

/// Message types of the text input class.
pub struct NowBrowserTextMsgKind;

impl NowBrowserTextMsgKind {
    pub const STATE: u8 = 0x01;
    pub const COMPOSITION: u8 = 0x02;
    pub const COMMIT: u8 = 0x03;
}
