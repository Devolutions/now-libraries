//! Picker class messages: color, date/time, file, folder, save, eyedropper, and contacts pickers.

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
use crate::{
    NowBrowserCancelReason, NowBrowserContext, NowBrowserDecision, NowBrowserMessageClass, NowBrowserOrigin,
    NowBrowserRect,
};

bitflags! {
    /// Picker class capabilities.
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
    pub struct NowBrowserPickerCaps: u32 {
        const COLOR = 0x0000_0001;
        const DATE_TIME = 0x0000_0002;
        const FILE_OPEN = 0x0000_0004;
        const FOLDER = 0x0000_0008;
        const FILE_SAVE = 0x0000_0010;
        const EYEDROPPER = 0x0000_0020;
        const CONTACTS = 0x0000_0040;
        const DELIVER_STREAM = 0x0000_1000;
        const DELIVER_DRIVE = 0x0000_2000;
        const WRITE = 0x0000_4000;
    }
}

/// What kind of picker a [`NowBrowserPickerReqMsg`] opens.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserPickerKind(pub u8);

impl NowBrowserPickerKind {
    pub const COLOR: Self = Self(0x01);
    pub const DATE_TIME: Self = Self(0x02);
    pub const FILE_OPEN: Self = Self(0x03);
    pub const FOLDER_OPEN: Self = Self(0x04);
    pub const FILE_SAVE: Self = Self(0x05);
    pub const EYEDROPPER: Self = Self(0x06);
    pub const CONTACTS: Self = Self(0x07);
}

/// Input type of a date/time picker.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserDateTimeKind(pub u8);

impl NowBrowserDateTimeKind {
    pub const DATE: Self = Self(0);
    pub const TIME: Self = Self(1);
    pub const DATETIME_LOCAL: Self = Self(2);
    pub const MONTH: Self = Self(3);
    pub const WEEK: Self = Self(4);
}

bitflags! {
    /// Flags of a [`NowBrowserFileRequest`].
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default)]
    pub struct NowBrowserFileRequestFlags: u8 {
        const MULTIPLE = 0x01;
        const WRITE = 0x02;
        const ACCEPT_ALL = 0x04;
        const DELIVER_STREAM = 0x08;
        const DELIVER_DRIVE = 0x10;
    }
}

/// Well-known starting directory for a file picker.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct NowBrowserStartIn(pub u8);

impl NowBrowserStartIn {
    pub const DEFAULT: Self = Self(0);
    pub const DOCUMENTS: Self = Self(1);
    pub const DOWNLOADS: Self = Self(2);
    pub const DESKTOP: Self = Self(3);
    pub const PICTURES: Self = Self(4);
    pub const MUSIC: Self = Self(5);
    pub const VIDEOS: Self = Self(6);
}

/// One file-type filter entry in a [`NowBrowserFileRequest`].
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserFileFilter {
    pub description: String,
    /// Comma-separated media types and extensions such as `image/png,.png,.apng`.
    pub accept: String,
}

impl NowBrowserFileFilter {
    pub fn new(description: impl Into<String>, accept: impl Into<String>) -> Self {
        Self {
            description: description.into(),
            accept: accept.into(),
        }
    }

    fn size(&self) -> usize {
        str_size(&self.description).saturating_add(str_size(&self.accept))
    }

    fn encode(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        write_str(dst, &self.description)?;
        write_str(dst, &self.accept)
    }

    fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        Ok(Self {
            description: read_str(src)?,
            accept: read_str(src)?,
        })
    }
}

/// Request payload for file open, folder open, and file save pickers.
#[derive(Debug, Clone, PartialEq, Eq, Default)]
pub struct NowBrowserFileRequest {
    pub flags: NowBrowserFileRequestFlags,
    pub start_in: NowBrowserStartIn,
    pub accept: Vec<NowBrowserFileFilter>,
    pub suggested_name: String,
    pub title: String,
}

impl NowBrowserFileRequest {
    fn size(&self) -> usize {
        2usize
            .saturating_add(count_size(self.accept.len()))
            .saturating_add(
                self.accept
                    .iter()
                    .fold(0usize, |acc, item| acc.saturating_add(record_size(item.size()))),
            )
            .saturating_add(str_size(&self.suggested_name))
            .saturating_add(str_size(&self.title))
    }

