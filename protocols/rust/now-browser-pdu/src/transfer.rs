//! Transfer class messages: byte streams and the image cache.

use alloc::string::String;
use alloc::vec::Vec;

use bitflags::bitflags;
use ironrdp_core::{
    ensure_size, invalid_field_err, Decode as _, DecodeResult, Encode as _, EncodeResult, IntoOwned as _, ReadCursor,
    WriteCursor,
};
use now_proto_pdu::{NowMessageClass, NowStatus, NowStatusError};

use crate::wire::{
    impl_encode_via_body, payload_size, read_payload, read_str, str_size, write_payload_len, write_str, Body,
};
use crate::NowBrowserMessageClass;

/// Maximum transfer chunk size in bytes (64 KiB).
pub const MAX_TRANSFER_CHUNK_SIZE: u32 = 65_536;
/// Maximum image width or height in pixels for [`NowBrowserImagePutMsg`].
pub const MAX_IMAGE_DIMENSION: u16 = 1024;

/// Message types of the transfer class.
pub struct NowBrowserTransferMsgKind;

impl NowBrowserTransferMsgKind {
    pub const OPEN: u8 = 0x01;
    pub const READ_REQ: u8 = 0x02;
    pub const READ_RSP: u8 = 0x03;
    pub const WRITE_REQ: u8 = 0x04;
    pub const WRITE_RSP: u8 = 0x05;
    pub const PUSH: u8 = 0x06;
    pub const CREDIT: u8 = 0x07;
    pub const CLOSE: u8 = 0x08;
    pub const IMAGE_PUT: u8 = 0x09;
    pub const IMAGE_DELETE: u8 = 0x0A;
    pub const COMMIT_REQ: u8 = 0x0B;
    pub const COMMIT_RSP: u8 = 0x0C;
}

bitflags! {
    /// Transfer class capabilities.
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
    pub struct NowBrowserTransferCaps: u32 {
        const READ = 0x0000_0001;
        const WRITE = 0x0000_0002;
        const PUSH = 0x0000_0004;
        const IMAGES = 0x0000_0008;
    }
}

/// What a transfer stream carries.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserTransferPurpose(pub u8);

impl NowBrowserTransferPurpose {
    pub const PICKED_FILE: Self = Self(0x01);
    pub const SAVE_TARGET: Self = Self(0x02);
    pub const DOWNLOAD: Self = Self(0x03);
    pub const PRINT_DOCUMENT: Self = Self(0x04);
    pub const SHARED_FILE: Self = Self(0x05);
}

bitflags! {
    /// How the peer may use a transfer stream.
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default)]
    pub struct NowBrowserTransferAccess: u8 {
        const READ = 0x01;
        const WRITE = 0x02;
        const PUSH = 0x04;
    }
}

/// Opens a transfer stream.
///
/// NOW-BROWSER: NOW_BROWSER_TRANSFER_OPEN_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserTransferOpenMsg {
    pub stream_id: u32,
    pub purpose: NowBrowserTransferPurpose,
    pub access: NowBrowserTransferAccess,
    /// Size in bytes, or [`Self::UNKNOWN_SIZE`].
    pub size: u64,
    pub name: String,
    pub media_type: String,
}

impl NowBrowserTransferOpenMsg {
    const FIXED_PART_SIZE: usize = 14;
    pub const UNKNOWN_SIZE: u64 = u64::MAX;

    pub fn new(
        stream_id: u32,
        purpose: NowBrowserTransferPurpose,
        access: NowBrowserTransferAccess,
        size: u64,
        name: impl Into<String>,
        media_type: impl Into<String>,
    ) -> Self {
        Self {
            stream_id,
            purpose,
            access,
            size,
            name: name.into(),
            media_type: media_type.into(),
        }
    }

    pub fn known_size(&self) -> Option<u64> {
        (self.size != Self::UNKNOWN_SIZE).then_some(self.size)
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_TRANSFER_OPEN_MSG", in: src, size: Self::FIXED_PART_SIZE);
        Ok(Self {
            stream_id: src.read_u32(),
            purpose: NowBrowserTransferPurpose(src.read_u8()),
            access: NowBrowserTransferAccess::from_bits_retain(src.read_u8()),
            size: src.read_u64(),
            name: read_str(src)?,
            media_type: read_str(src)?,
        })
    }
}

