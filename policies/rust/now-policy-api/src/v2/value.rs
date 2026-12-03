//! Validated scalar values of the wire contract.
//!
//! Lengths count bytes in UTF-8, as [§values] states.
//!
//! [§values]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#values

use core::fmt;

use chrono::{DateTime, Datelike as _, Timelike as _, Utc};
use secrecy::{ExposeSecret as _, SecretString};
use serde::{Deserialize, Deserializer, Serialize};

/// Error returned when a value is outside the domain the wire contract gives it.
#[derive(Debug, Clone, PartialEq, Eq, thiserror::Error)]
#[error("invalid {type_name}: {reason}")]
pub struct ValueError {
    type_name: &'static str,
    reason: &'static str,
}

type Check = fn(&str) -> Result<(), &'static str>;

fn length_within(value: &str, min: usize, max: usize) -> Result<(), &'static str> {
    if value.len() < min {
        Err("too short")
    } else if max < value.len() {
        Err("too long")
    } else {
        Ok(())
    }
}

fn only_chars(value: &str, allowed: fn(char) -> bool) -> Result<(), &'static str> {
    if value.chars().all(allowed) {
        Ok(())
    } else {
        Err("has a character outside the allowed set")
    }
}

fn starts_with_alphanumeric(value: &str) -> Result<(), &'static str> {
    if value.starts_with(|c: char| c.is_ascii_alphanumeric()) {
        Ok(())
    } else {
        Err("does not start with an ASCII letter or digit")
    }
}

fn is_identifier_char(c: char) -> bool {
    c.is_ascii_alphanumeric() || matches!(c, '.' | '_' | ':' | '-')
}

fn is_token_char(c: char) -> bool {
    c.is_ascii_alphanumeric() || matches!(c, '.' | '_' | '~' | ':' | '-')
}

fn check_identifier(value: &str) -> Result<(), &'static str> {
    length_within(value, 1, 128)?;
    starts_with_alphanumeric(value)?;
    only_chars(value, is_identifier_char)
}

fn check_rule_id(value: &str) -> Result<(), &'static str> {
    length_within(value, 1, usize::MAX)?;
    starts_with_alphanumeric(value)?;
    only_chars(value, is_identifier_char)
}

fn check_package_id(value: &str) -> Result<(), &'static str> {
    length_within(value, 1, 256)?;
    only_chars(value, |c| {
        c.is_ascii_alphanumeric()
            || matches!(
                c,
                '.' | '_' | '+' | '@' | '/' | ':' | '[' | ']' | ',' | '#' | '$' | '%' | '{' | '}' | '-'
            )
    })
}

fn check_image_name(value: &str) -> Result<(), &'static str> {
    length_within(value, 1, 128)?;
    only_chars(value, |c| !matches!(c, '*' | '?'))
}

fn check_event_pipe(value: &str) -> Result<(), &'static str> {
    length_within(value, 1, 256)?;
    only_chars(value, |c| c.is_ascii_alphanumeric() || matches!(c, '.' | '_' | '-'))
}

fn check_bypass_token(value: &str) -> Result<(), &'static str> {
    length_within(value, 1, 2048)?;
    starts_with_alphanumeric(value)?;
    only_chars(value, is_token_char)
}

fn check_store_token(value: &str) -> Result<(), &'static str> {
    length_within(value, 1, 512)?;
    starts_with_alphanumeric(value)?;
    only_chars(value, is_token_char)
}

fn check_policy_path(value: &str) -> Result<(), &'static str> {
    length_within(value, 1, usize::MAX)?;
    // The limit counts UTF-16 code units.
    if value.encode_utf16().count() <= 32767 {
        Ok(())
    } else {
        Err("too long")
    }
}