    fn encode(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: "NOW_BROWSER_FILE_REQUEST", in: dst, size: 2);
        dst.write_u8(self.flags.bits());
        dst.write_u8(self.start_in.0);
        write_count(dst, self.accept.len())?;
        for filter in &self.accept {
            write_record(dst, filter.size(), |dst| filter.encode(dst))?;
        }
        write_str(dst, &self.suggested_name)?;
        write_str(dst, &self.title)
    }

    fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_FILE_REQUEST", in: src, size: 2);
        let flags = NowBrowserFileRequestFlags::from_bits_retain(src.read_u8());
        let start_in = NowBrowserStartIn(src.read_u8());
        let count = read_count(src)?;
        let mut accept = Vec::new();
        for _ in 0..count {
            accept.push(read_record(src, NowBrowserFileFilter::decode)?);
        }
        Ok(Self {
            flags,
            start_in,
            accept,
            suggested_name: read_str(src)?,
            title: read_str(src)?,
        })
    }
}

bitflags! {
    /// Requested contact fields for a contacts picker.
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default)]
    pub struct NowBrowserContactProperties: u8 {
        const NAME = 0x01;
        const EMAIL = 0x02;
        const TELEPHONE = 0x04;
        const ADDRESS = 0x08;
    }
}

bitflags! {
    /// Flags of a contacts picker request.
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default)]
    pub struct NowBrowserContactFlags: u8 {
        const MULTIPLE = 0x01;
    }
}

/// One contact returned by a contacts picker.
#[derive(Debug, Clone, PartialEq, Eq, Default)]
pub struct NowBrowserContact {
    pub names: Vec<String>,
    pub emails: Vec<String>,
    pub telephones: Vec<String>,
    pub addresses: Vec<String>,
}

impl NowBrowserContact {
    fn list_size(values: &[String]) -> usize {
        count_size(values.len()).saturating_add(values.iter().fold(0usize, |acc, s| acc.saturating_add(str_size(s))))
    }

    fn encode_list(dst: &mut WriteCursor<'_>, values: &[String]) -> EncodeResult<()> {
        write_count(dst, values.len())?;
        for value in values {
            write_str(dst, value)?;
        }
        Ok(())
    }

    fn decode_list(src: &mut ReadCursor<'_>) -> DecodeResult<Vec<String>> {
        let count = read_count(src)?;
        let mut values = Vec::new();
        for _ in 0..count {
            values.push(read_str(src)?);
        }
        Ok(values)
    }

    fn size(&self) -> usize {
        Self::list_size(&self.names)
            .saturating_add(Self::list_size(&self.emails))
            .saturating_add(Self::list_size(&self.telephones))
            .saturating_add(Self::list_size(&self.addresses))
    }

    fn encode(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        Self::encode_list(dst, &self.names)?;
        Self::encode_list(dst, &self.emails)?;
        Self::encode_list(dst, &self.telephones)?;
        Self::encode_list(dst, &self.addresses)
    }

    fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        Ok(Self {
            names: Self::decode_list(src)?,
            emails: Self::decode_list(src)?,
            telephones: Self::decode_list(src)?,
            addresses: Self::decode_list(src)?,
        })
    }
}

/// How a picked file is delivered to the server.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserFileDelivery(pub u8);

impl NowBrowserFileDelivery {
    pub const STREAM: Self = Self(0x01);
    pub const DRIVE: Self = Self(0x02);
}

bitflags! {
    /// Flags of a [`NowBrowserPickedFile`].
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default)]
    pub struct NowBrowserPickedFileFlags: u8 {
        const WRITABLE = 0x01;
    }
}

/// One picked file or directory entry.
///
/// NOW-BROWSER: NOW_BROWSER_PICKED_FILE
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserPickedFile {
    pub delivery: NowBrowserFileDelivery,
    pub flags: NowBrowserPickedFileFlags,
    pub size: u64,
    /// NOW_BROWSER_TIMESTAMP (milliseconds since Unix epoch).
    pub last_modified: u64,
    pub stream_id: u32,
    pub drive_device_id: u32,
    pub name: String,
    pub relative_path: String,
    pub media_type: String,
    pub drive_path: String,
}

impl NowBrowserPickedFile {
    const FIXED_PART_SIZE: usize = 26;