impl Body for NowBrowserTransferOpenMsg {
    const NAME: &'static str = "NOW_BROWSER_TRANSFER_OPEN_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::TRANSFER;
    const KIND: u8 = NowBrowserTransferMsgKind::OPEN;

    fn body_size(&self) -> usize {
        Self::FIXED_PART_SIZE
            .saturating_add(str_size(&self.name))
            .saturating_add(str_size(&self.media_type))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: self.body_size());
        dst.write_u32(self.stream_id);
        dst.write_u8(self.purpose.0);
        dst.write_u8(self.access.bits());
        dst.write_u64(self.size);
        write_str(dst, &self.name)?;
        write_str(dst, &self.media_type)
    }
}

impl_encode_via_body!(NowBrowserTransferOpenMsg);

/// Positioned read request on a transfer stream.
///
/// NOW-BROWSER: NOW_BROWSER_TRANSFER_READ_REQ_MSG
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserTransferReadReqMsg {
    pub request_id: u32,
    pub stream_id: u32,
    pub offset: u64,
    /// At most [`MAX_TRANSFER_CHUNK_SIZE`].
    pub length: u32,
}

impl NowBrowserTransferReadReqMsg {
    const SIZE: usize = 20;

    pub fn new(request_id: u32, stream_id: u32, offset: u64, length: u32) -> Self {
        Self {
            request_id,
            stream_id,
            offset,
            length,
        }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_TRANSFER_READ_REQ_MSG", in: src, size: Self::SIZE);
        let request_id = src.read_u32();
        let stream_id = src.read_u32();
        let offset = src.read_u64();
        let length = src.read_u32();
        if length > MAX_TRANSFER_CHUNK_SIZE {
            return Err(invalid_field_err!("length", "exceeds 64 KiB transfer chunk limit"));
        }
        Ok(Self {
            request_id,
            stream_id,
            offset,
            length,
        })
    }
}

impl Body for NowBrowserTransferReadReqMsg {
    const NAME: &'static str = "NOW_BROWSER_TRANSFER_READ_REQ_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::TRANSFER;
    const KIND: u8 = NowBrowserTransferMsgKind::READ_REQ;

    fn body_size(&self) -> usize {
        Self::SIZE
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        if self.length > MAX_TRANSFER_CHUNK_SIZE {
            return Err(invalid_field_err!("length", "exceeds 64 KiB transfer chunk limit"));
        }
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::SIZE);
        dst.write_u32(self.request_id);
        dst.write_u32(self.stream_id);
        dst.write_u64(self.offset);
        dst.write_u32(self.length);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserTransferReadReqMsg);

/// Positioned read response on a transfer stream.
///
/// NOW-BROWSER: NOW_BROWSER_TRANSFER_READ_RSP_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserTransferReadRspMsg {
    eof: bool,
    request_id: u32,
    status: NowStatus<'static>,
    data: Vec<u8>,
}

impl NowBrowserTransferReadRspMsg {
    const EOF: u16 = 0x0001;

    pub fn new(request_id: u32, data: Vec<u8>, eof: bool) -> Self {
        Self {
            eof,
            request_id,
            status: NowStatus::new_success(),
            data,
        }
    }

    pub fn from_error(request_id: u32, error: impl Into<NowStatusError>) -> Self {
        Self {
            eof: false,
            request_id,
            status: NowStatus::new_error(error),
            data: Vec::new(),
        }
    }

    pub fn to_result(&self) -> Result<(), NowStatusError> {
        self.status.to_result()
    }

    pub fn request_id(&self) -> u32 {
        self.request_id
    }

    pub fn is_eof(&self) -> bool {
        self.eof
    }

    pub fn data(&self) -> &[u8] {
        &self.data
    }

    pub(crate) fn decode_body(flags: u16, src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_TRANSFER_READ_RSP_MSG", in: src, size: 4);
        let request_id = src.read_u32();
        let status = NowStatus::decode(src)?.into_owned();
        let data = read_payload(src)?;
        if data.len() > MAX_TRANSFER_CHUNK_SIZE as usize {
            return Err(invalid_field_err!("data", "exceeds 64 KiB transfer chunk limit"));
        }
        Ok(Self {
            eof: flags & Self::EOF != 0,
            request_id,
            status,
            data: data.to_vec(),
        })
    }
}

