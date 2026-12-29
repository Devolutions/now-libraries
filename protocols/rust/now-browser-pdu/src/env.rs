//! Environment class messages: client appearance, languages, power, network, idle, screens and sensors.

use alloc::string::String;
use alloc::vec::Vec;

use bitflags::bitflags;
use ironrdp_core::{ensure_size, invalid_field_err, DecodeResult, EncodeResult, ReadCursor, WriteCursor};
use now_proto_pdu::NowMessageClass;

use crate::wire::{
    alloc_payload_buf, count_size, impl_encode_via_body, payload_size, read_count, read_payload, read_record, read_str,
    record_size, str_size, write_count, write_payload_len, write_record, write_str, Body,
};
use crate::{NowBrowserMessageClass, NowBrowserRect};

/// Message types of the environment class.
pub struct NowBrowserEnvMsgKind;

impl NowBrowserEnvMsgKind {
    pub const UPDATE: u8 = 0x01;
    pub const SENSOR_START: u8 = 0x02;
    pub const SENSOR_STOP: u8 = 0x03;
    pub const SENSOR_DATA: u8 = 0x04;
}

bitflags! {
    /// Environment class capabilities.
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
    pub struct NowBrowserEnvCaps: u32 {
        const APPEARANCE = 0x0000_0001;
        const LANGUAGES = 0x0000_0002;
        const POWER = 0x0000_0004;
        const NETWORK = 0x0000_0008;
        const IDLE = 0x0000_0010;
        const SCREENS = 0x0000_0020;
        const SENSORS = 0x0000_0040;
    }
}

/// Identifier of an environment property in [`NowBrowserEnvUpdateMsg`].
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserEnvPropertyId(pub u16);

impl NowBrowserEnvPropertyId {
    pub const COLOR_SCHEME: Self = Self(0x0001);
    pub const CONTRAST: Self = Self(0x0002);
    pub const REDUCED_MOTION: Self = Self(0x0003);
    pub const REDUCED_TRANSPARENCY: Self = Self(0x0004);
    pub const ACCENT_COLOR: Self = Self(0x0005);
    pub const TEXT_SCALE: Self = Self(0x0006);
    pub const CONTENT_LANGUAGES: Self = Self(0x0007);
    pub const BATTERY: Self = Self(0x0008);
    pub const NETWORK: Self = Self(0x0009);
    pub const IDLE: Self = Self(0x000A);
    pub const SCREENS: Self = Self(0x000B);
}

/// Preferred color scheme (`0x0001`).
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserColorScheme(pub u8);

impl NowBrowserColorScheme {
    pub const LIGHT: Self = Self(0);
    pub const DARK: Self = Self(1);
}

/// Preferred contrast (`0x0002`).
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserContrast(pub u8);

impl NowBrowserContrast {
    pub const NO_PREFERENCE: Self = Self(0);
    pub const MORE: Self = Self(1);
    pub const LESS: Self = Self(2);
    pub const FORCED_COLORS: Self = Self(3);
}

/// One environment property: identifier plus length-prefixed value so unknown properties can be skipped.
///
/// NOW-BROWSER: NOW_BROWSER_ENV_PROPERTY
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserEnvProperty {
    pub id: NowBrowserEnvPropertyId,
    pub value: Vec<u8>,
}

impl NowBrowserEnvProperty {
    pub fn new(id: NowBrowserEnvPropertyId, value: Vec<u8>) -> Self {
        Self { id, value }
    }

    pub fn color_scheme(scheme: NowBrowserColorScheme) -> Self {
        Self::new(NowBrowserEnvPropertyId::COLOR_SCHEME, alloc::vec![scheme.0])
    }

    pub fn contrast(contrast: NowBrowserContrast) -> Self {
        Self::new(NowBrowserEnvPropertyId::CONTRAST, alloc::vec![contrast.0])
    }

    pub fn reduced_motion(reduce: bool) -> Self {
        Self::new(NowBrowserEnvPropertyId::REDUCED_MOTION, alloc::vec![u8::from(reduce)])
    }