    /// Returns whether `name` satisfies the NOW-BROWSER file name safety rule:
    /// contains no `/`, `\`, or `:`, and is not `.` or `..`.
    pub fn is_valid_name(name: &str) -> bool {
        name != "." && name != ".." && !name.contains(['/', '\\', ':'])
    }

    /// Returns whether `path` satisfies the NOW-BROWSER `relativePath` safety rule:
    /// empty, or `/`-separated non-empty segments containing no `\`, `:`, `.`, or `..`.
    pub fn is_valid_relative_path(path: &str) -> bool {
        if path.is_empty() {
            return true;
        }
        if path.contains(['\\', ':']) {
            return false;
        }
        path.split('/')
            .all(|segment| !segment.is_empty() && segment != "." && segment != "..")
    }

    pub fn via_stream(stream_id: u32, name: impl Into<String>, size: u64, last_modified: u64) -> Self {
        Self {
            delivery: NowBrowserFileDelivery::STREAM,
            flags: NowBrowserPickedFileFlags::empty(),
            size,
            last_modified,
            stream_id,
            drive_device_id: 0,
            name: name.into(),
            relative_path: String::new(),
            media_type: String::new(),
            drive_path: String::new(),
        }
    }

    pub fn via_drive(
        drive_device_id: u32,
        drive_path: impl Into<String>,
        name: impl Into<String>,
        size: u64,
        last_modified: u64,
    ) -> Self {
        Self {
            delivery: NowBrowserFileDelivery::DRIVE,
            flags: NowBrowserPickedFileFlags::empty(),
            size,
            last_modified,
            stream_id: 0,
            drive_device_id,
            name: name.into(),
            relative_path: String::new(),
            media_type: String::new(),
            drive_path: drive_path.into(),
        }
    }

    fn encoded_size(&self) -> usize {
        Self::FIXED_PART_SIZE
            .saturating_add(str_size(&self.name))
            .saturating_add(str_size(&self.relative_path))
            .saturating_add(str_size(&self.media_type))
            .saturating_add(str_size(&self.drive_path))
    }

    fn encode(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        if !Self::is_valid_name(&self.name) {
            return Err(invalid_field_err!("name", "invalid file name"));
        }
        if !Self::is_valid_relative_path(&self.relative_path) {
            return Err(invalid_field_err!("relativePath", "invalid relative path"));
        }
        ensure_size!(ctx: "NOW_BROWSER_PICKED_FILE", in: dst, size: Self::FIXED_PART_SIZE);
        dst.write_u8(self.delivery.0);
        dst.write_u8(self.flags.bits());
        dst.write_u64(self.size);
        dst.write_u64(self.last_modified);
        dst.write_u32(self.stream_id);
        dst.write_u32(self.drive_device_id);
        write_str(dst, &self.name)?;
        write_str(dst, &self.relative_path)?;
        write_str(dst, &self.media_type)?;
        write_str(dst, &self.drive_path)
    }

    fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_PICKED_FILE", in: src, size: Self::FIXED_PART_SIZE);
        let delivery = NowBrowserFileDelivery(src.read_u8());
        let flags = NowBrowserPickedFileFlags::from_bits_retain(src.read_u8());
        let size = src.read_u64();
        let last_modified = src.read_u64();
        let stream_id = src.read_u32();
        let drive_device_id = src.read_u32();
        let name = read_str(src)?;
        if !Self::is_valid_name(&name) {
            return Err(invalid_field_err!("name", "invalid file name"));
        }
        let relative_path = read_str(src)?;
        if !Self::is_valid_relative_path(&relative_path) {
            return Err(invalid_field_err!("relativePath", "invalid relative path"));
        }
        let media_type = read_str(src)?;
        let drive_path = read_str(src)?;
        Ok(Self {
            delivery,
            flags,
            size,
            last_modified,
            stream_id,
            drive_device_id,
            name,
            relative_path,
            media_type,
            drive_path,
        })
    }
}

