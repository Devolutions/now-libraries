//! Values the conformance fixtures cannot reach: the timestamp writer and comparison, path helpers, transport names and the bypass token grammar.
//! Also an integer written `-0`, which the fixtures leave out because the contract does not decide it.

#![allow(unused_crate_dependencies, clippy::unwrap_used)]

use chrono::{TimeZone as _, Utc};
use std::collections::HashSet;

use now_policy_api::v2::{
    BYPASS_TOKEN_HEADER, BypassToken, EVENT_PIPE_PREFIX, Identifier, PIPE_NAME, PIPE_PATH, StatusResponse, Timestamp,
    operation_cancel_path, operation_path,
};

// oracle: contract policies/CONTRACT.wire.md §values (the broker writes the offset `Z`)
// and policies/CONTRACT.policy.md §timestamps (no fraction, or 1 to 9 digits).
// oracle: mutant (a writer that pads the fraction to 9 digits, or keeps its trailing zeros, which the contract allows but the writer's documentation excludes)
#[test]
fn timestamp_writer_trims_trailing_zeros_of_the_fraction() {
    let cases = [
        (0, "2026-01-02T03:04:05Z"),
        (120_000_000, "2026-01-02T03:04:05.12Z"),
        (1, "2026-01-02T03:04:05.000000001Z"),
        (123_456_789, "2026-01-02T03:04:05.123456789Z"),
        (100_000_000, "2026-01-02T03:04:05.1Z"),
        (999_999_990, "2026-01-02T03:04:05.99999999Z"),
    ];

    for (nanoseconds, expected) in cases {
        let instant = Utc.with_ymd_and_hms(2026, 1, 2, 3, 4, 5).unwrap() + chrono::Duration::nanoseconds(nanoseconds);
        let timestamp = Timestamp::from_datetime(instant).unwrap();
        assert_eq!(timestamp.as_str(), expected);
        assert_eq!(timestamp.to_datetime(), instant);
    }
}

// oracle: contract policies/CONTRACT.policy.md §timestamps (year 0001 to 9999).
#[test]
fn timestamp_writer_rejects_years_outside_four_digits() {
    let early = Utc.with_ymd_and_hms(0, 12, 31, 0, 0, 0).unwrap();
    let late = Utc.with_ymd_and_hms(10_000, 1, 1, 0, 0, 0).unwrap();
    let first = Utc.with_ymd_and_hms(1, 1, 1, 0, 0, 0).unwrap();
    let last = Utc.with_ymd_and_hms(9999, 12, 31, 23, 59, 59).unwrap();

    assert!(Timestamp::from_datetime(early).is_err());
    assert!(Timestamp::from_datetime(late).is_err());
    assert_eq!(
        Timestamp::from_datetime(first).unwrap().as_str(),
        "0001-01-01T00:00:00Z"
    );
    assert_eq!(Timestamp::from_datetime(last).unwrap().as_str(), "9999-12-31T23:59:59Z");
}

// oracle: contract policies/CONTRACT.policy.md §timestamps (seconds are 00 to 59).
#[test]
fn timestamp_writer_rejects_a_leap_second() {
    let date = chrono::NaiveDate::from_ymd_opt(2016, 12, 31).unwrap();
    let leap = date.and_hms_nano_opt(23, 59, 59, 1_000_000_000).unwrap().and_utc();
    let leap_with_fraction = date.and_hms_nano_opt(23, 59, 59, 1_500_000_000).unwrap().and_utc();

    assert!(Timestamp::from_datetime(leap).is_err());
    assert!(Timestamp::from_datetime(leap_with_fraction).is_err());
}

// oracle: contract policies/CONTRACT.policy.md §timestamps (offsets compare as instants).
#[test]
fn timestamp_with_offset_converts_to_the_same_instant() {
    let timestamp = Timestamp::parse("2026-01-02T03:04:05.5+02:00").unwrap();

    assert_eq!(
        timestamp.to_datetime(),
        Utc.with_ymd_and_hms(2026, 1, 2, 1, 4, 5).unwrap() + chrono::Duration::milliseconds(500)
    );
    assert_eq!(timestamp.as_str(), "2026-01-02T03:04:05.5+02:00");
}