    pub fn reduced_transparency(reduce: bool) -> Self {
        Self::new(
            NowBrowserEnvPropertyId::REDUCED_TRANSPARENCY,
            alloc::vec![u8::from(reduce)],
        )
    }

    pub fn accent_color(rgba: u32) -> Self {
        Self::new(NowBrowserEnvPropertyId::ACCENT_COLOR, rgba.to_le_bytes().to_vec())
    }

    pub fn text_scale(percent: u32) -> Self {
        Self::new(NowBrowserEnvPropertyId::TEXT_SCALE, percent.to_le_bytes().to_vec())
    }

    pub fn content_languages(languages: &str) -> EncodeResult<Self> {
        let mut buf = alloc_payload_buf(str_size(languages))?;
        write_str(&mut WriteCursor::new(&mut buf), languages)?;
        Ok(Self::new(NowBrowserEnvPropertyId::CONTENT_LANGUAGES, buf))
    }

    pub fn battery(info: &NowBrowserBatteryInfo) -> Self {
        let mut buf = alloc::vec![0u8; NowBrowserBatteryInfo::SIZE];
        let mut cursor = WriteCursor::new(&mut buf);
        cursor.write_u8(u8::from(info.charging));
        cursor.write_u8(info.level_percent);
        cursor.write_u32(info.charging_time_secs);
        cursor.write_u32(info.discharging_time_secs);
        Self::new(NowBrowserEnvPropertyId::BATTERY, buf)
    }

    pub fn network(info: &NowBrowserNetworkInfo) -> Self {
        let mut buf = alloc::vec![0u8; NowBrowserNetworkInfo::SIZE];
        let mut cursor = WriteCursor::new(&mut buf);
        cursor.write_u8(u8::from(info.online));
        cursor.write_u8(info.connection_type.0);
        cursor.write_u8(info.effective_type.0);
        cursor.write_u8(u8::from(info.save_data));
        cursor.write_u32(info.downlink_kbps);
        cursor.write_u32(info.rtt_ms);
        Self::new(NowBrowserEnvPropertyId::NETWORK, buf)
    }

    pub fn idle(info: NowBrowserIdleInfo) -> Self {
        Self::new(
            NowBrowserEnvPropertyId::IDLE,
            alloc::vec![u8::from(info.user_idle), u8::from(info.screen_locked)],
        )
    }

    pub fn screens(screens: &[NowBrowserScreenInfo]) -> EncodeResult<Self> {
        let size = count_size(screens.len()).saturating_add(
            screens
                .iter()
                .fold(0usize, |acc, s| acc.saturating_add(record_size(s.size()))),
        );
        let mut buf = alloc_payload_buf(size)?;
        let mut cursor = WriteCursor::new(&mut buf);
        write_count(&mut cursor, screens.len())?;
        for screen in screens {
            write_record(&mut cursor, screen.size(), |dst| screen.encode(dst))?;
        }
        Ok(Self::new(NowBrowserEnvPropertyId::SCREENS, buf))
    }

    pub fn as_color_scheme(&self) -> Option<NowBrowserColorScheme> {
        (self.id == NowBrowserEnvPropertyId::COLOR_SCHEME)
            .then(|| self.value.first().copied().map(NowBrowserColorScheme))
            .flatten()
    }

    pub fn as_contrast(&self) -> Option<NowBrowserContrast> {
        (self.id == NowBrowserEnvPropertyId::CONTRAST)
            .then(|| self.value.first().copied().map(NowBrowserContrast))
            .flatten()
    }

    pub fn as_reduced_motion(&self) -> Option<bool> {
        (self.id == NowBrowserEnvPropertyId::REDUCED_MOTION)
            .then(|| self.value.first().map(|&v| v != 0))
            .flatten()
    }

    pub fn as_reduced_transparency(&self) -> Option<bool> {
        (self.id == NowBrowserEnvPropertyId::REDUCED_TRANSPARENCY)
            .then(|| self.value.first().map(|&v| v != 0))
            .flatten()
    }