/// Request payload of [`NowBrowserPickerReqMsg`].
#[derive(Debug, Clone, PartialEq, Eq)]
pub enum NowBrowserPickerReqPayload {
    Color {
        /// Current color in `0xRRGGBBAA`.
        current: u32,
        suggested: Vec<u32>,
    },
    DateTime {
        input_type: NowBrowserDateTimeKind,
        value: String,
        min: String,
        max: String,
        step: String,
    },
    FileOpen(NowBrowserFileRequest),
    FolderOpen(NowBrowserFileRequest),
    FileSave(NowBrowserFileRequest),
    Eyedropper,
    Contacts {
        properties: NowBrowserContactProperties,
        flags: NowBrowserContactFlags,
    },
    Other {
        kind: NowBrowserPickerKind,
        payload: Vec<u8>,
    },
}

impl NowBrowserPickerReqPayload {
    pub fn kind(&self) -> NowBrowserPickerKind {
        match self {
            Self::Color { .. } => NowBrowserPickerKind::COLOR,
            Self::DateTime { .. } => NowBrowserPickerKind::DATE_TIME,
            Self::FileOpen(_) => NowBrowserPickerKind::FILE_OPEN,
            Self::FolderOpen(_) => NowBrowserPickerKind::FOLDER_OPEN,
            Self::FileSave(_) => NowBrowserPickerKind::FILE_SAVE,
            Self::Eyedropper => NowBrowserPickerKind::EYEDROPPER,
            Self::Contacts { .. } => NowBrowserPickerKind::CONTACTS,
            Self::Other { kind, .. } => *kind,
        }
    }

    fn size(&self) -> usize {
        match self {
            Self::Color { suggested, .. } => 4usize
                .saturating_add(count_size(suggested.len()))
                .saturating_add(suggested.len().saturating_mul(4)),
            Self::DateTime {
                value, min, max, step, ..
            } => 1usize
                .saturating_add(str_size(value))
                .saturating_add(str_size(min))
                .saturating_add(str_size(max))
                .saturating_add(str_size(step)),
            Self::FileOpen(req) | Self::FolderOpen(req) | Self::FileSave(req) => req.size(),
            Self::Eyedropper => 0,
            Self::Contacts { .. } => 2,
            Self::Other { payload, .. } => payload.len(),
        }
    }

    fn encode(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        match self {
            Self::Color { current, suggested } => {
                ensure_size!(ctx: "color picker", in: dst, size: 4);
                dst.write_u32(*current);
                write_count(dst, suggested.len())?;
                ensure_size!(ctx: "color picker", in: dst, size: suggested.len().saturating_mul(4));
                for &color in suggested {
                    dst.write_u32(color);
                }
                Ok(())
            }
            Self::DateTime {
                input_type,
                value,
                min,
                max,
                step,
            } => {
                ensure_size!(ctx: "date/time picker", in: dst, size: 1);
                dst.write_u8(input_type.0);
                write_str(dst, value)?;
                write_str(dst, min)?;
                write_str(dst, max)?;
                write_str(dst, step)
            }
            Self::FileOpen(req) | Self::FolderOpen(req) | Self::FileSave(req) => req.encode(dst),
            Self::Eyedropper => Ok(()),
            Self::Contacts { properties, flags } => {
                ensure_size!(ctx: "contacts picker", in: dst, size: 2);
                dst.write_u8(properties.bits());
                dst.write_u8(flags.bits());
                Ok(())
            }
            Self::Other { payload, .. } => {
                ensure_size!(ctx: "picker payload", in: dst, size: payload.len());
                dst.write_slice(payload);
                Ok(())
            }
        }
    }