impl Body for NowBrowserTransferReadRspMsg {
    const NAME: &'static str = "NOW_BROWSER_TRANSFER_READ_RSP_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::TRANSFER;
    const KIND: u8 = NowBrowserTransferMsgKind::READ_RSP;

    fn flags(&self) -> u16 {
        if self.eof {
            Self::EOF
        } else {
            0
        }
    }

    fn body_size(&self) -> usize {
        4usize
            .saturating_add(self.status.size())
            .saturating_add(payload_size(self.data.len()))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        if self.data.len() > MAX_TRANSFER_CHUNK_SIZE as usize {
            return Err(invalid_field_err!("data", "exceeds 64 KiB transfer chunk limit"));
        }
        ensure_size!(ctx: Self::NAME, in: dst, size: 4);
        dst.write_u32(self.request_id);
        self.status.encode(dst)?;
        write_payload_len(dst, self.data.len())?;
        ensure_size!(ctx: Self::NAME, in: dst, size: self.data.len());
        dst.write_slice(&self.data);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserTransferReadRspMsg);

/// Positioned write request on a transfer stream.
///
/// NOW-BROWSER: NOW_BROWSER_TRANSFER_WRITE_REQ_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserTransferWriteReqMsg {
    pub truncate: bool,
    pub request_id: u32,
    pub stream_id: u32,
    pub offset: u64,
    /// At most [`MAX_TRANSFER_CHUNK_SIZE`] bytes.
    pub data: Vec<u8>,
}

impl NowBrowserTransferWriteReqMsg {
    const TRUNCATE: u16 = 0x0001;
    const FIXED_PART_SIZE: usize = 16;

    pub fn new(request_id: u32, stream_id: u32, offset: u64, data: Vec<u8>) -> Self {
        Self {
            truncate: false,
            request_id,
            stream_id,
            offset,
            data,
        }
    }

    #[must_use]
    pub fn with_truncate(mut self, truncate: bool) -> Self {
        self.truncate = truncate;
        self
    }

    pub(crate) fn decode_body(flags: u16, src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_TRANSFER_WRITE_REQ_MSG", in: src, size: Self::FIXED_PART_SIZE);
        let request_id = src.read_u32();
        let stream_id = src.read_u32();
        let offset = src.read_u64();
        let data = read_payload(src)?;
        if data.len() > MAX_TRANSFER_CHUNK_SIZE as usize {
            return Err(invalid_field_err!("data", "exceeds 64 KiB transfer chunk limit"));
        }
        Ok(Self {
            truncate: flags & Self::TRUNCATE != 0,
            request_id,
            stream_id,
            offset,
            data: data.to_vec(),
        })
    }
}

impl Body for NowBrowserTransferWriteReqMsg {
    const NAME: &'static str = "NOW_BROWSER_TRANSFER_WRITE_REQ_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::TRANSFER;
    const KIND: u8 = NowBrowserTransferMsgKind::WRITE_REQ;

    fn flags(&self) -> u16 {
        if self.truncate {
            Self::TRUNCATE
        } else {
            0
        }
    }

    fn body_size(&self) -> usize {
        Self::FIXED_PART_SIZE.saturating_add(payload_size(self.data.len()))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        if self.data.len() > MAX_TRANSFER_CHUNK_SIZE as usize {
            return Err(invalid_field_err!("data", "exceeds 64 KiB transfer chunk limit"));
        }
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::FIXED_PART_SIZE);
        dst.write_u32(self.request_id);
        dst.write_u32(self.stream_id);
        dst.write_u64(self.offset);
        write_payload_len(dst, self.data.len())?;
        ensure_size!(ctx: Self::NAME, in: dst, size: self.data.len());
        dst.write_slice(&self.data);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserTransferWriteReqMsg);

/// Positioned write response on a transfer stream.
///
/// NOW-BROWSER: NOW_BROWSER_TRANSFER_WRITE_RSP_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserTransferWriteRspMsg {
    request_id: u32,
    status: NowStatus<'static>,
}

impl NowBrowserTransferWriteRspMsg {
    pub fn new(request_id: u32) -> Self {
        Self {
            request_id,
            status: NowStatus::new_success(),
        }
    }