    pub fn as_accent_color(&self) -> Option<u32> {
        (self.id == NowBrowserEnvPropertyId::ACCENT_COLOR)
            .then(|| {
                self.value
                    .get(..4)
                    .map(|b| u32::from_le_bytes([b[0], b[1], b[2], b[3]]))
            })
            .flatten()
    }

    pub fn as_text_scale(&self) -> Option<u32> {
        (self.id == NowBrowserEnvPropertyId::TEXT_SCALE)
            .then(|| {
                self.value
                    .get(..4)
                    .map(|b| u32::from_le_bytes([b[0], b[1], b[2], b[3]]))
            })
            .flatten()
    }

    pub fn as_content_languages(&self) -> Option<DecodeResult<String>> {
        (self.id == NowBrowserEnvPropertyId::CONTENT_LANGUAGES).then(|| read_str(&mut ReadCursor::new(&self.value)))
    }

    pub fn as_battery(&self) -> Option<DecodeResult<NowBrowserBatteryInfo>> {
        (self.id == NowBrowserEnvPropertyId::BATTERY)
            .then(|| NowBrowserBatteryInfo::decode(&mut ReadCursor::new(&self.value)))
    }

    pub fn as_network(&self) -> Option<DecodeResult<NowBrowserNetworkInfo>> {
        (self.id == NowBrowserEnvPropertyId::NETWORK)
            .then(|| NowBrowserNetworkInfo::decode(&mut ReadCursor::new(&self.value)))
    }

    pub fn as_idle(&self) -> Option<DecodeResult<NowBrowserIdleInfo>> {
        (self.id == NowBrowserEnvPropertyId::IDLE)
            .then(|| NowBrowserIdleInfo::decode(&mut ReadCursor::new(&self.value)))
    }

    pub fn as_screens(&self) -> Option<DecodeResult<Vec<NowBrowserScreenInfo>>> {
        (self.id == NowBrowserEnvPropertyId::SCREENS).then(|| {
            let mut src = ReadCursor::new(&self.value);
            let count = read_count(&mut src)?;
            let mut screens = Vec::new();
            for _ in 0..count {
                screens.push(read_record(&mut src, NowBrowserScreenInfo::decode)?);
            }
            Ok(screens)
        })
    }

    fn size(&self) -> usize {
        2usize.saturating_add(payload_size(self.value.len()))
    }

    fn encode(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: "NOW_BROWSER_ENV_PROPERTY", in: dst, size: 2);
        dst.write_u16(self.id.0);
        write_payload_len(dst, self.value.len())?;
        ensure_size!(ctx: "NOW_BROWSER_ENV_PROPERTY", in: dst, size: self.value.len());
        dst.write_slice(&self.value);
        Ok(())
    }

    fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_ENV_PROPERTY", in: src, size: 2);
        let id = NowBrowserEnvPropertyId(src.read_u16());
        let value = read_payload(src)?.to_vec();
        Ok(Self { id, value })
    }
}

/// Battery status reported by `NOW_BROWSER_ENV_UPDATE_MSG` property `0x0008`.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserBatteryInfo {
    pub charging: bool,
    pub level_percent: u8,
    /// Seconds until full, or `UNKNOWN_TIME` (`0xFFFF_FFFF`).
    pub charging_time_secs: u32,
    /// Seconds until empty, or `UNKNOWN_TIME` (`0xFFFF_FFFF`).
    pub discharging_time_secs: u32,
}

impl NowBrowserBatteryInfo {
    pub const UNKNOWN_TIME: u32 = u32::MAX;
    const SIZE: usize = 10;

    fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "battery info", in: src, size: Self::SIZE);
        Ok(Self {
            charging: src.read_u8() != 0,
            level_percent: src.read_u8(),
            charging_time_secs: src.read_u32(),
            discharging_time_secs: src.read_u32(),
        })
    }
}

/// Network connection type for [`NowBrowserNetworkInfo`].
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserNetworkType(pub u8);