    fn decode(kind: NowBrowserPickerKind, bytes: &[u8]) -> DecodeResult<Self> {
        let mut src = ReadCursor::new(bytes);
        match kind {
            NowBrowserPickerKind::COLOR => {
                ensure_size!(ctx: "color picker", in: src, size: 4);
                let current = src.read_u32();
                let count = read_count(&mut src)?;
                ensure_size!(ctx: "color picker", in: src, size: count.saturating_mul(4));
                let mut suggested = Vec::with_capacity(count);
                for _ in 0..count {
                    suggested.push(src.read_u32());
                }
                Ok(Self::Color { current, suggested })
            }
            NowBrowserPickerKind::DATE_TIME => {
                ensure_size!(ctx: "date/time picker", in: src, size: 1);
                let input_type = NowBrowserDateTimeKind(src.read_u8());
                Ok(Self::DateTime {
                    input_type,
                    value: read_str(&mut src)?,
                    min: read_str(&mut src)?,
                    max: read_str(&mut src)?,
                    step: read_str(&mut src)?,
                })
            }
            NowBrowserPickerKind::FILE_OPEN => Ok(Self::FileOpen(NowBrowserFileRequest::decode(&mut src)?)),
            NowBrowserPickerKind::FOLDER_OPEN => Ok(Self::FolderOpen(NowBrowserFileRequest::decode(&mut src)?)),
            NowBrowserPickerKind::FILE_SAVE => Ok(Self::FileSave(NowBrowserFileRequest::decode(&mut src)?)),
            NowBrowserPickerKind::EYEDROPPER => Ok(Self::Eyedropper),
            NowBrowserPickerKind::CONTACTS => {
                ensure_size!(ctx: "contacts picker", in: src, size: 2);
                Ok(Self::Contacts {
                    properties: NowBrowserContactProperties::from_bits_retain(src.read_u8()),
                    flags: NowBrowserContactFlags::from_bits_retain(src.read_u8()),
                })
            }
            other => Ok(Self::Other {
                kind: other,
                payload: bytes.to_vec(),
            }),
        }
    }
}

/// Asks the client to open a native picker control.
///
/// NOW-BROWSER: NOW_BROWSER_PICKER_REQ_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserPickerReqMsg {
    pub picker_id: u32,
    pub context: NowBrowserContext,
    pub anchor: NowBrowserRect,
    pub origin: NowBrowserOrigin,
    pub payload: NowBrowserPickerReqPayload,
}

impl NowBrowserPickerReqMsg {
    const FIXED_PART_SIZE: usize = 4 + NowBrowserContext::SIZE + 1 + NowBrowserRect::SIZE;

    pub fn new(
        picker_id: u32,
        context: NowBrowserContext,
        anchor: NowBrowserRect,
        origin: NowBrowserOrigin,
        payload: NowBrowserPickerReqPayload,
    ) -> Self {
        Self {
            picker_id,
            context,
            anchor,
            origin,
            payload,
        }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_PICKER_REQ_MSG", in: src, size: Self::FIXED_PART_SIZE);
        let picker_id = src.read_u32();
        let context = NowBrowserContext::decode(src)?;
        let kind = NowBrowserPickerKind(src.read_u8());
        let anchor = NowBrowserRect::decode(src)?;
        let origin = NowBrowserOrigin::decode(src)?;
        let raw_payload = read_payload(src)?;
        let payload = NowBrowserPickerReqPayload::decode(kind, raw_payload)?;
        Ok(Self {
            picker_id,
            context,
            anchor,
            origin,
            payload,
        })
    }
}

impl Body for NowBrowserPickerReqMsg {
    const NAME: &'static str = "NOW_BROWSER_PICKER_REQ_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::PICKER;
    const KIND: u8 = NowBrowserPickerMsgKind::REQ;

    fn body_size(&self) -> usize {
        Self::FIXED_PART_SIZE
            .saturating_add(self.origin.size())
            .saturating_add(payload_size(self.payload.size()))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::FIXED_PART_SIZE);
        dst.write_u32(self.picker_id);
        self.context.encode(dst)?;
        dst.write_u8(self.payload.kind().0);
        self.anchor.encode(dst)?;
        self.origin.encode(dst)?;
        write_payload_len(dst, self.payload.size())?;
        self.payload.encode(dst)
    }
}

impl_encode_via_body!(NowBrowserPickerReqMsg);

/// Decoded answer payload of a [`NowBrowserPickerRspMsg`].
#[derive(Debug, Clone, PartialEq, Eq)]
pub enum NowBrowserPickerAnswer {
    Empty,
    /// `0xRRGGBBAA` color for Color or Eyedropper pickers.
    Color(u32),
    DateTime(String),
    Files(Vec<NowBrowserPickedFile>),
    Contacts(Vec<NowBrowserContact>),
    Raw(Vec<u8>),
}

