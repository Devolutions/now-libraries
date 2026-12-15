//! Encoding helpers shared by the messages.

use alloc::string::String;

use ironrdp_core::{
    ensure_size, invalid_field_err, Decode as _, DecodeResult, Encode as _, EncodeResult, ReadCursor, WriteCursor,
};
use now_proto_pdu::{NowHeader, NowMessageClass, NowVarStr, VarU32};

/// The encoded size of `value` as a NOW_VARSTR. A string too long for the encoding reports a size
/// that fails the encode instead.
pub(crate) fn str_size(value: &str) -> usize {
    match u32::try_from(value.len()).ok().and_then(|len| VarU32::new(len).ok()) {
        Some(len) => len.size().saturating_add(value.len()).saturating_add(1),
        None => usize::MAX / 2,
    }
}

pub(crate) fn write_str(dst: &mut WriteCursor<'_>, value: &str) -> EncodeResult<()> {
    NowVarStr::new(value)?.encode(dst)
}

pub(crate) fn read_str(src: &mut ReadCursor<'_>) -> DecodeResult<String> {
    Ok(String::from(&*NowVarStr::decode(src)?))
}

/// The encoded size of a NOW_BROWSER_LIST count.
pub(crate) fn count_size(count: usize) -> usize {
    u32::try_from(count)
        .ok()
        .and_then(|count| VarU32::new(count).ok())
        .map_or(usize::MAX / 2, |count| count.size())
}

pub(crate) fn write_count(dst: &mut WriteCursor<'_>, count: usize) -> EncodeResult<()> {
    let count = u32::try_from(count).map_err(|_| invalid_field_err!("count", "too many list elements"))?;
    VarU32::new(count)?.encode(dst)
}

/// Reads a NOW_BROWSER_LIST count no larger than the bytes left, since every element takes at
/// least one byte.
pub(crate) fn read_count(src: &mut ReadCursor<'_>) -> DecodeResult<usize> {
    let count = usize::try_from(VarU32::decode(src)?.value())
        .map_err(|_| invalid_field_err!("count", "list count does not fit"))?;
    if count > src.len() {
        return Err(invalid_field_err!("count", "list count exceeds the message"));
    }
    Ok(count)
}

/// A message body: everything after the NOW_HEADER.
pub(crate) trait Body {
    const NAME: &'static str;
    const CLASS: NowMessageClass;
    const KIND: u8;

    fn flags(&self) -> u16 {
        0
    }

    fn body_size(&self) -> usize;

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()>;
}

pub(crate) fn encode_message<B: Body>(body: &B, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
    let size = body.body_size();
    let header = NowHeader {
        size: u32::try_from(size).map_err(|_| invalid_field_err!("msgSize", "message too large"))?,
        class: B::CLASS,
        kind: B::KIND,
        flags: body.flags(),
    };
    ensure_size!(ctx: B::NAME, in: dst, size: NowHeader::FIXED_PART_SIZE.saturating_add(size));
    header.encode(dst)?;
    body.encode_body(dst)
}

pub(crate) fn message_size<B: Body>(body: &B) -> usize {
    NowHeader::FIXED_PART_SIZE.saturating_add(body.body_size())
}

/// Implements `Encode` for a message through its [`Body`].
macro_rules! impl_encode_via_body {
    ($ty:ty) => {
        impl ironrdp_core::Encode for $ty {
            fn encode(&self, dst: &mut ironrdp_core::WriteCursor<'_>) -> ironrdp_core::EncodeResult<()> {
                crate::wire::encode_message(self, dst)
            }

            fn name(&self) -> &'static str {
                <Self as crate::wire::Body>::NAME
            }

            fn size(&self) -> usize {
                crate::wire::message_size(self)
            }
        }
    };
}

pub(crate) use impl_encode_via_body;