    pub fn from_error(request_id: u32, error: impl Into<NowStatusError>) -> Self {
        Self {
            request_id,
            status: NowStatus::new_error(error),
        }
    }

    pub fn to_result(&self) -> Result<(), NowStatusError> {
        self.status.to_result()
    }

    pub fn request_id(&self) -> u32 {
        self.request_id
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_TRANSFER_WRITE_RSP_MSG", in: src, size: 4);
        Ok(Self {
            request_id: src.read_u32(),
            status: NowStatus::decode(src)?.into_owned(),
        })
    }
}

impl Body for NowBrowserTransferWriteRspMsg {
    const NAME: &'static str = "NOW_BROWSER_TRANSFER_WRITE_RSP_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::TRANSFER;
    const KIND: u8 = NowBrowserTransferMsgKind::WRITE_RSP;

    fn body_size(&self) -> usize {
        4usize.saturating_add(self.status.size())
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: 4);
        dst.write_u32(self.request_id);
        self.status.encode(dst)
    }
}

impl_encode_via_body!(NowBrowserTransferWriteRspMsg);

/// Next chunk of a pushed transfer stream.
///
/// NOW-BROWSER: NOW_BROWSER_TRANSFER_PUSH_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserTransferPushMsg {
    pub last: bool,
    pub stream_id: u32,
    /// At most [`MAX_TRANSFER_CHUNK_SIZE`] bytes.
    pub data: Vec<u8>,
}

impl NowBrowserTransferPushMsg {
    const LAST: u16 = 0x0001;

    pub fn new(stream_id: u32, data: Vec<u8>, last: bool) -> Self {
        Self { last, stream_id, data }
    }

    pub(crate) fn decode_body(flags: u16, src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_TRANSFER_PUSH_MSG", in: src, size: 4);
        let stream_id = src.read_u32();
        let data = read_payload(src)?;
        if data.len() > MAX_TRANSFER_CHUNK_SIZE as usize {
            return Err(invalid_field_err!("data", "exceeds 64 KiB transfer chunk limit"));
        }
        Ok(Self {
            last: flags & Self::LAST != 0,
            stream_id,
            data: data.to_vec(),
        })
    }
}

impl Body for NowBrowserTransferPushMsg {
    const NAME: &'static str = "NOW_BROWSER_TRANSFER_PUSH_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::TRANSFER;
    const KIND: u8 = NowBrowserTransferMsgKind::PUSH;

    fn flags(&self) -> u16 {
        if self.last {
            Self::LAST
        } else {
            0
        }
    }

    fn body_size(&self) -> usize {
        4usize.saturating_add(payload_size(self.data.len()))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        if self.data.len() > MAX_TRANSFER_CHUNK_SIZE as usize {
            return Err(invalid_field_err!("data", "exceeds 64 KiB transfer chunk limit"));
        }
        ensure_size!(ctx: Self::NAME, in: dst, size: 4);
        dst.write_u32(self.stream_id);
        write_payload_len(dst, self.data.len())?;
        ensure_size!(ctx: Self::NAME, in: dst, size: self.data.len());
        dst.write_slice(&self.data);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserTransferPushMsg);

/// Grants flow-control credit for a pushed transfer stream.
///
/// NOW-BROWSER: NOW_BROWSER_TRANSFER_CREDIT_MSG
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserTransferCreditMsg {
    pub stream_id: u32,
    pub bytes: u32,
}

impl NowBrowserTransferCreditMsg {
    const SIZE: usize = 8;

    pub fn new(stream_id: u32, bytes: u32) -> Self {
        Self { stream_id, bytes }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_TRANSFER_CREDIT_MSG", in: src, size: Self::SIZE);
        Ok(Self {
            stream_id: src.read_u32(),
            bytes: src.read_u32(),
        })
    }
}

impl Body for NowBrowserTransferCreditMsg {
    const NAME: &'static str = "NOW_BROWSER_TRANSFER_CREDIT_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::TRANSFER;
    const KIND: u8 = NowBrowserTransferMsgKind::CREDIT;