// oracle: contract policies/CONTRACT.policy.md §timestamps (timestamps compare as instants, at nanosecond precision).
#[test]
fn timestamps_compare_as_instants() {
    let same = [
        "2026-01-02T03:04:05.5Z",
        "2026-01-02T03:04:05.500000000Z",
        "2026-01-02T05:04:05.5+02:00",
        "2026-01-01T23:34:05.5-03:30",
    ]
    .map(|text| Timestamp::parse(text).unwrap());

    for timestamp in &same {
        assert_eq!(timestamp, &same[0], "{}", timestamp.as_str());
    }
    assert_eq!(same.iter().collect::<HashSet<_>>().len(), 1);
    // Serializing keeps the text that was read.
    assert_eq!(same[2].as_str(), "2026-01-02T05:04:05.5+02:00");

    let a_nanosecond_later = Timestamp::parse("2026-01-02T03:04:05.500000001Z").unwrap();
    assert_ne!(a_nanosecond_later, same[0]);

    // An offset can move the instant out of the years 0001 to 9999, at both ends of the range.
    assert_eq!(
        Timestamp::parse("0001-01-01T00:00:00+00:30").unwrap(),
        Timestamp::parse("0001-01-01T00:29:00+00:59").unwrap()
    );
    assert_eq!(
        Timestamp::parse("9999-12-31T23:30:00-01:00").unwrap(),
        Timestamp::parse("9999-12-31T23:59:00-00:31").unwrap()
    );
    assert_ne!(
        Timestamp::parse("0001-01-01T00:00:00+00:30").unwrap(),
        Timestamp::parse("0001-01-01T00:00:00+00:31").unwrap()
    );
    assert_ne!(
        Timestamp::parse("9999-12-31T23:59:59-00:01").unwrap(),
        Timestamp::parse("9999-12-31T23:59:59-00:02").unwrap()
    );
}

// oracle: contract policies/CONTRACT.wire.md §endpoints (`/v2/operations/{OperationId}` and its `/cancel`).
#[test]
fn operation_paths_follow_the_endpoint_table() {
    let id = Identifier::parse("op-1.a:b_c").unwrap();

    assert_eq!(operation_path(&id), "/v2/operations/op-1.a:b_c");
    assert_eq!(operation_cancel_path(&id), "/v2/operations/op-1.a:b_c/cancel");
}

// oracle: contract policies/CONTRACT.wire.md §bypass (token grammar).
// Catches a grammar check that lets a trailing line feed through, as an end anchor that matches before a final newline does.
#[test]
fn bypass_token_follows_the_grammar() {
    let long = "a".repeat(2048);
    let too_long = "a".repeat(2049);

    for valid in ["a", "0", "Ab.c_d~e:f-g", long.as_str()] {
        assert!(BypassToken::parse(valid).is_ok(), "{valid:?}");
    }

    for invalid in [
        "",
        ".a",
        "-a",
        "~a",
        "_a",
        ":a",
        "a b",
        "a/b",
        "a=",
        "é",
        "a\n",
        too_long.as_str(),
    ] {
        assert!(BypassToken::parse(invalid).is_err(), "{invalid:?}");
    }
}

// oracle: contract policies/CONTRACT.wire.md §transport, §event-channel and §bypass.
#[test]
fn transport_names_follow_the_contract() {
    assert_eq!(PIPE_NAME, "Devolutions.Now.PackageBroker.v1");
    assert_eq!(PIPE_PATH, format!(r"\\.\pipe\{PIPE_NAME}"));
    assert_eq!(EVENT_PIPE_PREFIX, r"\\.\pipe\");
    assert_eq!(BYPASS_TOKEN_HEADER, "X-Devolutions-Bypass-Token");
}

#[test]
fn bypass_token_debug_output_hides_the_token() {
    let token = BypassToken::parse("secret-token-123").unwrap();

    // oracle: mutant (a derived or partial `Debug` that prints the token or a part of it)
    assert!(!format!("{token:?}").contains("secret"));
    // oracle: contract policies/CONTRACT.wire.md §bypass (the header's field value is the token with exact characters)
    assert_eq!(token.expose(), "secret-token-123");
}

// The contract says only "an integer", so whether -0 is one is open; the Rust and .NET readers both reject it.
// The bug: a serde_json change that reads -0 as an integer, so the Rust reader accepts a response the .NET reader rejects.
#[test]
fn exit_code_written_minus_zero_is_rejected() {
    let body = |exit_code: &str| {
        format!(
            r#"{{"Status":"Completed","StartedAt":"2026-03-01T12:00:00Z","CompletedAt":"2026-03-01T12:05:00Z","ExitCode":{exit_code}}}"#
        )
    };

    // oracle: contract policies/CONTRACT.wire.md §status
    assert_eq!(
        serde_json::from_str::<StatusResponse>(&body("0")).unwrap().exit_code,
        Some(0)
    );
    // oracle: mutant (the reader accepts -0 as 0)
    assert!(serde_json::from_str::<StatusResponse>(&body("-0")).is_err());
}