impl NowBrowserPickerAnswer {
    fn encoded_bytes(&self) -> EncodeResult<Vec<u8>> {
        match self {
            Self::Empty => Ok(Vec::new()),
            Self::Color(color) => Ok(color.to_le_bytes().to_vec()),
            Self::DateTime(value) => {
                let mut out = alloc_payload_buf(str_size(value))?;
                let mut cursor = WriteCursor::new(&mut out);
                write_str(&mut cursor, value)?;
                Ok(out)
            }
            Self::Files(files) => {
                let len = count_size(files.len()).saturating_add(
                    files
                        .iter()
                        .fold(0usize, |acc, f| acc.saturating_add(record_size(f.encoded_size()))),
                );
                let mut out = alloc_payload_buf(len)?;
                let mut cursor = WriteCursor::new(&mut out);
                write_count(&mut cursor, files.len())?;
                for file in files {
                    write_record(&mut cursor, file.encoded_size(), |dst| file.encode(dst))?;
                }
                Ok(out)
            }
            Self::Contacts(contacts) => {
                let len = count_size(contacts.len()).saturating_add(
                    contacts
                        .iter()
                        .fold(0usize, |acc, c| acc.saturating_add(record_size(c.size()))),
                );
                let mut out = alloc_payload_buf(len)?;
                let mut cursor = WriteCursor::new(&mut out);
                write_count(&mut cursor, contacts.len())?;
                for contact in contacts {
                    write_record(&mut cursor, contact.size(), |dst| contact.encode(dst))?;
                }
                Ok(out)
            }
            Self::Raw(bytes) => Ok(bytes.clone()),
        }
    }

    fn decode(kind: NowBrowserPickerKind, decision: NowBrowserDecision, bytes: &[u8]) -> DecodeResult<Self> {
        if decision != NowBrowserDecision::Allow {
            return Ok(Self::Empty);
        }
        let mut src = ReadCursor::new(bytes);
        match kind {
            NowBrowserPickerKind::COLOR | NowBrowserPickerKind::EYEDROPPER => {
                ensure_size!(ctx: "color answer", in: src, size: 4);
                Ok(Self::Color(src.read_u32()))
            }
            NowBrowserPickerKind::DATE_TIME => Ok(Self::DateTime(read_str(&mut src)?)),
            NowBrowserPickerKind::FILE_OPEN | NowBrowserPickerKind::FOLDER_OPEN | NowBrowserPickerKind::FILE_SAVE => {
                let count = read_count(&mut src)?;
                let mut files = Vec::new();
                for _ in 0..count {
                    files.push(read_record(&mut src, NowBrowserPickedFile::decode)?);
                }
                Ok(Self::Files(files))
            }
            NowBrowserPickerKind::CONTACTS => {
                let count = read_count(&mut src)?;
                let mut contacts = Vec::new();
                for _ in 0..count {
                    contacts.push(read_record(&mut src, NowBrowserContact::decode)?);
                }
                Ok(Self::Contacts(contacts))
            }
            _ => Ok(Self::Raw(bytes.to_vec())),
        }
    }
}

/// Answer to a [`NowBrowserPickerReqMsg`].
///
/// NOW-BROWSER: NOW_BROWSER_PICKER_RSP_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserPickerRspMsg {
    picker_id: u32,
    status: NowStatus<'static>,
    decision: NowBrowserDecision,
    payload: Vec<u8>,
}

impl NowBrowserPickerRspMsg {
    pub fn new(picker_id: u32, decision: NowBrowserDecision, answer: &NowBrowserPickerAnswer) -> EncodeResult<Self> {
        let payload = if decision == NowBrowserDecision::Allow {
            answer.encoded_bytes()?
        } else {
            Vec::new()
        };
        Ok(Self {
            picker_id,
            status: NowStatus::new_success(),
            decision,
            payload,
        })
    }

    pub fn from_error(picker_id: u32, error: impl Into<NowStatusError>) -> Self {
        Self {
            picker_id,
            status: NowStatus::new_error(error),
            decision: NowBrowserDecision::Dismiss,
            payload: Vec::new(),
        }
    }

    pub fn picker_id(&self) -> u32 {
        self.picker_id
    }

    pub fn to_result(&self) -> Result<(), NowStatusError> {
        self.status.to_result()
    }

    pub fn decision(&self) -> NowBrowserDecision {
        self.decision
    }

    pub fn raw_payload(&self) -> &[u8] {
        &self.payload
    }