    fn body_size(&self) -> usize {
        Self::SIZE
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::SIZE);
        dst.write_u32(self.stream_id);
        dst.write_u32(self.bytes);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserTransferCreditMsg);

/// Closes a transfer stream.
///
/// NOW-BROWSER: NOW_BROWSER_TRANSFER_CLOSE_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserTransferCloseMsg {
    commit: bool,
    stream_id: u32,
    status: NowStatus<'static>,
}

impl NowBrowserTransferCloseMsg {
    const COMMIT: u16 = 0x0001;

    pub fn new(stream_id: u32, commit: bool) -> Self {
        Self {
            commit,
            stream_id,
            status: NowStatus::new_success(),
        }
    }

    pub fn from_error(stream_id: u32, error: impl Into<NowStatusError>) -> Self {
        Self {
            commit: false,
            stream_id,
            status: NowStatus::new_error(error),
        }
    }

    pub fn to_result(&self) -> Result<(), NowStatusError> {
        self.status.to_result()
    }

    pub fn stream_id(&self) -> u32 {
        self.stream_id
    }

    pub fn commit(&self) -> bool {
        self.commit
    }

    pub(crate) fn decode_body(flags: u16, src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_TRANSFER_CLOSE_MSG", in: src, size: 4);
        Ok(Self {
            commit: flags & Self::COMMIT != 0,
            stream_id: src.read_u32(),
            status: NowStatus::decode(src)?.into_owned(),
        })
    }
}

impl Body for NowBrowserTransferCloseMsg {
    const NAME: &'static str = "NOW_BROWSER_TRANSFER_CLOSE_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::TRANSFER;
    const KIND: u8 = NowBrowserTransferMsgKind::CLOSE;

    fn flags(&self) -> u16 {
        if self.commit {
            Self::COMMIT
        } else {
            0
        }
    }

    fn body_size(&self) -> usize {
        4usize.saturating_add(self.status.size())
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: 4);
        dst.write_u32(self.stream_id);
        self.status.encode(dst)
    }
}

impl_encode_via_body!(NowBrowserTransferCloseMsg);

/// Stores or replaces a PNG image in the client's image cache.
///
/// NOW-BROWSER: NOW_BROWSER_IMAGE_PUT_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserImagePutMsg {
    pub image_id: u32,
    /// Image width in pixels, at most [`MAX_IMAGE_DIMENSION`].
    pub width: u16,
    /// Image height in pixels, at most [`MAX_IMAGE_DIMENSION`].
    pub height: u16,
    /// Density in percent (100 = 1x, 200 = 2x).
    pub scale: u32,
    /// Re-encoded PNG bytes.
    pub data: Vec<u8>,
}

impl NowBrowserImagePutMsg {
    const FIXED_PART_SIZE: usize = 12;

    pub fn new(image_id: u32, width: u16, height: u16, scale: u32, data: Vec<u8>) -> Self {
        Self {
            image_id,
            width,
            height,
            scale,
            data,
        }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_IMAGE_PUT_MSG", in: src, size: Self::FIXED_PART_SIZE);
        let image_id = src.read_u32();
        let width = src.read_u16();
        let height = src.read_u16();
        if width == 0 || height == 0 || width > MAX_IMAGE_DIMENSION || height > MAX_IMAGE_DIMENSION {
            return Err(invalid_field_err!("width/height", "image dimension must be 1..=1024"));
        }
        let scale = src.read_u32();
        if scale == 0 {
            return Err(invalid_field_err!("scale", "image scale must be non-zero"));
        }
        let data = read_payload(src)?;
        if data.is_empty() {
            return Err(invalid_field_err!("data", "image data must not be empty"));
        }
        Ok(Self {
            image_id,
            width,
            height,
            scale,
            data: data.to_vec(),
        })
    }
}

impl Body for NowBrowserImagePutMsg {
    const NAME: &'static str = "NOW_BROWSER_IMAGE_PUT_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::TRANSFER;
    const KIND: u8 = NowBrowserTransferMsgKind::IMAGE_PUT;