macro_rules! bounded_string {
    ($(#[$meta:meta])* $name:ident, $min:literal, $max:literal) => {
        string_type!($(#[$meta])* $name, |value: &str| length_within(value, $min, $max));
    };
}

macro_rules! string_type {
    ($(#[$meta:meta])* $name:ident, $check:expr) => {
        $(#[$meta])*
        #[derive(Debug, Clone, PartialEq, Eq, Hash, Serialize)]
        #[serde(transparent)]
        pub struct $name(String);

        impl $name {
            /// Validates `value` and wraps it.
            pub fn parse(value: &str) -> Result<Self, ValueError> {
                Self::from_string(value.to_owned())
            }

            fn from_string(value: String) -> Result<Self, ValueError> {
                let check: Check = $check;
                check(&value).map_err(|reason| ValueError {
                    type_name: stringify!($name),
                    reason,
                })?;
                Ok(Self(value))
            }

            /// Returns the text.
            pub fn as_str(&self) -> &str {
                &self.0
            }
        }

        impl<'de> Deserialize<'de> for $name {
            fn deserialize<D: Deserializer<'de>>(deserializer: D) -> Result<Self, D::Error> {
                Self::from_string(String::deserialize(deserializer)?).map_err(serde::de::Error::custom)
            }
        }

        impl fmt::Display for $name {
            fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
                formatter.write_str(&self.0)
            }
        }

        impl AsRef<str> for $name {
            fn as_ref(&self) -> &str {
                &self.0
            }
        }
    };
}

string_type!(
    /// An identifier: an operation id or a request id ([§values]).
    ///
    /// [§values]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#values
    Identifier,
    check_identifier
);
string_type!(
    /// A rule id ([§rules]).
    ///
    /// [§rules]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.policy.md#rules
    RuleId,
    check_rule_id
);
string_type!(
    /// A `Package.Id` ([§package-request]).
    ///
    /// [§package-request]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#package-request
    PackageId,
    check_package_id
);
string_type!(
    /// An image name, which has no `*` or `?` ([§opt-ins]).
    ///
    /// [§opt-ins]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#opt-ins
    ImageName,
    check_image_name
);
string_type!(
    /// The name of an operation's event channel pipe ([§execute]).
    ///
    /// [§execute]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#execute
    EventPipe,
    check_event_pipe
);
/// A bypass token, which travels in the [`BYPASS_TOKEN_HEADER`](crate::v2::BYPASS_TOKEN_HEADER) header and never in a body ([§bypass]).
///
/// The value is a secret: `Debug` redacts it, there is no `Display`, `Serialize` or `Deserialize`, and the memory holding it is zeroed when it is dropped.
///
/// [§bypass]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#bypass
#[derive(Clone)]
pub struct BypassToken(
    // UNTESTED: the token's memory is zeroed on drop, and the type has no `Display`, `Serialize` or `Deserialize`.
    // No test checks either, and a token that outlives its use in memory or reaches a log or a body leaks an authorization to skip the policy.
    // When changing this field or the impls below, keep a zeroizing secret type and add none of those traits.
    SecretString,
);

impl BypassToken {
    /// Validates `value` and wraps it.
    ///
    /// The error never carries the value.
    pub fn parse(value: &str) -> Result<Self, ValueError> {
        check_bypass_token(value).map_err(|reason| ValueError {
            type_name: "BypassToken",
            reason,
        })?;
        Ok(Self(SecretString::from(value)))
    }

    /// Returns the token's text, to compare it or to write the header.
    ///
    /// Comparing with `==`, here or through [`PartialEq`], takes time that depends on where the texts first differ.
    pub fn expose(&self) -> &str {
        self.0.expose_secret()
    }
}

impl PartialEq for BypassToken {
    fn eq(&self, other: &Self) -> bool {
        self.expose() == other.expose()
    }
}

impl Eq for BypassToken {}

impl fmt::Debug for BypassToken {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        formatter.write_str("BypassToken(<redacted>)")
    }
}

string_type!(
    /// A store token, which a client only compares and sends back ([§management-state]).
    ///
    /// [§management-state]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#management-state
    StoreToken,
    check_store_token
);
string_type!(
    /// The path of the policy file ([§management-state]).
    ///
    /// [§management-state]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#management-state
    PolicyPath,
    check_policy_path
);

bounded_string!(
    /// A `Source.Name` ([§package-request]).
    ///
    /// [§package-request]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#package-request
    SourceName,
    1,
    128
);
bounded_string!(
    /// A `Package.Version` ([§package-request]).
    ///
    /// [§package-request]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#package-request
    PackageVersion,
    1,
    128
);
bounded_string!(
    /// The broker's version ([§capabilities]).
    ///
    /// [§capabilities]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#capabilities
    ServerVersion,
    1,
    128
);
bounded_string!(
    /// A custom install location ([§opt-ins]).
    ///
    /// [§opt-ins]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#opt-ins
    InstallPath,
    1,
    2048
);
bounded_string!(
    /// A custom parameter ([§opt-ins]).
    ///
    /// [§opt-ins]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#opt-ins
    CustomParameter,
    1,
    512
);
bounded_string!(
    /// Installer arguments ([§opt-ins]).
    ///
    /// [§opt-ins]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#opt-ins
    InstallerArgumentsText,
    1,
    2048
);
bounded_string!(
    /// A `Pre` or `Post` command ([§opt-ins]).
    ///
    /// [§opt-ins]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#opt-ins
    CommandText,
    1,
    2048
);
bounded_string!(
    /// A message, which carries no meaning a client may depend on ([§errors]).
    ///
    /// [§errors]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#errors
    Message,
    0,
    2048
);

macro_rules! bounded_int {
    ($(#[$meta:meta])* $name:ident) => {
        $(#[$meta])*
        #[derive(Debug, Clone, Copy, PartialEq, Eq, PartialOrd, Ord, Hash, Serialize)]
        #[serde(transparent)]
        pub struct $name(u32);

        impl $name {
            /// Validates that `value` is from 1 to 2147483647.
            pub fn new(value: u32) -> Result<Self, ValueError> {
                if (1..=i32::MAX.unsigned_abs()).contains(&value) {
                    Ok(Self(value))
                } else {
                    Err(ValueError {
                        type_name: stringify!($name),
                        reason: "outside 1 to 2147483647",
                    })
                }
            }

            /// Returns the number.
            pub fn get(self) -> u32 {
                self.0
            }
        }

        impl<'de> Deserialize<'de> for $name {
            fn deserialize<D: Deserializer<'de>>(deserializer: D) -> Result<Self, D::Error> {
                let value = u64::deserialize(deserializer)?;
                u32::try_from(value)
                    .map_err(|_| ValueError {
                        type_name: stringify!($name),
                        reason: "outside 1 to 2147483647",
                    })
                    .and_then(Self::new)
                    .map_err(serde::de::Error::custom)
            }
        }
    };
}

bounded_int!(
    /// A policy revision ([§metadata]).
    ///
    /// [§metadata]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.policy.md#metadata
    Revision
);
bounded_int!(
    /// The time after which the broker stops a process of an operation ([§capabilities]).
    ///
    /// [§capabilities]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.wire.md#capabilities
    OperationTimeoutSeconds
);

/// A timestamp of [§timestamps], which keeps the text it was read from.
///
/// Equality and hashing compare instants at nanosecond precision, as [§timestamps] has timestamps compare, while serializing writes the text.
///
/// [§timestamps]: https://github.com/Devolutions/now-libraries/blob/master/policies/CONTRACT.policy.md#timestamps
#[derive(Debug, Clone, Serialize)]
#[serde(transparent)]
pub struct Timestamp(String);

impl PartialEq for Timestamp {
    fn eq(&self, other: &Self) -> bool {
        self.to_datetime() == other.to_datetime()
    }
}

impl Eq for Timestamp {}

impl core::hash::Hash for Timestamp {
    fn hash<H: core::hash::Hasher>(&self, state: &mut H) {
        self.to_datetime().hash(state);
    }
}

impl Timestamp {
    /// Validates `value` as `YYYY-MM-DDTHH:MM:SS`, an optional fraction of 1 to 9 digits, and `Z` or an offset.
    pub fn parse(value: &str) -> Result<Self, ValueError> {
        Self::from_string(value.to_owned())
    }

    fn from_string(value: String) -> Result<Self, ValueError> {
        check_timestamp(&value).map_err(|reason| ValueError {
            type_name: "Timestamp",
            reason,
        })?;
        Ok(Self(value))
    }

    /// Writes an instant as the broker does: offset `Z`, and a fraction only when it is not zero, without trailing zeros.
    ///
    /// Fails when the year is outside 0001 to 9999, or on a leap second, since seconds are 00 to 59.
    pub fn from_datetime(instant: DateTime<Utc>) -> Result<Self, ValueError> {
        if !(1..=9999).contains(&instant.year()) {
            return Err(ValueError {
                type_name: "Timestamp",
                reason: "year outside 0001 to 9999",
            });
        }

        // chrono stores a leap second as nanoseconds of 1_000_000_000 or more and writes it with seconds 60, which a timestamp never has.
        let nanoseconds = instant.nanosecond();
        if 1_000_000_000 <= nanoseconds {
            return Err(ValueError {
                type_name: "Timestamp",
                reason: "leap second",
            });
        }

        let mut text = instant.format("%Y-%m-%dT%H:%M:%S").to_string();

        if nanoseconds != 0 {
            let fraction = format!("{nanoseconds:09}");
            text.push('.');
            text.push_str(fraction.trim_end_matches('0'));
        }

        text.push('Z');
        Ok(Self(text))
    }

    /// Returns the instant, at nanosecond precision.
    pub fn to_datetime(&self) -> DateTime<Utc> {
        // INVARIANT: the text was validated as an RFC 3339 `date-time` on construction.
        DateTime::parse_from_rfc3339(&self.0)
            .expect("validated timestamp is RFC 3339")
            .with_timezone(&Utc)
    }

    /// Returns the text.
    pub fn as_str(&self) -> &str {
        &self.0
    }
}

impl<'de> Deserialize<'de> for Timestamp {
    fn deserialize<D: Deserializer<'de>>(deserializer: D) -> Result<Self, D::Error> {
        Self::from_string(String::deserialize(deserializer)?).map_err(serde::de::Error::custom)
    }
}

impl fmt::Display for Timestamp {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        formatter.write_str(&self.0)
    }
}

fn check_timestamp(value: &str) -> Result<(), &'static str> {
    let bytes = value.as_bytes();

    let digits = |range: core::ops::Range<usize>| -> Option<u32> {
        let slice = bytes.get(range)?;
        slice.iter().try_fold(0u32, |acc, byte| {
            byte.is_ascii_digit().then(|| acc * 10 + u32::from(byte - b'0'))
        })
    };
    let separator = |index: usize, expected: u8| bytes.get(index) == Some(&expected);

    if !(separator(4, b'-') && separator(7, b'-') && separator(10, b'T') && separator(13, b':') && separator(16, b':'))
    {
        return Err("does not have the form YYYY-MM-DDTHH:MM:SS");
    }

    let (Some(year), Some(month), Some(day), Some(hour), Some(minute), Some(second)) = (
        digits(0..4),
        digits(5..7),
        digits(8..10),
        digits(11..13),
        digits(14..16),
        digits(17..19),
    ) else {
        return Err("has a non-digit where a digit is required");
    };

    if !(1..=9999).contains(&year) {
        return Err("year outside 0001 to 9999");
    }

    let leap = year % 4 == 0 && (year % 100 != 0 || year % 400 == 0);
    let days_in_month = match month {
        1 | 3 | 5 | 7 | 8 | 10 | 12 => 31,
        4 | 6 | 9 | 11 => 30,
        2 if leap => 29,
        2 => 28,
        _ => return Err("month outside 01 to 12"),
    };

    if !(1..=days_in_month).contains(&day) {
        return Err("day does not exist in the month");
    }

    if !(hour < 24 && minute < 60 && second < 60) {
        return Err("time outside 00:00:00 to 23:59:59");
    }

    let mut index = 19;

    if separator(index, b'.') {
        let fraction_digits = bytes[index + 1..]
            .iter()
            .take_while(|byte| byte.is_ascii_digit())
            .count();

        if !(1..=9).contains(&fraction_digits) {
            return Err("fraction is not 1 to 9 digits");
        }

        index += 1 + fraction_digits;
    }

    match bytes.get(index) {
        Some(b'Z') if index + 1 == bytes.len() => Ok(()),
        Some(b'+' | b'-') if index + 6 == bytes.len() && separator(index + 3, b':') => {
            match (digits(index + 1..index + 3), digits(index + 4..index + 6)) {
                (Some(offset_hour), Some(offset_minute)) if offset_hour < 24 && offset_minute < 60 => Ok(()),
                (Some(_), Some(_)) => Err("offset is more than 23:59"),
                _ => Err("has a non-digit where a digit is required"),
            }
        }
        _ => Err("does not end with Z or an offset"),
    }
}