impl NowBrowserNetworkType {
    pub const UNKNOWN: Self = Self(0);
    pub const ETHERNET: Self = Self(1);
    pub const WIFI: Self = Self(2);
    pub const CELLULAR: Self = Self(3);
    pub const NONE: Self = Self(4);
}

/// Effective connection type for [`NowBrowserNetworkInfo`].
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserEffectiveConnectionType(pub u8);

impl NowBrowserEffectiveConnectionType {
    pub const SLOW_2G: Self = Self(0);
    pub const TWO_G: Self = Self(1);
    pub const THREE_G: Self = Self(2);
    pub const FOUR_G: Self = Self(3);
}

/// Network information reported by `NOW_BROWSER_ENV_UPDATE_MSG` property `0x0009`.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserNetworkInfo {
    pub online: bool,
    pub connection_type: NowBrowserNetworkType,
    pub effective_type: NowBrowserEffectiveConnectionType,
    pub save_data: bool,
    pub downlink_kbps: u32,
    pub rtt_ms: u32,
}

impl NowBrowserNetworkInfo {
    const SIZE: usize = 12;

    fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "network info", in: src, size: Self::SIZE);
        Ok(Self {
            online: src.read_u8() != 0,
            connection_type: NowBrowserNetworkType(src.read_u8()),
            effective_type: NowBrowserEffectiveConnectionType(src.read_u8()),
            save_data: src.read_u8() != 0,
            downlink_kbps: src.read_u32(),
            rtt_ms: src.read_u32(),
        })
    }
}

/// Idle and lock state reported by `NOW_BROWSER_ENV_UPDATE_MSG` property `0x000A`.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserIdleInfo {
    pub user_idle: bool,
    pub screen_locked: bool,
}

impl NowBrowserIdleInfo {
    const SIZE: usize = 2;

    fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "idle info", in: src, size: Self::SIZE);
        Ok(Self {
            user_idle: src.read_u8() != 0,
            screen_locked: src.read_u8() != 0,
        })
    }
}

bitflags! {
    /// Flags of [`NowBrowserScreenInfo`].
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default)]
    pub struct NowBrowserScreenFlags: u8 {
        const PRIMARY = 0x01;
        const INTERNAL = 0x02;
        const HOLDS_WINDOW = 0x04;
    }
}

/// One display entry reported by `NOW_BROWSER_ENV_UPDATE_MSG` property `0x000B`.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserScreenInfo {
    pub bounds: NowBrowserRect,
    pub work_area: NowBrowserRect,
    /// Scale factor in percent (100 = 1x).
    pub scale_percent: u32,
    pub flags: NowBrowserScreenFlags,
    pub label: String,
}

impl NowBrowserScreenInfo {
    const FIXED_PART_SIZE: usize = NowBrowserRect::SIZE * 2 + 5;

    fn size(&self) -> usize {
        Self::FIXED_PART_SIZE.saturating_add(str_size(&self.label))
    }

    fn encode(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: "screen info", in: dst, size: Self::FIXED_PART_SIZE);
        self.bounds.encode(dst)?;
        self.work_area.encode(dst)?;
        dst.write_u32(self.scale_percent);
        dst.write_u8(self.flags.bits());
        write_str(dst, &self.label)
    }

    fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "screen info", in: src, size: Self::FIXED_PART_SIZE);
        Ok(Self {
            bounds: NowBrowserRect::decode(src)?,
            work_area: NowBrowserRect::decode(src)?,
            scale_percent: src.read_u32(),
            flags: NowBrowserScreenFlags::from_bits_retain(src.read_u8()),
            label: read_str(src)?,
        })
    }
}

/// Reports client environment properties to the server.
///
/// NOW-BROWSER: NOW_BROWSER_ENV_UPDATE_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserEnvUpdateMsg {
    pub properties: Vec<NowBrowserEnvProperty>,
}

impl NowBrowserEnvUpdateMsg {
    pub fn new(properties: Vec<NowBrowserEnvProperty>) -> Self {
        Self { properties }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        let count = read_count(src)?;
        let mut properties = Vec::new();
        for _ in 0..count {
            properties.push(NowBrowserEnvProperty::decode(src)?);
        }
        Ok(Self { properties })
    }
}

