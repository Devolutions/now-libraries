//! Encoding helpers shared by the messages.

use alloc::string::String;
use alloc::vec::Vec;

use ironrdp_core::{
    cast_length, ensure_size, invalid_field_err, Decode as _, DecodeResult, Encode as _, EncodeResult, ReadCursor,
    WriteCursor,
};
use now_proto_pdu::{NowHeader, NowMessageClass, NowVarStr, VarU32};

/// Allocates a payload buffer of `len` bytes, rejecting sizes that do not fit in a `NOW_VARU32`
/// (including `usize::MAX / 2` overflow sentinels from size helpers) before allocating.
pub(crate) fn alloc_payload_buf(len: usize) -> EncodeResult<Vec<u8>> {
    let len_u32 = u32::try_from(len).map_err(|_| invalid_field_err!("payload", "payload too large"))?;
    let _ = VarU32::new(len_u32)?;
    Ok(alloc::vec![0u8; len])
}

/// The encoded size of `value` as a NOW_VARSTR. A string too long for the encoding reports a size
/// that fails the encode instead.
pub(crate) fn str_size(value: &str) -> usize {
    match u32::try_from(value.len()).ok().and_then(|len| VarU32::new(len).ok()) {
        Some(len) => len.size().saturating_add(value.len()).saturating_add(1),
        None => usize::MAX / 2,
    }
}

/// Writes a NOW_VARSTR. NOW-BROWSER text never contains U+0000, so that a receiver handing it to a
/// C string API does not see it truncated.
pub(crate) fn write_str(dst: &mut WriteCursor<'_>, value: &str) -> EncodeResult<()> {
    if value.contains('\0') {
        return Err(invalid_field_err!("string value", "contains U+0000"));
    }
    NowVarStr::new(value)?.encode(dst)
}

/// Reads a NOW_VARSTR, refusing a terminator other than 0x00 and text that contains U+0000.
pub(crate) fn read_str(src: &mut ReadCursor<'_>) -> DecodeResult<String> {
    let len: usize = cast_length!("len", VarU32::decode(src)?.value())?;
    ensure_size!(in: src, size: len);
    let bytes = src.read_slice(len);
    ensure_size!(in: src, size: 1);
    if src.read_u8() != 0 {
        return Err(invalid_field_err!("null", "string terminator is not 0x00"));
    }
    let value = core::str::from_utf8(bytes).map_err(|_| invalid_field_err!("string value", "invalid utf-8"))?;
    if value.contains('\0') {
        return Err(invalid_field_err!("string value", "contains U+0000"));
    }
    Ok(String::from(value))
}

/// The encoded size of a payload of `len` bytes, which travels as a NOW_VARBUF. A payload too long
/// for the encoding reports a size that fails the encode instead.
pub(crate) fn payload_size(len: usize) -> usize {
    match u32::try_from(len).ok().and_then(|len| VarU32::new(len).ok()) {
        Some(prefix) => prefix.size().saturating_add(len),
        None => usize::MAX / 2,
    }
}

/// Writes the length prefix of a NOW_VARBUF payload of `len` bytes, which the caller writes next.
pub(crate) fn write_payload_len(dst: &mut WriteCursor<'_>, len: usize) -> EncodeResult<()> {
    let len = u32::try_from(len).map_err(|_| invalid_field_err!("payload", "payload too large"))?;
    VarU32::new(len)?.encode(dst)
}

/// Reads a NOW_VARBUF payload. Its reader ignores the bytes after the fields it knows, which a
/// newer minor version may have appended.
pub(crate) fn read_payload<'a>(src: &mut ReadCursor<'a>) -> DecodeResult<&'a [u8]> {
    let len = usize::try_from(VarU32::decode(src)?.value())
        .map_err(|_| invalid_field_err!("payload", "payload length does not fit"))?;
    ensure_size!(ctx: "payload", in: src, size: len);
    Ok(src.read_slice(len))
}

/// The encoded size of one record in a `NOW_BROWSER_RECORD_LIST`, framed as a `NOW_VARBUF`.
pub(crate) fn record_size(inner_len: usize) -> usize {
    payload_size(inner_len)
}

/// Writes one `NOW_BROWSER_RECORD_LIST` record framed as a `NOW_VARBUF`.
pub(crate) fn write_record(
    dst: &mut WriteCursor<'_>,
    inner_len: usize,
    write: impl FnOnce(&mut WriteCursor<'_>) -> EncodeResult<()>,
) -> EncodeResult<()> {
    write_payload_len(dst, inner_len)?;
    ensure_size!(ctx: "record", in: dst, size: inner_len);
    let before = dst.len();
    write(dst)?;
    debug_assert_eq!(before - dst.len(), inner_len);
    Ok(())
}

/// Reads one `NOW_BROWSER_RECORD_LIST` record from its `NOW_VARBUF` slice, silently ignoring any
/// trailing bytes appended by a newer minor version.
pub(crate) fn read_record<T>(
    src: &mut ReadCursor<'_>,
    read: impl FnOnce(&mut ReadCursor<'_>) -> DecodeResult<T>,
) -> DecodeResult<T> {
    let bytes = read_payload(src)?;
    let mut record = ReadCursor::new(bytes);
    read(&mut record)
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