    pub fn answer(&self, kind: NowBrowserPickerKind) -> DecodeResult<NowBrowserPickerAnswer> {
        if self.status.to_result().is_err() {
            return Ok(NowBrowserPickerAnswer::Empty);
        }
        NowBrowserPickerAnswer::decode(kind, self.decision, &self.payload)
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_PICKER_RSP_MSG", in: src, size: 4);
        let picker_id = src.read_u32();
        let status = NowStatus::decode(src)?.into_owned();
        let decision = NowBrowserDecision::decode(src)?;
        let payload = read_payload(src)?.to_vec();
        Ok(Self {
            picker_id,
            status,
            decision,
            payload,
        })
    }
}

impl Body for NowBrowserPickerRspMsg {
    const NAME: &'static str = "NOW_BROWSER_PICKER_RSP_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::PICKER;
    const KIND: u8 = NowBrowserPickerMsgKind::RSP;

    fn body_size(&self) -> usize {
        4usize
            .saturating_add(self.status.size())
            .saturating_add(1)
            .saturating_add(payload_size(self.payload.len()))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: 4);
        dst.write_u32(self.picker_id);
        self.status.encode(dst)?;
        ensure_size!(ctx: Self::NAME, in: dst, size: 1);
        dst.write_u8(self.decision.to_u8());
        write_payload_len(dst, self.payload.len())?;
        ensure_size!(ctx: Self::NAME, in: dst, size: self.payload.len());
        dst.write_slice(&self.payload);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserPickerRspMsg);

/// Withdraws an outstanding picker request.
///
/// NOW-BROWSER: NOW_BROWSER_PICKER_CANCEL_MSG
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserPickerCancelMsg {
    pub picker_id: u32,
    pub reason: NowBrowserCancelReason,
}

impl NowBrowserPickerCancelMsg {
    const SIZE: usize = 5;

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_PICKER_CANCEL_MSG", in: src, size: Self::SIZE);
        Ok(Self {
            picker_id: src.read_u32(),
            reason: NowBrowserCancelReason(src.read_u8()),
        })
    }
}

impl Body for NowBrowserPickerCancelMsg {
    const NAME: &'static str = "NOW_BROWSER_PICKER_CANCEL_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::PICKER;
    const KIND: u8 = NowBrowserPickerMsgKind::CANCEL;

    fn body_size(&self) -> usize {
        Self::SIZE
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::SIZE);
        dst.write_u32(self.picker_id);
        dst.write_u8(self.reason.0);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserPickerCancelMsg);

/// Carries overflow entries of a file picker answer before [`NowBrowserPickerRspMsg`].
///
/// NOW-BROWSER: NOW_BROWSER_PICKER_FILES_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserPickerFilesMsg {
    pub picker_id: u32,
    pub files: Vec<NowBrowserPickedFile>,
}

impl NowBrowserPickerFilesMsg {
    pub fn new(picker_id: u32, files: Vec<NowBrowserPickedFile>) -> Self {
        Self { picker_id, files }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_PICKER_FILES_MSG", in: src, size: 4);
        let picker_id = src.read_u32();
        let count = read_count(src)?;
        let mut files = Vec::new();
        for _ in 0..count {
            files.push(read_record(src, NowBrowserPickedFile::decode)?);
        }
        Ok(Self { picker_id, files })
    }
}

impl Body for NowBrowserPickerFilesMsg {
    const NAME: &'static str = "NOW_BROWSER_PICKER_FILES_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::PICKER;
    const KIND: u8 = NowBrowserPickerMsgKind::FILES;

    fn body_size(&self) -> usize {
        4usize.saturating_add(count_size(self.files.len())).saturating_add(
            self.files
                .iter()
                .fold(0usize, |acc, f| acc.saturating_add(record_size(f.encoded_size()))),
        )
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: 4);
        dst.write_u32(self.picker_id);
        write_count(dst, self.files.len())?;
        for file in &self.files {
            write_record(dst, file.encoded_size(), |dst| file.encode(dst))?;
        }
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserPickerFilesMsg);

/// Message types of the picker class.
pub struct NowBrowserPickerMsgKind;

impl NowBrowserPickerMsgKind {
    pub const REQ: u8 = 0x01;
    pub const RSP: u8 = 0x02;
    pub const CANCEL: u8 = 0x03;
    pub const FILES: u8 = 0x04;
}