impl Body for NowBrowserEnvUpdateMsg {
    const NAME: &'static str = "NOW_BROWSER_ENV_UPDATE_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::ENV;
    const KIND: u8 = NowBrowserEnvMsgKind::UPDATE;

    fn body_size(&self) -> usize {
        self.properties
            .iter()
            .fold(count_size(self.properties.len()), |size, property| {
                size.saturating_add(property.size())
            })
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        write_count(dst, self.properties.len())?;
        for property in &self.properties {
            property.encode(dst)?;
        }
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserEnvUpdateMsg);

/// Kind of hardware sensor.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserSensorKind(pub u8);

impl NowBrowserSensorKind {
    pub const ACCELEROMETER: Self = Self(0x01);
    pub const LINEAR_ACCELERATION: Self = Self(0x02);
    pub const GRAVITY: Self = Self(0x03);
    pub const GYROSCOPE: Self = Self(0x04);
    pub const MAGNETOMETER: Self = Self(0x05);
    pub const ABSOLUTE_ORIENTATION: Self = Self(0x06);
    pub const RELATIVE_ORIENTATION: Self = Self(0x07);
    pub const AMBIENT_LIGHT: Self = Self(0x08);
}

/// Asks the client to begin reporting readings for a sensor.
///
/// NOW-BROWSER: NOW_BROWSER_SENSOR_START_MSG
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserSensorStartMsg {
    pub sensor: NowBrowserSensorKind,
    /// Readings per second, at most 60.
    pub frequency: u32,
}

impl NowBrowserSensorStartMsg {
    const SIZE: usize = 5;
    pub const MAX_FREQUENCY: u32 = 60;

    pub fn new(sensor: NowBrowserSensorKind, frequency: u32) -> Self {
        Self { sensor, frequency }
    }

    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_SENSOR_START_MSG", in: src, size: Self::SIZE);
        let sensor = NowBrowserSensorKind(src.read_u8());
        let frequency = src.read_u32();
        if frequency > Self::MAX_FREQUENCY {
            return Err(invalid_field_err!("frequency", "sensor frequency exceeds 60 Hz"));
        }
        Ok(Self { sensor, frequency })
    }
}

impl Body for NowBrowserSensorStartMsg {
    const NAME: &'static str = "NOW_BROWSER_SENSOR_START_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::ENV;
    const KIND: u8 = NowBrowserEnvMsgKind::SENSOR_START;

    fn body_size(&self) -> usize {
        Self::SIZE
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        if self.frequency > Self::MAX_FREQUENCY {
            return Err(invalid_field_err!("frequency", "sensor frequency exceeds 60 Hz"));
        }
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::SIZE);
        dst.write_u8(self.sensor.0);
        dst.write_u32(self.frequency);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserSensorStartMsg);

/// Asks the client to stop reporting a sensor.
///
/// NOW-BROWSER: NOW_BROWSER_SENSOR_STOP_MSG
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct NowBrowserSensorStopMsg {
    pub sensor: NowBrowserSensorKind,
}

impl NowBrowserSensorStopMsg {
    pub(crate) fn decode_body(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_SENSOR_STOP_MSG", in: src, size: 1);
        Ok(Self {
            sensor: NowBrowserSensorKind(src.read_u8()),
        })
    }
}

impl Body for NowBrowserSensorStopMsg {
    const NAME: &'static str = "NOW_BROWSER_SENSOR_STOP_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::ENV;
    const KIND: u8 = NowBrowserEnvMsgKind::SENSOR_STOP;

    fn body_size(&self) -> usize {
        1
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: 1);
        dst.write_u8(self.sensor.0);
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserSensorStopMsg);

/// A finite IEEE 754 binary64 number. NaN and infinities are never sent.
///
/// NOW-BROWSER: NOW_BROWSER_F64
#[derive(Debug, Clone, Copy)]
pub struct NowBrowserF64(f64);