    fn body_size(&self) -> usize {
        Self::FIXED_PART_SIZE.saturating_add(payload_size(self.data.len()))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        if self.width == 0 || self.height == 0 || self.width > MAX_IMAGE_DIMENSION || self.height > MAX_IMAGE_DIMENSION
        {
            return Err(invalid_field_err!("width/height", "image dimension must be 1..=1024"));
        }
        if self.scale == 0 {
            return Err(invalid_field_err!("scale", "image scale must be non-zero"));
        }
        if self.data.is_empty() {
            return Err(invalid_field_err!("data", "image data must not be empty"));
        }
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::FIXED_PART_SIZE);
        dst.write_u32(self.image_id);
        dst.write_u16(self.width);
        dst.write_u16(self.height);
        dst.write_u32(self.scale);
        write_payload_len(dst, self.data.len())?;
        ensure_size!(ctx: Self::NAME, in: dst, size: self.data.len());
        dst.write_slice(&self.data);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserImagePutMsg);

/// Removes an image from the client's image cache.
///
/// NOW-BROWSER: NOW_BROWSER_IMAGE_DELETE_MSG
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserImageDeleteMsg {
    pub image_id: u32,
}

impl NowBrowserImageDeleteMsg {
    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_IMAGE_DELETE_MSG", in: src, size: 4);
        Ok(Self {
            image_id: src.read_u32(),
        })
    }
}

impl Body for NowBrowserImageDeleteMsg {
    const NAME: &'static str = "NOW_BROWSER_IMAGE_DELETE_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::TRANSFER;
    const KIND: u8 = NowBrowserTransferMsgKind::IMAGE_DELETE;

    fn body_size(&self) -> usize {
        4
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: 4);
        dst.write_u32(self.image_id);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserImageDeleteMsg);

/// Asks the owner of a writable transfer stream to flush and commit the written data, reporting
/// any commit error (such as disk full or a locked target file) in [`NowBrowserTransferCommitRspMsg`].
///
/// NOW-BROWSER: NOW_BROWSER_TRANSFER_COMMIT_REQ_MSG
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserTransferCommitReqMsg {
    pub request_id: u32,
    pub stream_id: u32,
}

impl NowBrowserTransferCommitReqMsg {
    const SIZE: usize = 8;

    pub fn new(request_id: u32, stream_id: u32) -> Self {
        Self { request_id, stream_id }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_TRANSFER_COMMIT_REQ_MSG", in: src, size: Self::SIZE);
        Ok(Self {
            request_id: src.read_u32(),
            stream_id: src.read_u32(),
        })
    }
}

impl Body for NowBrowserTransferCommitReqMsg {
    const NAME: &'static str = "NOW_BROWSER_TRANSFER_COMMIT_REQ_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::TRANSFER;
    const KIND: u8 = NowBrowserTransferMsgKind::COMMIT_REQ;

    fn body_size(&self) -> usize {
        Self::SIZE
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::SIZE);
        dst.write_u32(self.request_id);
        dst.write_u32(self.stream_id);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserTransferCommitReqMsg);

/// Reports the outcome of committing a writable transfer stream.
///
/// NOW-BROWSER: NOW_BROWSER_TRANSFER_COMMIT_RSP_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserTransferCommitRspMsg {
    request_id: u32,
    status: NowStatus<'static>,
}

impl NowBrowserTransferCommitRspMsg {
    pub fn new(request_id: u32) -> Self {
        Self {
            request_id,
            status: NowStatus::new_success(),
        }
    }

    pub fn from_error(request_id: u32, error: impl Into<NowStatusError>) -> Self {
        Self {
            request_id,
            status: NowStatus::new_error(error),
        }
    }

    pub fn request_id(&self) -> u32 {
        self.request_id
    }

    pub fn to_result(&self) -> Result<(), NowStatusError> {
        self.status.to_result()
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_TRANSFER_COMMIT_RSP_MSG", in: src, size: 4);
        Ok(Self {
            request_id: src.read_u32(),
            status: NowStatus::decode(src)?.into_owned(),
        })
    }
}

impl Body for NowBrowserTransferCommitRspMsg {
    const NAME: &'static str = "NOW_BROWSER_TRANSFER_COMMIT_RSP_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::TRANSFER;
    const KIND: u8 = NowBrowserTransferMsgKind::COMMIT_RSP;

    fn body_size(&self) -> usize {
        4usize.saturating_add(self.status.size())
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: 4);
        dst.write_u32(self.request_id);
        self.status.encode(dst)
    }
}

impl_encode_via_body!(NowBrowserTransferCommitRspMsg);