impl NowBrowserF64 {
    pub fn new(value: f64) -> Option<Self> {
        value.is_finite().then_some(Self(value))
    }

    pub fn value(self) -> f64 {
        self.0
    }

    pub(crate) fn encode(self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: "NOW_BROWSER_F64", in: dst, size: 8);
        dst.write_u64(self.0.to_bits());
        Ok(())
    }

    pub(crate) fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_F64", in: src, size: 8);
        let value = f64::from_bits(src.read_u64());
        Self::new(value).ok_or_else(|| invalid_field_err!("f64", "NOW_BROWSER_F64 must be finite"))
    }
}

impl PartialEq for NowBrowserF64 {
    fn eq(&self, other: &Self) -> bool {
        self.0.to_bits() == other.0.to_bits()
    }
}

impl Eq for NowBrowserF64 {}

/// Reports a sensor reading or unavailability.
///
/// NOW-BROWSER: NOW_BROWSER_SENSOR_DATA_MSG
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NowBrowserSensorDataMsg {
    pub unavailable: bool,
    pub sensor: NowBrowserSensorKind,
    /// UTC timestamp in milliseconds since Unix epoch.
    pub timestamp: u64,
    pub values: Vec<NowBrowserF64>,
}

impl NowBrowserSensorDataMsg {
    const UNAVAILABLE: u16 = 0x0001;
    const FIXED_PART_SIZE: usize = 9;

    pub fn new(sensor: NowBrowserSensorKind, timestamp: u64, values: Vec<NowBrowserF64>) -> Self {
        Self {
            unavailable: false,
            sensor,
            timestamp,
            values,
        }
    }

    pub fn unavailable(sensor: NowBrowserSensorKind, timestamp: u64) -> Self {
        Self {
            unavailable: true,
            sensor,
            timestamp,
            values: Vec::new(),
        }
    }

    pub(crate) fn decode_body(flags: u16, src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        ensure_size!(ctx: "NOW_BROWSER_SENSOR_DATA_MSG", in: src, size: Self::FIXED_PART_SIZE);
        let sensor = NowBrowserSensorKind(src.read_u8());
        let timestamp = src.read_u64();
        let count = read_count(src)?;
        ensure_size!(ctx: "NOW_BROWSER_SENSOR_DATA_MSG", in: src, size: count.saturating_mul(8));
        let mut values = Vec::with_capacity(count);
        for _ in 0..count {
            let value = f64::from_le_bytes(src.read_u64().to_le_bytes());
            let Some(finite) = NowBrowserF64::new(value) else {
                return Err(invalid_field_err!("values", "non-finite NOW_BROWSER_F64"));
            };
            values.push(finite);
        }
        Ok(Self {
            unavailable: flags & Self::UNAVAILABLE != 0,
            sensor,
            timestamp,
            values,
        })
    }
}

impl Body for NowBrowserSensorDataMsg {
    const NAME: &'static str = "NOW_BROWSER_SENSOR_DATA_MSG";
    const CLASS: NowMessageClass = NowBrowserMessageClass::ENV;
    const KIND: u8 = NowBrowserEnvMsgKind::SENSOR_DATA;

    fn flags(&self) -> u16 {
        if self.unavailable {
            Self::UNAVAILABLE
        } else {
            0
        }
    }

    fn body_size(&self) -> usize {
        Self::FIXED_PART_SIZE
            .saturating_add(count_size(self.values.len()))
            .saturating_add(self.values.len().saturating_mul(8))
    }

    fn encode_body(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        ensure_size!(ctx: Self::NAME, in: dst, size: Self::FIXED_PART_SIZE);
        dst.write_u8(self.sensor.0);
        dst.write_u64(self.timestamp);
        write_count(dst, self.values.len())?;
        ensure_size!(ctx: Self::NAME, in: dst, size: self.values.len().saturating_mul(8));
        for value in &self.values {
            dst.write_u64(value.value().to_bits());
        }
        Ok(())
    }
}

impl_encode_via_body!(NowBrowserSensorDataMsg);
